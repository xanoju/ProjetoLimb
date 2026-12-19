$ErrorActionPreference='Stop'
$taskProjectRoot=Split-Path -Parent $PSScriptRoot
$taskResearchRoot=[System.IO.Path]::GetFullPath((Join-Path $taskProjectRoot '..\limbus-analysis'))
$taskBaseline=Get-Content (Join-Path $taskProjectRoot 'Reports\ResearchBaseline.json') -Raw | ConvertFrom-Json
$taskFindings=@()
foreach($taskRecord in $taskBaseline){
    $taskPath=Join-Path $taskResearchRoot $taskRecord.path
    if(!(Test-Path -LiteralPath $taskPath)){$taskFindings+=[pscustomobject]@{path=$taskRecord.path;problem='missing'};continue}
    $taskActual=(Get-FileHash -LiteralPath $taskPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if($taskActual -ne $taskRecord.sha256){$taskFindings+=[pscustomobject]@{path=$taskRecord.path;problem='changed';expected=$taskRecord.sha256;actual=$taskActual}}
}
$taskReport=[pscustomobject]@{utc=[DateTime]::UtcNow.ToString('o');researchRoot=$taskResearchRoot;filesChecked=$taskBaseline.Count;bytesChecked=($taskBaseline|Measure-Object bytes -Sum).Sum;unchanged=($taskFindings.Count -eq 0);differences=$taskFindings}
$taskReport | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $taskProjectRoot 'Reports\ResearchIntegrity.json')
$taskReport | ConvertTo-Json -Depth 8
if($taskFindings.Count -gt 0){exit 1}
