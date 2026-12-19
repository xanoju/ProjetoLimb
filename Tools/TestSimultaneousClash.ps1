param([switch]$Video,[switch]$SkipBuild,[switch]$ReferenceChoreography)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Environment.ps1')
Set-Location -LiteralPath $ProjectRoot
$syncAudit=if($ReferenceChoreography){'ReferenceChoreography'}else{'SimultaneousClash'}
$syncOutput=Join-Path $ProjectRoot ('PrivateReview\'+$syncAudit)
[string[]]$syncArgs=if($ReferenceChoreography){@('--reference-choreography')}else{@()}
New-Item -ItemType Directory -Path $syncOutput -Force | Out-Null
$syncSave=Join-Path $env:APPDATA 'Godot\app_userdata\Threadbound - Expedition Zero\expedition.json'
$syncBefore=if(Test-Path -LiteralPath $syncSave){(Get-FileHash -LiteralPath $syncSave -Algorithm SHA256).Hash}else{$null}
if(-not $SkipBuild){
    foreach($syncProject in @('SimultaneousClashTests/SimultaneousClashTests.csproj','CoinDirectorTests/CoinDirectorTests.csproj','Game/Threadbound.csproj')){
        & dotnet build $syncProject -m:1 --nologo -v minimal -p:NuGetAudit=false -p:UseSharedCompilation=false
        if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
    }
    & dotnet SimultaneousClashTests/bin/Debug/net8.0/SimultaneousClashTests.dll $ProjectRoot "TestResults/$syncAudit"
    if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
    & dotnet CoinDirectorTests/bin/Debug/net8.0/CoinDirectorTests.dll $ProjectRoot "TestResults/$syncAudit/LegacyDirector"
    if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
    & $Godot --headless --editor --path Game --quit --log-file "$syncOutput/import.log"
    if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
}
if($Video){
    & $Godot --path Game --resolution 1280x800 --fixed-fps 30 --write-movie "$syncOutput/simultaneous-clash-godot.avi" --log-file "$syncOutput/video.log" -- --simultaneous-clash-video @syncArgs
}else{
    & $Godot --path Game --resolution 1280x800 --audio-driver Dummy --log-file "$syncOutput/gui.log" -- --simultaneous-clash-smoke @syncArgs
}
$syncCode=$LASTEXITCODE
$syncAfter=if(Test-Path -LiteralPath $syncSave){(Get-FileHash -LiteralPath $syncSave -Algorithm SHA256).Hash}else{$null}
@{utc=[DateTime]::UtcNow.ToString('o');path=$syncSave;before=$syncBefore;after=$syncAfter;unchanged=($syncBefore -eq $syncAfter);video=[bool]$Video} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $syncOutput $(if($Video){'video-save-guard.json'}else{'save-guard.json'})) -Encoding utf8
if($syncBefore -ne $syncAfter){throw 'Normal save changed during shared timeline test'}
exit $syncCode
