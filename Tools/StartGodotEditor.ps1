param([switch]$SkipBuild)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Environment.ps1')
$projectPath=[IO.Path]::GetFullPath((Join-Path $ProjectRoot 'Game'))
$projectFile=Join-Path $projectPath 'project.godot'
$gui=$Godot -replace '_console\.exe$','.exe'
if(-not (Test-Path -LiteralPath $projectFile)){throw "Projeto principal ausente: $projectFile"}
if(-not (Test-Path -LiteralPath $gui)){throw "Godot .NET local ausente: $gui"}
$version=(& $Godot --version | Out-String).Trim()
if($version -notmatch '^4\.6\..*mono'){throw "Este projeto exige Godot 4.6 .NET. Encontrado: $version"}
$run=Join-Path $ProjectRoot ('PrivateReview/GodotEditorStarts/'+[DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffffff'))
if(Test-Path -LiteralPath $run){throw "Diretório de logs já existe; preservado: $run"}
New-Item -ItemType Directory -Path $run | Out-Null
Write-Output "Logs: $run"
Set-Location -LiteralPath $ProjectRoot
if(-not $SkipBuild){
    & dotnet build (Join-Path $projectPath 'Threadbound.csproj') --no-restore -m:1 -v minimal -p:UseSharedCompilation=false *> (Join-Path $run 'build.log')
    if($LASTEXITCODE -ne 0){Get-Content -LiteralPath (Join-Path $run 'build.log');throw 'O build C# falhou; consulte o log acima.'}
}
$arguments='--editor --path "'+$projectPath+'" --log-file "'+(Join-Path $run 'editor.log')+'" -- --mcp-server'
$process=Start-Process -FilePath $gui -ArgumentList $arguments -WorkingDirectory $ProjectRoot -WindowStyle Normal -RedirectStandardOutput (Join-Path $run 'console.log') -RedirectStandardError (Join-Path $run 'errors.log') -PassThru
[pscustomobject]@{Pid=$process.Id;Godot=$version;Executable=$gui;Project=$projectFile;Logs=$run} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'launch.json') -Encoding utf8
Write-Output "Editor iniciado. PID $($process.Id). Projeto: $projectFile"
Write-Output "Logs: $run"
