# Run only from TestRelease.ps1. The repository and both keys are disposable.
param([string]$Game,[string]$Native,[string]$Catalog,[string]$Repo)
$ErrorActionPreference='Stop'
if($Repo -cne 'Test/Loader'){throw 'Expected isolated channel'}
. "$PSScriptRoot\LuaVM.ps1" -Game $Game
$llvm=$env:CIV5_LLVM
if(!$llvm){$llvm=Split-Path (Get-Command llvm-dlltool.exe -ErrorAction Stop).Source}
$root=Split-Path $PSScriptRoot
$cache=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) "NetModLoader\Updates\$Repo"
$path=Join-Path $cache 'workshop.bin'
if(Test-Path -LiteralPath $cache){throw 'Test channel already exists'}
Push-Location -LiteralPath $Native
try{
@'
#include "Catalog.c"
__declspec(dllexport) int TestMetadata(VM *L){
    const char name[]="HostGuard";
    for(U i=0;i<sizeof name;i++)manifest[20+i]=(B)name[i];
    concat(folder,TEST_ROOT,L"\\",L"");
    lua_createtable(L,0,1);
    displayRelease(L,7,0);
    return 1;
}
__declspec(dllexport) int TestReoffer(VM *L){
    Target *first=targets+1,*second=targets+2;
    first->id[0]='A';first->state=1;first->version[0]='7';
    second->id[0]='B';second->state=9;second->version[0]='2';
    if(restoreOffer(1))return 0;
    catalogDigest[0]='F';
    targets[MAX_TARGETS].pending=4;
    targets[MAX_TARGETS+1].present=1;
    U a=restoreOffer(1);
    if(a!=MAX_TARGETS+2||restoreOffer(1)!=a||restoreOffer(2)||!schedule(4,a))return 0;
    if(targets[a].chosen[0]!='7'||targets[a].digest[0]!='F'||restoreOffer(1))return 0;
    second->state=3;
    U b=restoreOffer(2);
    if(b!=a+1||targets[b].id[0]!='B'||targets[b].state!=2||!schedule(4,b))return 0;
    lua_pushinteger(L,1);return 1;
}
__declspec(dllexport) int TestRefresh(VM *L){
    refreshPublications();
    lua_pushinteger(L,(int)publicationCount);
    lua_pushinteger(L,managedProduct("HostGuard"));
    lua_pushinteger(L,managedProduct("OtherMod"));
    lua_pushinteger(L,managedProduct("NetModLoader"));
    return 4;
}
'@ | Set-Content -LiteralPath TestIndex.c -Encoding ASCII
 & "$llvm\clang.exe" --target=i686-pc-windows-msvc -std=c11 -O2 -ffreestanding -Wall -Wextra -Werror -DCML_UPDATES -DCML_TEST -I $Native -I "$root\src" -c TestIndex.c -o TestIndex.o
 if($LASTEXITCODE){throw 'Compile index test'}
 & "$llvm\ld.lld.exe" -flavor link /dll /noentry /machine:x86 /nodefaultlib /out:TestIndex.dll TestIndex.o Win.lib Lua.lib Hash.lib Shell.lib
 if($LASTEXITCODE){throw 'Link index test'}
 $data=[Convert]::FromBase64String((Get-Content -Raw -Encoding UTF8 -LiteralPath $Catalog|ConvertFrom-Json).workshop)
 $bad=$data.Clone()
 $bad[-1]=$bad[-1] -bxor 1
 [void][IO.Directory]::CreateDirectory($cache)
 [IO.File]::WriteAllBytes("$Native\bad.bin",$bad)
 [IO.File]::WriteAllBytes("$Native\good.bin",$data)
 [void][IO.Directory]::CreateDirectory("$Native\MODS")
 # Keep one loaded DLL for the whole test, including repeated catalog refreshes.
 [PathVM]::Check(@"
local reoffer=assert(package.loadlib([==[$Native\TestIndex.dll]==],"TestReoffer"))
assert(reoffer()==1,"reinstall handles and pinned releases")
local refresh=assert(package.loadlib([==[$Native\TestIndex.dll]==],"TestRefresh"))
local metadata=assert(package.loadlib([==[$Native\TestIndex.dll]==],"TestMetadata"))
local function version(rev,value)
    local f=assert(io.open([==[$Native\MODS\HostGuard.modinfo]==],"wb"))
    assert(f:write("<Mod><Properties><ModuleVersion>"..rev.."</ModuleVersion><ReleaseVersion>"..value.."</ReleaseVersion></Properties></Mod>"))
    f:close()
    return metadata().releaseVersion
end
assert(version(7,"1.0.6")=="1.0.6" and version(6,"1.0.5")==nil)
assert(version(7,"7")==nil and version(7,"1.0.6[NEWLINE]")==nil and version(7,"9999.9999.9999")=="9999.9999.9999")
local function check(n,other)
    local total,host,mod,loader=refresh()
    assert(total==n and host==1 and mod==other and loader==0,"unexpected index: "..total)
end
local function write(file)
    local f=assert(io.open([==[$Native\]==]..file..".bin","rb"))
    local dest=assert(io.open([==[$path]==],"wb"))
    assert(dest:write(f:read("*a")))
    f:close()
    dest:close()
end
check(1,0)
write("bad")
check(1,0)
write("good")
check(2,1)
write("bad")
check(2,1)
assert(os.remove([==[$path]==]))
check(2,1)
return "PASS x86 signed index, seed, invalid signature, new publication without rebuild, last good state"
"@)
}finally{
 Pop-Location
 if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}
 if(Test-Path -LiteralPath $cache){[IO.Directory]::Delete($cache,$false)}
}
