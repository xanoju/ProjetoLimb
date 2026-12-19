param([Parameter(Mandatory=$true)][string]$SourceFolder)
$ErrorActionPreference='Stop'
$taskProjectRoot=Split-Path -Parent $PSScriptRoot
$taskDestination=[IO.Path]::GetFullPath((Join-Path $taskProjectRoot 'Game\TestAssets'))
$taskSource=[IO.Path]::GetFullPath($SourceFolder).TrimEnd('\','/')
if($taskSource -eq $taskDestination){throw 'A origem deve ser uma pasta externa de exportação; use Recarregar no jogo se já estiver no destino.'}
$taskManifestPath=Join-Path $taskSource 'manifest.json'
$taskManifest=Get-Content -LiteralPath $taskManifestPath -Raw|ConvertFrom-Json
if($taskManifest.SchemaVersion -ne 1 -or !$taskManifest.PrivateOnly -or $taskManifest.Authorization -notin @('owner-created','explicit-permission','licensed') -or [string]::IsNullOrWhiteSpace($taskManifest.RightsEvidence) -or [string]::IsNullOrWhiteSpace($taskManifest.License) -or $taskManifest.RightsEvidence -like '*REPLACE*'){throw 'Informe proveniência, licença e autorização específicas no manifesto antes de importar.'}
if(Test-Path -LiteralPath (Join-Path $taskDestination 'manifest.json')){throw 'Já existe um pacote. Remova-o pelo procedimento documentado antes de substituir; nenhum recurso será sobrescrito.'}
. (Join-Path $PSScriptRoot 'Environment.ps1')
& (Join-Path $env:DOTNET_ROOT 'dotnet.exe') run --project (Join-Path $taskProjectRoot 'VisualTests\VisualLab.Tests.csproj') --no-launch-profile -- --validate-pack $taskSource
if($LASTEXITCODE -ne 0){throw 'O manifesto não passou na validação; nenhum recurso foi copiado'}
$taskPlan=@()
foreach($taskAsset in $taskManifest.Assets){foreach($taskFile in $taskAsset.Files){
    $taskRelative=[string]$taskFile.Path
    if([IO.Path]::IsPathRooted($taskRelative) -or $taskRelative.Contains(':')){throw 'Caminho de recurso deve ser relativo'}
    $taskInput=[IO.Path]::GetFullPath((Join-Path $taskSource $taskRelative));$taskOutput=[IO.Path]::GetFullPath((Join-Path $taskDestination $taskRelative))
    if(!$taskInput.StartsWith($taskSource+'\',[StringComparison]::OrdinalIgnoreCase) -or !$taskOutput.StartsWith($taskDestination+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Caminho fora das pastas declaradas'}
    if(!(Test-Path -LiteralPath $taskInput -PathType Leaf)){throw "Arquivo ausente: $taskRelative"}
    if(Test-Path -LiteralPath $taskOutput){throw "Destino já existe: $taskRelative"}
    $taskHash=(Get-FileHash -LiteralPath $taskInput -Algorithm SHA256).Hash
    if($taskHash -ne $taskFile.Sha256 -or (Get-Item -LiteralPath $taskInput).Length -ne $taskFile.Bytes){throw "Hash/tamanho não corresponde: $taskRelative"}
    $taskCheck=Get-Item -LiteralPath $taskInput
    while($taskCheck.FullName.Length -ge $taskSource.Length){if($taskCheck.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Links não são admitidos'};if(!$taskCheck.Parent){break};$taskCheck=$taskCheck.Parent}
    $taskPlan+=[pscustomobject]@{input=$taskInput;output=$taskOutput}
}}
New-Item -ItemType Directory -Path $taskDestination -Force|Out-Null
New-Item -ItemType File -Path (Join-Path $taskDestination '.gdignore') -Force|Out-Null
foreach($taskCopy in $taskPlan|Sort-Object output -Unique){New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($taskCopy.output)) -Force|Out-Null;Copy-Item -LiteralPath $taskCopy.input -Destination $taskCopy.output}
Copy-Item -LiteralPath $taskManifestPath -Destination (Join-Path $taskDestination 'manifest.json')
Write-Output 'Pacote copiado somente para Game/TestAssets. Use Laboratório > Recarregar manifesto. O jogo ainda validará limites, formatos, caminhos e SHA-256. Nenhum upload, build ou instalação foi realizado.'

