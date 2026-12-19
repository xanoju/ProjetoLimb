$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Environment.ps1')

$repoRoot = Split-Path -Parent $PSScriptRoot
$pixelfxProject = Join-Path $repoRoot 'pixelfx-godot-main\godot'

if (-not (Test-Path $pixelfxProject)) {
    throw "Pasta pixelfx não encontrada em: $pixelfxProject"
}

$isPerf = $args.Count -gt 0 -and $args[0] -eq 'perf'
if ($isPerf) {
    & $Godot --no-header --path $pixelfxProject -s res://tools/cli.gd -- @args
}
else {
    & $Godot --headless --no-header --path $pixelfxProject -s res://tools/cli.gd -- @args
}

exit $LASTEXITCODE
