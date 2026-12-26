Push-Location $PSScriptRoot
try {
    dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=None -o dist
    if ($LASTEXITCODE) { throw 'publish failed' }
    Get-FileHash .\dist\rdr2-save.exe
} finally {
    Pop-Location
}
