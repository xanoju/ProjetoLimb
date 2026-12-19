$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Environment.ps1')
Set-Location -LiteralPath $ProjectRoot
$duelOut=Join-Path $ProjectRoot 'TestResults\DuelMode2'
New-Item -ItemType Directory -Path $duelOut -Force | Out-Null
$duelSave=Join-Path $env:APPDATA 'Godot\app_userdata\Threadbound - Expedition Zero\expedition.json'
$duelBefore=if(Test-Path -LiteralPath $duelSave){(Get-FileHash -LiteralPath $duelSave -Algorithm SHA256).Hash}else{$null}
& dotnet run --project DuelTests/DuelTests.csproj --no-launch-profile -p:NuGetAudit=false -- $ProjectRoot
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
& dotnet build Game/Threadbound.csproj --nologo -v minimal -p:NuGetAudit=false
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
& $Godot --headless --editor --path Game --quit --log-file "$duelOut/import.log"
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
& $Godot --path Game --audio-driver Dummy --log-file "$duelOut/ui.log" -- --duel-smoke
$duelUiExit=$LASTEXITCODE
$duelAfter=if(Test-Path -LiteralPath $duelSave){(Get-FileHash -LiteralPath $duelSave -Algorithm SHA256).Hash}else{$null}
@{utc=[DateTime]::UtcNow.ToString('o');path=$duelSave;before=$duelBefore;after=$duelAfter;unchanged=($duelBefore -eq $duelAfter);scope='Guard added after first test run; does not prove preservation before that run.'} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $duelOut 'save-guard.json') -Encoding utf8
if($duelBefore -ne $duelAfter){throw 'User save changed during Duel UI test'}
exit $duelUiExit
