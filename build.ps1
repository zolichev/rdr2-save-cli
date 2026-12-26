[CmdletBinding()]
param([string]$CoreRepo = "$PSScriptRoot\..\RDR2SaveEditor")
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $revision = 'f66ccffaea7ac0233fe9428bc1b89bcac10cad47'
    if (!(Test-Path -LiteralPath $CoreRepo)) {
        $CoreRepo = "$PSScriptRoot\tools\RDR2SaveEditor"
        if (!(Test-Path -LiteralPath $CoreRepo)) {
            git clone --no-checkout https://github.com/mustafayurdakul/RDR2SaveEditor.git $CoreRepo
            if ($LASTEXITCODE) { throw 'git clone failed' }
            git -C $CoreRepo checkout --detach $revision
            if ($LASTEXITCODE) { throw 'checkout failed' }
        }
    }
    $repo = (Resolve-Path -LiteralPath $CoreRepo).Path.Replace('\','/')
    $actual = git -c "safe.directory=$repo" -C $repo rev-parse HEAD
    if ($actual -ne $revision) { throw "Expected RDR2SaveEditor at $revision in $repo" }
    $dirty = git -c "safe.directory=$repo" -C $repo status --porcelain --untracked-files=all -- src/Rdr2Save.Core
    if ($LASTEXITCODE -or $dirty) { throw 'Core source tree is not clean' }

    $codec = "$PSScriptRoot\tools\UniversalSaveEditor.exe"
    New-Item -ItemType Directory -Force tools | Out-Null
    if (!(Test-Path -LiteralPath $codec)) {
        Invoke-WebRequest 'https://github.com/Lucasifium/universal-save-editor/releases/download/v1.0.1/UniversalSaveEditor-1.0.1-windows-x64.exe' -OutFile $codec
    }
    if ((Get-FileHash $codec).Hash -ne '936CA77C1E32830F000347401F61B934B749F041F79164916E1215AEB04CD6F1') {
        throw 'Codec SHA-256 mismatch'
    }
    $labels = "$PSScriptRoot\tools\rdr2_compendium.rs"
    if (!(Test-Path -LiteralPath $labels)) {
        Invoke-WebRequest 'https://raw.githubusercontent.com/Lucasifium/universal-save-editor/6be3cf286caea55b5c51d0823be7a306855b0c2b/src/fmt/rdr2_compendium.rs' -OutFile $labels
    }
    if ((Get-FileHash $labels).Hash -ne 'DF9777443B32CFC0DE7CB2259D5F113CF43EE2F4CBEA4CC1A3281F359BEBA21D') {
        throw 'Compendium SHA-256 mismatch'
    }
    dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true "-p:CoreDir=$repo/src/Rdr2Save.Core" -p:DebugType=None -o dist
    if ($LASTEXITCODE) { throw 'publish failed' }
    Get-FileHash .\dist\rdr2-save.exe
} finally {
    Pop-Location
}
