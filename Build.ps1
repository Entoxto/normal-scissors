$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

$sources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' |
    ForEach-Object { $_.FullName })
$exe = Join-Path $PSScriptRoot 'Нормальные ножницы.exe'
$manifest = Join-Path $PSScriptRoot 'src\app.manifest'
$icon = Join-Path $PSScriptRoot 'src\Scissors.ico'
& $compiler /nologo /target:winexe /optimize+ /unsafe+ /codepage:65001 "/out:$exe" "/win32manifest:$manifest" "/win32icon:$icon" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Core.dll $sources
if ($LASTEXITCODE -ne 0) { throw "Сборка завершилась с кодом $LASTEXITCODE." }
