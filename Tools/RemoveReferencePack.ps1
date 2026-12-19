param([switch]$Apply)
$ErrorActionPreference='Stop'
$taskProjectRoot=[IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$taskExpected=[IO.Path]::GetFullPath((Join-Path $taskProjectRoot 'Game\TestAssets'))
if(!(Test-Path -LiteralPath $taskExpected)){Write-Output 'Nenhum pacote externo presente.';exit 0}
$taskResolved=(Get-Item -LiteralPath $taskExpected).FullName
if($taskResolved -ne $taskExpected -or !$taskResolved.StartsWith($taskProjectRoot+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Alvo não corresponde à pasta TestAssets deste projeto'}
$taskRootItem=Get-Item -LiteralPath $taskResolved
if($taskRootItem.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Pasta é um link; remoção automática recusada'}
$taskItems=@(Get-ChildItem -LiteralPath $taskResolved -Recurse -Force)
if(@($taskItems|Where-Object{$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count -gt 0){throw 'Há links dentro da pasta; examine-os manualmente antes de remover'}
[pscustomobject]@{target=$taskResolved;files=@($taskItems|Where-Object{!$_.PSIsContainer}).Count;apply=[bool]$Apply}|ConvertTo-Json
if(!$Apply){Write-Output 'Prévia apenas. Feche o jogo e execute novamente com -Apply para remover somente os recursos de referência.';exit 0}
Remove-Item -LiteralPath $taskResolved -Recurse -Force
Write-Output 'Pacote removido. O projeto usa o fallback próprio na próxima execução. Nenhum Core, dado, save ou asset próprio foi removido.'
