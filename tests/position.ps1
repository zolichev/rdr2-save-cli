param(
    [Parameter(Mandatory)][string]$Save,
    [string]$Cli = (Join-Path $PSScriptRoot '../dist/rdr2-save.exe')
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$dir = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('rdr2-position-' + [guid]::NewGuid()))
function Write-PositionPatch($File, $Coords) {
    $data = @{ format='rdr2-patch/v1'; sourceSha256=(Get-FileHash $File).Hash; values=@{position=$Coords} }
    $data | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $patch
}
function Test-PositionRejection($InputSave) {
    $PSNativeCommandUseErrorActionPreference = $false
    $message = & $Cli apply $InputSave $patch $invalid 2>&1
    if ($LASTEXITCODE -ne 1 -or (Test-Path $invalid) -or !($message -match 'error')) { throw 'Expected a JSON rejection' }
}
try {
    $patch = Join-Path $dir 'patch.json'
    $invalid = Join-Path $dir 'invalid'
    $copy = Join-Path $dir 'moved'
    $source = & $Cli position $Save | ConvertFrom-Json
    if (!$source.consistent -or $source.sha256 -ne (Get-FileHash $Save).Hash) { throw 'Unexpected source' }
    $point = (Get-Content (Join-Path $PSScriptRoot '../examples/position.json') -Raw | ConvertFrom-Json).values.position
    if ($point.x -eq $source.position.x) { $point.x += 1 }
    Write-PositionPatch $Save $point
    $plan = & $Cli plan $Save $patch | ConvertFrom-Json
    $result = & $Cli apply $Save $patch $copy | ConvertFrom-Json
    $check = & $Cli verify $copy | ConvertFrom-Json
    $after = & $Cli position $copy | ConvertFrom-Json
    if ($plan.changes.Count -ne 1 -or $plan.changes[0].path -ne 'position' -or
        $result.sha256 -ne $plan.sha256 -or $check.sha256 -ne $result.sha256 -or
        !$after.consistent -or $after.sha256 -ne $result.sha256) { throw 'Move failed' }
    foreach ($axis in 'x','y','z') {
        if ([single]$point.$axis -ne [single]$after.position.$axis) { throw "Wrong axis $axis" }
    }
    Write-PositionPatch $copy $point
    $repeat = & $Cli plan $copy $patch | ConvertFrom-Json
    if ($repeat.changes.Count -or $repeat.sha256 -ne $result.sha256) { throw 'Repeat changed file' }
    Write-PositionPatch $copy $source.position
    $restored = & $Cli apply $copy $patch (Join-Path $dir 'restored') | ConvertFrom-Json
    if ($restored.sha256 -ne $source.sha256) { throw 'Restored bytes differ' }
    foreach ($bad in @($null,42,@{x=1;y=2},@{x=1;y=2;z=3;w=4},@{x='1';y=2;z=3},@{x=1;y=2;z=4000})) {
        Write-PositionPatch $Save $bad
        Test-PositionRejection $Save
    }
    $section = Join-Path $dir 'world.json'
    $mismatch = Join-Path $dir 'divergent'
    $null = & $Cli section-export $Save S000 $section
    $world = Get-Content $section -Raw | ConvertFrom-Json -AsHashtable
    $key = @($world['values'].Keys | Where-Object { $_ -like '*/33E224A6/AEA2DF41/f32' })
    if ($key.Count -ne 1) { throw 'Unknown S000 schema' }
    $world['values'][$key[0]] = 42.5
    $world | ConvertTo-Json -Depth 8 -Compress | Set-Content $section
    $null = & $Cli section-import $Save $section $mismatch
    $view = & $Cli position $mismatch | ConvertFrom-Json
    if ($view.consistent -or $null -ne $view.position) { throw 'Mismatch missed' }
    Write-PositionPatch $mismatch $point
    Test-PositionRejection $mismatch
    if ((Get-FileHash $Save).Hash -ne $source.sha256) { throw 'Source changed' }
    "Position tests passed. Restored $($restored.sha256)"
} finally {
    foreach ($name in 'patch.json','moved','restored','world.json','divergent') {
        $file = Join-Path $dir $name
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
    if (!(Get-ChildItem -LiteralPath $dir -Force)) { Remove-Item -LiteralPath $dir }
}
