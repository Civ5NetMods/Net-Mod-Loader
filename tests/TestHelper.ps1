param([Parameter(Mandatory=$true)][string]$Game,[string]$OutputFolder="$PSScriptRoot\..\out\installer")
$ErrorActionPreference='Stop'
. "$PSScriptRoot\LuaVM.ps1" -Game $Game
$dir=[IO.Path]::GetFullPath("$OutputFolder\helper-tests")
$code=[IO.File]::ReadAllText("$PSScriptRoot\SharedHelperTest.lua").Replace('@DIR@',$dir)
$result=[PathVM]::Check($code)
if($result -ne 'PASS shared catalog routing'){throw 'Shared helper test failed'}
$result
$browser=[IO.File]::ReadAllText("$PSScriptRoot\ModBrowserTest.lua").Replace('@DIR@',$dir)
[PathVM]::Check($browser)
$migration=[IO.File]::ReadAllText("$PSScriptRoot\HostMigration.lua").Replace('@DIR@',$dir)
[PathVM]::Check($migration)
$chat=[IO.File]::ReadAllText("$PSScriptRoot\LobbyChat.lua").Replace('@DIR@',$dir)
[PathVM]::Check($chat)
[PathVM]::Check([IO.File]::ReadAllText("$PSScriptRoot\InGame.lua").Replace('@DIR@',$dir))
[PathVM]::Check([IO.File]::ReadAllText("$PSScriptRoot\ScoreList.lua").Replace('@DIR@',$dir).Replace('@GAME@',$Game))
$folder=Split-Path $dir
[void][xml][IO.File]::ReadAllText("$dir\MainMenu.xml")
Copy-Item -LiteralPath "$folder\native\C5MLCatalog.dll","$folder\C5MLUpdate.exe" -Destination $dir -Force
$test=[IO.File]::ReadAllText("$PSScriptRoot\UpdateVM.lua").Replace('@OUT@',$folder)
[PathVM]::Check($test)
