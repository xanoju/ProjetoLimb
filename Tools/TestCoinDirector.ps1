param([switch]$Video)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Environment.ps1')
Set-Location -LiteralPath $ProjectRoot
$directorOut=Join-Path $ProjectRoot 'PrivateReview\CoinDirector'
New-Item -ItemType Directory -Path $directorOut -Force | Out-Null
$directorSave=Join-Path $env:APPDATA 'Godot\app_userdata\Threadbound - Expedition Zero\expedition.json'
$directorBefore=if(Test-Path -LiteralPath $directorSave){(Get-FileHash -LiteralPath $directorSave -Algorithm SHA256).Hash}else{$null}
& dotnet build CoinDirectorTests/CoinDirectorTests.csproj -m:1 --nologo -v minimal -p:NuGetAudit=false -p:UseSharedCompilation=false
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
& dotnet CoinDirectorTests/bin/Debug/net8.0/CoinDirectorTests.dll $ProjectRoot
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
& dotnet build Game/Threadbound.csproj -m:1 --nologo -v minimal -p:NuGetAudit=false -p:UseSharedCompilation=false
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
& $Godot --headless --editor --path Game --quit --log-file "$directorOut/import.log"
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
if($Video){
    & $Godot --path Game --resolution 1280x800 --fixed-fps 30 --write-movie "$directorOut/coin-director-godot.avi" --log-file "$directorOut/video.log" -- --coin-director-video
}else{
    & $Godot --path Game --resolution 1280x800 --audio-driver Dummy --log-file "$directorOut/gui.log" -- --coin-director-smoke
}
$directorCode=$LASTEXITCODE
$directorAfter=if(Test-Path -LiteralPath $directorSave){(Get-FileHash -LiteralPath $directorSave -Algorithm SHA256).Hash}else{$null}
@{utc=[DateTime]::UtcNow.ToString('o');path=$directorSave;before=$directorBefore;after=$directorAfter;unchanged=($directorBefore -eq $directorAfter);video=[bool]$Video} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $directorOut $(if($Video){'video-save-guard.json'}else{'save-guard.json'})) -Encoding utf8
if($directorBefore -ne $directorAfter){throw 'Normal save changed during director test'}
exit $directorCode
