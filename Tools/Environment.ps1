$ErrorActionPreference='Stop'
$ProjectRoot=Split-Path -Parent $PSScriptRoot
$env:DOTNET_ROOT=Join-Path $ProjectRoot '.tools\dotnet'
$env:PATH=$env:DOTNET_ROOT+';'+$env:PATH
$env:DOTNET_CLI_HOME=Join-Path $ProjectRoot '.tools\dotnet-home'
$env:NUGET_PACKAGES=Join-Path $ProjectRoot '.tools\nuget'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$env:APPDATA=Join-Path $ProjectRoot '.tools\appdata'
New-Item -ItemType Directory -Path $env:APPDATA -Force | Out-Null
$Godot=Join-Path $ProjectRoot '.tools\godot\Godot_v4.6-stable_mono_win64\Godot_v4.6-stable_mono_win64_console.exe'
