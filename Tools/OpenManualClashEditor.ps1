$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Environment.ps1')
Push-Location $ProjectRoot
try { & $Godot --path Game -- --manual-clash-editor } finally { Pop-Location }
