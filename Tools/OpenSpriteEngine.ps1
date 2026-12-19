param([string]$Session = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Environment.ps1')
$spritePython = 'D:\ComfyUI-Easy-Install-Windows\ComfyUI-Easy-Install\python_embeded\python.exe'
if (-not (Test-Path -LiteralPath $spritePython -PathType Leaf)) {
    throw 'O Python portátil autorizado do ComfyUI não foi encontrado. Nenhuma instalação será feita.'
}
if ($Session) {
    $Session = (Resolve-Path -LiteralPath $Session).Path
    if (-not (Test-Path -LiteralPath $Session -PathType Leaf)) { throw 'Sessão não encontrada.' }
}
$spriteGodot = $Godot -replace '_console\.exe$', '.exe'
if (-not (Test-Path -LiteralPath $spriteGodot -PathType Leaf)) { throw 'Godot .NET local não encontrado.' }
$spriteFolder = Join-Path $ProjectRoot ('PrivateReview/SpriteEngineStarts/' + [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffffffZ'))
New-Item -ItemType Directory -Path $spriteFolder | Out-Null
$spriteInfo = [Diagnostics.ProcessStartInfo]::new($spriteGodot)
$spriteInfo.UseShellExecute = $false
$spriteInfo.WorkingDirectory = $ProjectRoot
$spriteInfo.Environment['VSS_PYTHON'] = $spritePython
$spriteInfo.Environment['PYTHONUTF8'] = '1'
$spriteInfo.Environment['PYTHONDONTWRITEBYTECODE'] = '1'
foreach ($argument in @('--path', (Join-Path $ProjectRoot 'Game'), '--resolution', '1280x800', '--position', '100,100', '--log-file', (Join-Path $spriteFolder 'studio.log'), '--', '--video-sprite-studio')) {
    $spriteInfo.ArgumentList.Add($argument)
}
if ($Session) {
    $spriteInfo.ArgumentList.Add('--video-studio-session=' + $Session)
    $spriteInfo.ArgumentList.Add('--sprite-engine')
}
$spriteProcess = [Diagnostics.Process]::Start($spriteInfo)
[pscustomobject]@{PID=$spriteProcess.Id;Project=(Join-Path $ProjectRoot 'Game/project.godot');Python=$spritePython;Session=$Session;Log=(Join-Path $spriteFolder 'studio.log')}
