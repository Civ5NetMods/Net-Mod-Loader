param([string]$Worker,[string]$CatalogDirectory,[string]$LLVM=$env:CIV5_LLVM,[switch]$Release)
. "$PSScriptRoot\Sign.ps1"
if(!$LLVM){$LLVM=Split-Path (Get-Command llvm-dlltool.exe -ErrorAction Stop).Source}
$work=[IO.Path]::GetFullPath("$PSScriptRoot\..\out\catalog-lab")
if($CatalogDirectory){$work=$CatalogDirectory}
if($Worker){$work=Join-Path (Split-Path $Worker) 'native'}
[void][IO.Directory]::CreateDirectory($work)
Push-Location -LiteralPath $work
try{
 if($Release){
  $pk=[Convert]::FromBase64String((Get-ReleaseChannel).modulePublicKey)
 }else{
  $signer=Open-LabSigner
  try{$pk=$signer.Key.Export([Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob)}finally{$signer.Dispose()}
 }
 ('static unsigned char publicKey[]={'+($pk -join ',')+'};') |Set-Content Key.h -Encoding ASCII
 ('#define TEST_ROOT L"'+$work.Replace('\','\\')+'\\MODS"')|Add-Content Key.h -Encoding ASCII
 @('LIBRARY KERNEL32.dll','EXPORTS','FindFirstFileW@8','FindNextFileW@8','FindClose@4','GetLastError@0','GetFileAttributesW@4','GetShortPathNameW@12','CreateFileW@28','ReadFile@20','CloseHandle@4')|Set-Content Win.def -Encoding ASCII
 @('LIBRARY bcrypt.dll','EXPORTS','BCryptOpenAlgorithmProvider@16','BCryptCreateHash@28','BCryptHashData@16','BCryptFinishHash@16','BCryptDestroyHash@4','BCryptCloseAlgorithmProvider@8','BCryptImportKeyPair@28','BCryptVerifySignature@28','BCryptDestroyKey@4')|Set-Content Hash.def -Encoding ASCII
 @('LIBRARY SHELL32.dll','EXPORTS','SHGetFolderPathW@20')|Set-Content Shell.def -Encoding ASCII
 @('LIBRARY lua51_Win32.dll','EXPORTS','lua_createtable','lua_pushinteger','lua_pushstring','lua_rawset','lua_rawseti')|Set-Content Lua.def -Encoding ASCII
 if($Worker){
    $installer=Join-Path $PSScriptRoot '..\installer'
    if(!('VersionCatalog' -as [type])){
        Add-Type -Path "$installer\ModulePackage.cs","$installer\WorkshopUpdate.cs","$installer\VersionCatalog.cs" -ReferencedAssemblies System.dll,System.Core.dll,System.Xml.dll,System.IO.Compression.dll,System.Web.Extensions.dll
    }
    $entries=[ReleaseInfo[]]@()
    $up=$pk
    $relative=''
    if($Release){
        $cfg=Get-ReleaseChannel
        $up=[Convert]::FromBase64String($cfg.publicKey)
        if($cfg.repository -cnotmatch '\A[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9][A-Za-z0-9_.-]*\z'){throw 'Invalid repository'}
        $relative='\\NetModLoader\\Updates\\'+$cfg.repository.Replace('/','\\')+'\\workshop.bin'
        $catalog=Join-Path $PSScriptRoot '..\versions.json'
        if(Test-Path -LiteralPath $catalog){
            $entries=[ReleaseInfo[]]([VersionCatalog]::Verify([IO.File]::ReadAllBytes($catalog),$cfg.publicKey,$cfg.modulePublicKey).Values)
        }
    }
    $seed=[VersionCatalog]::WorkshopIndex($entries)
    ('static unsigned char updatesKey[]={'+($up -join ',')+'};')|Add-Content Key.h -Encoding ASCII
    ('static const unsigned char workshopSeed[]={'+($seed -join ',')+'};')|Add-Content Key.h -Encoding ASCII
    ('static const W workshopCache[]=L"'+$relative+'";')|Add-Content Key.h -Encoding ASCII
    @('GetProcessHeap@0','HeapAlloc@12','HeapFree@12','AcquireSRWLockExclusive@4','ReleaseSRWLockExclusive@4')|Add-Content Win.def -Encoding ASCII
    $digest=(Get-FileHash -LiteralPath $Worker -Algorithm SHA256).Hash
    $bytes=for($i=0;$i -lt 64;$i+=2){[Convert]::ToByte($digest.Substring($i,2),16)}
    ('static const unsigned char workerHash[]={'+($bytes -join ',')+'};')|Add-Content Key.h -Encoding ASCII
    @('GetCurrentProcessId@0','GetModuleFileNameW@12','CreateFileMappingW@24','MapViewOfFile@20','UnmapViewOfFile@4','CreateProcessW@40','GetExitCodeProcess@8','WaitForSingleObject@8','GetProcessId@4','CreateMutexW@12','ReleaseMutex@4','GetModuleHandleW@4','GetModuleHandleExW@12','GetProcAddress@8','VirtualQuery@12','VirtualProtect@16')|Add-Content Win.def -Encoding ASCII
    @('lua_tointeger','lua_pushcclosure')|Add-Content Lua.def -Encoding ASCII
    # Reuse the audited admission provider and its public adapter unchanged.
    $guard=$env:CIV5_HOST_GUARD
    if(!$guard){
        $parent=Split-Path (Split-Path $PSScriptRoot)
        foreach($candidate in 'civ5-host-guard','Host-Guard','HostGuard'){
            if(Test-Path -LiteralPath "$parent\$candidate\src\native\Resident.c"){$guard=Join-Path $parent $candidate;break}
        }
    }
    $base="$guard\src\native"
    if(!(Test-Path -LiteralPath "$base\Resident.c")){throw 'Set CIV5_HOST_GUARD to the Host Guard source checkout.'}
    if((Get-FileHash -LiteralPath "$base\Gate.c").Hash -cne 'EC3C351AFD0A82AA6288A102F32B36C1D1D3462ED1A46BD8ACB4027F5AF34266'){throw 'Verify Gate.c before building'}
    foreach($part in 'Gate','Resident'){
        & "$LLVM\clang.exe" --target=i686-pc-windows-msvc -std=c11 -O2 -ffreestanding -Wall -Wextra -Werror -I $PSScriptRoot -I $base -c "$base\$part.c" -o "$part.o"
        if($LASTEXITCODE){throw "Compile $part"}
    }
    $api=[IO.File]::ReadAllText("$PSScriptRoot\ModuleRuntime.h")+[IO.File]::ReadAllText("$PSScriptRoot\Managed.h")
    $lua=[regex]::Matches($api,'\b(luaL?_\w+)\(') | ForEach-Object {$_.Groups[1].Value}
    $symbols=@((Get-Content Lua.def | Select-Object -Skip 2)) + @(Get-Content "$base\Lua.def" | Select-Object -Skip 2) + @($lua)
    (@('LIBRARY lua51_Win32.dll','EXPORTS')+@($symbols | Sort-Object -Unique))|Set-Content Lua.def -Encoding ASCII
    @('LoadLibraryW@4','FreeLibrary@4')|Add-Content Win.def -Encoding ASCII
 }
 foreach($lib in 'Win','Hash','Shell','Lua'){
   & "$LLVM\llvm-dlltool.exe" -m i386 -k -d "$lib.def" -l "$lib.lib"
   if($LASTEXITCODE){throw "import $lib"}
 }
 foreach($name in 'C5MLCatalog','FixtureCatalog'){
   $flags=@();$entry=@("/noentry")
   if($Worker){if($name -eq 'FixtureCatalog'){continue};$flags=@('-DCML_UPDATES','-DCML_MANAGED');$entry=@('/entry:DllMain@12','Gate.o','Resident.o')}
   if($name -eq 'FixtureCatalog'){$flags=@('-DCML_TEST')}
   & "$LLVM\clang.exe" --target=i686-pc-windows-msvc -std=c11 -O2 -ffreestanding -Wall -Wextra -Werror @flags -I $work -c "$PSScriptRoot\Catalog.c" -o "$name.o"
   if($LASTEXITCODE){throw 'compile'}
   & "$LLVM\ld.lld.exe" -flavor link /dll @entry /machine:x86 /nodefaultlib /dynamicbase /nxcompat /Brepro "/out:$name.dll" "$name.o" Win.lib Lua.lib Hash.lib Shell.lib
   if($LASTEXITCODE){throw 'link'}
   (Get-FileHash "$name.dll").Hash
 }
}finally{Pop-Location}
