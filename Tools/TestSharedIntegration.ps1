param([string]$EvidenceRoot,[switch]$SkipVisual)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Environment.ps1')
Set-Location -LiteralPath $ProjectRoot
if(-not $EvidenceRoot){$EvidenceRoot=Join-Path $ProjectRoot ('PrivateReview/SharedRegression-'+[DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffffff'))}
$EvidenceRoot=[IO.Path]::GetFullPath($EvidenceRoot)
if(Test-Path -LiteralPath $EvidenceRoot){throw 'O diretório de evidências já existe.'}
New-Item -ItemType Directory -Path $EvidenceRoot | Out-Null
$runs=[Collections.Generic.List[object]]::new()
function Invoke-Logged([string]$Name,[string]$Executable,[string[]]$Arguments){
    $log=Join-Path $EvidenceRoot ($Name+'.log')
    $started=[DateTime]::UtcNow
    & $Executable @Arguments *> $log
    $code=$LASTEXITCODE
    $runs.Add([pscustomobject]@{name=$Name;executable=$Executable;arguments=$Arguments;exitCode=$code;seconds=([DateTime]::UtcNow-$started).TotalSeconds;log=$log})
    Write-Output ($Name+' -> '+$code)
    return $code
}
$dotnet=Join-Path $env:DOTNET_ROOT 'dotnet.exe'
$suites=@(
    @{Name='Core';Project='Tests/Threadbound.Tests.csproj';Dll='Tests/bin/Debug/net8.0/Threadbound.Tests.dll';Args=@($ProjectRoot,(Join-Path $EvidenceRoot 'Core'))},
    @{Name='Duel';Project='DuelTests/DuelTests.csproj';Dll='DuelTests/bin/Debug/net8.0/DuelTests.dll';Args=@($ProjectRoot,(Join-Path $EvidenceRoot 'Duel'))},
    @{Name='CombatV2';Project='CombatV2Tests/CombatV2Tests.csproj';Dll='CombatV2Tests/bin/Debug/net8.0/CombatV2Tests.dll';Args=@((Join-Path $EvidenceRoot 'CombatV2'))},
    @{Name='CoinDirector';Project='CoinDirectorTests/CoinDirectorTests.csproj';Dll='CoinDirectorTests/bin/Debug/net8.0/CoinDirectorTests.dll';Args=@($ProjectRoot,(Join-Path $EvidenceRoot 'CoinDirector'))},
    @{Name='SimultaneousClash';Project='SimultaneousClashTests/SimultaneousClashTests.csproj';Dll='SimultaneousClashTests/bin/Debug/net8.0/SimultaneousClashTests.dll';Args=@($ProjectRoot,(Join-Path $EvidenceRoot 'SimultaneousClash'))},
    @{Name='Cinematic';Project='Tools/CinematicTests/CinematicTests.csproj';Dll='Tools/CinematicTests/bin/Debug/net8.0/CinematicTests.dll';Args=@((Join-Path $EvidenceRoot 'Cinematic'))},
    @{Name='CinematicHud';Project='Tools/CinematicHudTests/CinematicHudTests.csproj';Dll='Tools/CinematicHudTests/bin/Debug/net8.0/CinematicHudTests.dll';Args=@((Join-Path $EvidenceRoot 'CinematicHud'))},
    @{Name='VideoDuel';Project='Tools/VideoDuelTests/VideoDuelTests.csproj';Dll='Tools/VideoDuelTests/bin/Debug/net8.0/VideoDuelTests.dll';Args=@()}
)
foreach($suite in $suites){
    $code=Invoke-Logged ($suite.Name+'-build') $dotnet @('build',$suite.Project,'--no-restore','-m:1','-v','quiet','-p:UseSharedCompilation=false') | Select-Object -Last 1
    if($code -eq 0){Invoke-Logged $suite.Name $dotnet (@($suite.Dll)+$suite.Args) | Out-Host}
}
Invoke-Logged 'CharacterTool-build' $dotnet @('build','CharacterTool/CharacterTool.csproj','--no-restore','-m:1','-v','quiet','-p:UseSharedCompilation=false') | Out-Host
Invoke-Logged 'VideoSpriteStudio' 'python' @('Tools/VideoSpriteStudio/test_studio.py') | Out-Host
Invoke-Logged 'Afterimage' 'python' @('Tools/VideoSpriteStudio/test_ghosting.py') | Out-Host
$built=Invoke-Logged 'Game-build' $dotnet @('build','Game/Threadbound.csproj','--no-restore','-m:1','-v','quiet','-p:UseSharedCompilation=false') | Select-Object -Last 1
if(-not $SkipVisual -and $built -eq 0){
    foreach($flag in @('shared-combat-audit','shared-authoring-audit','duel-expedition-audit')){
        [string[]]$gameArguments=@('--path','Game','--fixed-fps','60','--',('--'+$flag))
        if($flag -eq 'duel-expedition-audit'){$gameArguments+=('--duel-preferences='+(Join-Path $EvidenceRoot 'test-playback.json'))}
        Invoke-Logged $flag $Godot $gameArguments | Out-Host
    }
    Invoke-Logged 'manager-resize-audit' $Godot @('--path','Game','--','--combat-manager','--manager-resize-audit') | Out-Host
    Invoke-Logged 'hud-layout-sample-audit' $Godot @('--path','Game','--','--manual-clash-audit',('--capture-root='+$EvidenceRoot)) | Out-Host
}
$runs | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $EvidenceRoot 'runs.json') -Encoding utf8
Write-Output ('Evidências: '+$EvidenceRoot)
if($runs.Where({$_.exitCode -ne 0}).Count){exit 1}
exit 0
