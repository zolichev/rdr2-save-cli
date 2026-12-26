[CmdletBinding()]
param([string]$Source)
$ErrorActionPreference='Stop'
$folder=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Rdr2SaveCli'
$dest=Join-Path $folder 'UniversalSaveEditor.exe'
$expected='936CA77C1E32830F000347401F61B934B749F041F79164916E1215AEB04CD6F1'
if(Test-Path -LiteralPath $dest){
    if((Get-FileHash -LiteralPath $dest).Hash -ne $expected){throw "Different file already exists at $dest"}
    return $dest
}
New-Item -ItemType Directory -Force $folder | Out-Null
$tmp=Join-Path $folder ([guid]::NewGuid().ToString()+'.tmp')
try {
    if($Source){Copy-Item -LiteralPath $Source -Destination $tmp}
    else {
        Invoke-WebRequest 'https://github.com/Lucasifium/universal-save-editor/releases/download/v1.0.1/UniversalSaveEditor-1.0.1-windows-x64.exe' -OutFile $tmp
    }
    if((Get-FileHash -LiteralPath $tmp).Hash -ne $expected){throw 'Universal Save Editor SHA-256 mismatch'}
    [IO.File]::Move($tmp,$dest)
    $dest
} finally {
    if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp}
}
