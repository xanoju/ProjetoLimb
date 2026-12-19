param([switch]$Build)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Environment.ps1')
Push-Location $ProjectRoot
try {
    if ($Build) {
        & dotnet build Game/Threadbound.csproj -m:1 --nologo -v quiet -p:NuGetAudit=false -p:UseSharedCompilation=false
        if ($LASTEXITCODE -ne 0) { throw 'Build falhou.' }
    }
    & $Godot --path Game -- --cinematic-hud-editor
} finally { Pop-Location }
