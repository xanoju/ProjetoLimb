$ErrorActionPreference='Stop'
. "$PSScriptRoot\Environment.ps1"
& "$env:DOTNET_ROOT\dotnet.exe" run --project "$ProjectRoot\Tools\RulesAuditRunner\RulesAuditRunner.csproj" --no-launch-profile -- $ProjectRoot
if($LASTEXITCODE -ne 0){throw 'RulesAuditRunner failed'}
