param([Parameter(Mandatory)][string]$Save)
$ErrorActionPreference = 'Stop'
$cli = Join-Path $PSScriptRoot '..\rdr2-save.exe'
if (!(Test-Path -LiteralPath $cli)) { $cli = Join-Path $PSScriptRoot '..\dist\rdr2-save.exe' }
$info = & $cli verify $Save | ConvertFrom-Json
if ($LASTEXITCODE) { throw 'Save verification failed' }
$patch = @{
    format = 'rdr2-patch/v1'
    sourceSha256 = $info.sha256
    values = @{ title = 'CLI preview' }
}
$temp = [IO.Path]::GetTempFileName()
try {
    $patch | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $temp -Encoding utf8
    & $cli plan $Save $temp
    if ($LASTEXITCODE) { throw 'Preview failed' }
} finally {
    Remove-Item -LiteralPath $temp
}
