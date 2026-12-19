# Implementação local; busca seletiva inspirada no Creativebrook optimizer kit (MIT).
[CmdletBinding()]
param(
    [ValidateSet('files','search','slice')][string]$Mode='search',
    [string]$Pattern,
    [string[]]$Paths=@('Core','Presentation','Game/Scripts','Tools','Tests','CombatV2Tests','Docs'),
    [string]$File,
    [string]$ProjectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..')),
    [ValidateRange(1,2147483647)][int]$StartLine=1,
    [ValidateRange(0,2147483647)][int]$LineCount=40,
    [ValidateRange(0,2147483647)][int]$Limit=40,
    [switch]$Regex,
    [switch]$IncludeGenerated
)
$ErrorActionPreference='Stop'
$rootPath=(Resolve-Path -LiteralPath $ProjectRoot).Path.TrimEnd([IO.Path]::DirectorySeparatorChar)
function Resolve-ProjectPath([string]$relative) {
    $full=[IO.Path]::GetFullPath($(if([IO.Path]::IsPathRooted($relative)){$relative}else{Join-Path $rootPath $relative}))
    if(-not ($full.Equals($rootPath,[StringComparison]::OrdinalIgnoreCase) -or $full.StartsWith($rootPath+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase))){throw 'O caminho precisa permanecer dentro da raiz informada.'}
    if([IO.Path]::GetFileName($full) -match '^(\.env($|\.)|(auth|secrets|credentials)\.json$)'){throw 'Arquivo de credenciais excluído da leitura de contexto.'}
    return $full
}
if($Mode -eq 'slice') {
    if(-not $File){throw '-File é obrigatório em slice.'}
    $fullFile=Resolve-ProjectPath $File
    if(-not (Test-Path -LiteralPath $fullFile -PathType Leaf)){throw 'Arquivo de texto não encontrado.'}
    $rows=[Collections.Generic.List[object]]::new();$number=0;$hasMore=$false
    foreach($line in [IO.File]::ReadLines($fullFile,[Text.Encoding]::UTF8)){
        $number++;if($number -lt $StartLine){continue}
        if($LineCount -gt 0 -and $rows.Count -ge $LineCount){$hasMore=$true;break}
        $rows.Add([pscustomobject]@{line=$number;text=$line})
    }
    [pscustomobject]@{mode=$Mode;root=$rootPath;file=$File;start=$StartLine;returned=$rows.Count;hasMore=$hasMore;lines=@($rows.ToArray())} | ConvertTo-Json -Depth 5
    exit 0
}
if(-not (Get-Command rg -ErrorAction SilentlyContinue)){throw 'rg precisa estar disponível; nada foi instalado.'}
$requestedPaths=@($Paths | ForEach-Object {Resolve-ProjectPath $_})
$missingPaths=@($requestedPaths | Where-Object {-not (Test-Path -LiteralPath $_)})
$searchPaths=@($requestedPaths | Where-Object {Test-Path -LiteralPath $_})
if($searchPaths.Count -eq 0){throw 'Nenhum diretório de busca existe.'}
$rgArguments=@('--color','never')
if(-not $IncludeGenerated){
    foreach($glob in @('!**/.git/**','!**/.godot/**','!**/bin/**','!**/obj/**','!**/.tools/**','!**/PrivateReview/**','!**/node_modules/**','!**/Art/**','!**/Animations/**','!**/*.log','!**/*.uid','!**/auth.json','!**/secrets.json','!**/credentials.json','!**/.env','!**/.env.*')){$rgArguments+=@('--glob',$glob)}
}else{$rgArguments+=@('--hidden','--no-ignore')}
if($Mode -eq 'files'){$rgArguments+=@('--files','--')}
else{
    if(-not $Pattern){throw '-Pattern é obrigatório em search.'}
    $rgArguments+=@('--line-number','--with-filename','--no-heading');if(-not $Regex){$rgArguments+='--fixed-strings'}
    $rgArguments+=@('--regexp',$Pattern,'--')
}
$rgArguments+=$searchPaths
$raw=@(& rg @rgArguments 2>&1);$rgExit=$LASTEXITCODE
if($rgExit -gt 1){throw ('rg falhou: '+($raw -join [Environment]::NewLine))}
$results=@($raw | ForEach-Object {$_.ToString()} | Sort-Object)
if($Mode -eq 'files' -and $Pattern){$results=@($results | Where-Object {$_.IndexOf($Pattern,[StringComparison]::OrdinalIgnoreCase) -ge 0})}
$total=$results.Count;$shown=@(if($Limit -eq 0){$results}else{$results | Select-Object -First $Limit})
[pscustomobject]@{mode=$Mode;root=$rootPath;pattern=$Pattern;total=$total;returned=$shown.Count;truncated=($Limit -gt 0 -and $total -gt $Limit);missingPaths=$missingPaths;results=$shown} | ConvertTo-Json -Depth 4
exit 0
