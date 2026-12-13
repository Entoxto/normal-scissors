$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$src = Join-Path (Split-Path $PSScriptRoot) 'src'
$sources = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' | ForEach-Object { $_.FullName })
$test = Join-Path $env:TEMP ("ScissorsTest-" + [guid]::NewGuid() + ".exe")
try {
    & $compiler /nologo /target:exe /main:Smoke /unsafe+ /codepage:65001 "/out:$test" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Core.dll $sources (Join-Path $PSScriptRoot 'Smoke.cs')
    if ($LASTEXITCODE -ne 0) { throw "Test compilation failed." }
    & $test
    if ($LASTEXITCODE -ne 0) { throw "Smoke tests failed." }
} finally {
    if (Test-Path -LiteralPath $test) { Remove-Item -LiteralPath $test }
}
