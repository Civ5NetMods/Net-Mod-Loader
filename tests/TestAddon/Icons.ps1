# Run in x86 Windows PowerShell after Build.ps1 (lab channel only).
param([Parameter(Mandatory=$true)][string]$Game)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\LuaVM.ps1" -Game $Game
$stage=(Resolve-Path "$PSScriptRoot\..\..\out\test-addon\lab").Path
$info="$stage\MODS\Test Addon (v 1)\TestAddon.modinfo"
$original=[IO.File]::ReadAllBytes($info)
$xml=[Text.Encoding]::UTF8.GetString($original)
$tag=[regex]::Match($xml,'<!--C5MLIcon1:[A-F0-9]+-->').Value
if(!$tag){throw 'Missing signed fixture icon'}
function Read-Icon([string]$content){
    [IO.File]::WriteAllText($info,$content,[Text.UTF8Encoding]::new($false))
    [PathVM]::Check(@"
local list=assert(package.loadlib([==[$stage\FixtureCatalog.dll]==],"luaopen_C5MLInventory"))()
assert(list.ok==1 and list.rejected==0)
for _,item in ipairs(list.items) do
    if item.id=="TestAddon" then
        assert(not item.problem and not item.base and item.releaseVersion=="1.0.0")
        return item.icon or "fallback"
    end
end
error("missing fixture")
"@)
}
try{
    $file=Read-Icon $xml
    if($file -eq 'fallback' -or (Get-FileHash -LiteralPath $file).Hash -ne (Get-FileHash "$PSScriptRoot\Icon.dds").Hash){throw 'Signed icon mismatch'}
    $pos=$tag.Length-4
    $bad=$tag.Substring(0,$pos)+$(if($tag[$pos] -eq '0'){'1'}else{'0'})+'-->'
    foreach($variant in @('',$bad,($tag.Substring(0,60)+'-->'),($tag+$tag))){
        if((Read-Icon $xml.Replace($tag,$variant)) -ne 'fallback'){throw "Invalid icon accepted ($($variant.Length) characters)"}
    }
    if((Read-Icon $xml) -ne $file){throw 'Icon cache reuse'}
    'PASS signed DDS, cache reuse, old module, tampered, truncated and duplicate icon'
}finally{[IO.File]::WriteAllBytes($info,$original)}
