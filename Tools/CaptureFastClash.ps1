param(
    [Parameter(Mandatory=$true)][ValidatePattern('^FastClash-[A-Za-z0-9-]+$')][string]$Run,
    [Parameter(Mandatory=$true)][ValidatePattern('^(Video|GUI)[0-9]+$')][string]$Pass,
    [switch]$Import
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Environment.ps1')
Set-Location -LiteralPath $ProjectRoot
$fastOutput=Join-Path $ProjectRoot ('PrivateReview\'+$Run)
if(-not(Test-Path -LiteralPath (Join-Path $fastOutput 'preservation-before.json'))){throw 'Missing preservation baseline'}
$fastPass=Join-Path $fastOutput $Pass
$fastLog=Join-Path $fastOutput ($Pass+'.log')
if((Test-Path -LiteralPath $fastPass) -or (Test-Path -LiteralPath $fastLog)){throw 'Refusing to overwrite previous capture'}
$fastSave=Join-Path $env:APPDATA 'Godot\app_userdata\Threadbound - Expedition Zero\expedition.json'
$fastBefore=if(Test-Path -LiteralPath $fastSave){(Get-FileHash -LiteralPath $fastSave -Algorithm SHA256).Hash}else{$null}
if($Import) {
    $fastImport=Join-Path $fastOutput ($Pass+'-import.log')
    if(Test-Path -LiteralPath $fastImport){throw 'Import log exists'}
    & $Godot --headless --editor --path Game --quit --log-file $fastImport
    if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
}
[string[]]$fastArguments=@('--path','Game','--resolution','1280x800','--log-file',$fastLog)
if($Pass.StartsWith('Video')) {
    $fastMovie=Join-Path $fastOutput ('fast-clash-'+$Pass+'.avi')
    if(Test-Path -LiteralPath $fastMovie){throw 'Movie exists'}
    $fastArguments+=@('--fixed-fps','60','--write-movie',$fastMovie,'--','--simultaneous-clash-video')
}else{
    # Screenshot PNG encoding is synchronous; use the controlled 60 Hz replay clock
    # so capture I/O cannot skip an entire 150 ms reveal window in this UI test.
    $fastArguments+=@('--fixed-fps','60','--audio-driver','Dummy','--','--simultaneous-clash-smoke')
}
$fastArguments+=@("--audit-run=$Run","--audit-pass=$Pass")
& $Godot @fastArguments
$fastCode=$LASTEXITCODE
if (Select-String -LiteralPath $fastLog -Pattern '^ERROR:|^SCRIPT ERROR:' -Quiet) {
    Write-Output 'Runtime errors found: capture rejected even if in-game assertions passed.'
    $fastCode=9
}
$fastAfter=if(Test-Path -LiteralPath $fastSave){(Get-FileHash -LiteralPath $fastSave -Algorithm SHA256).Hash}else{$null}
@{utc=[DateTime]::UtcNow.ToString('o');path=$fastSave;before=$fastBefore;after=$fastAfter;unchanged=($fastBefore -eq $fastAfter)} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $fastOutput ($Pass+'-save-guard.json')) -Encoding utf8
if($fastBefore -ne $fastAfter){throw 'Normal save changed'}
exit $fastCode
