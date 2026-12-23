param([switch]$Test)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $options = @('/nologo','/codepage:65001','/utf8output','/platform:x64','/optimize+',
        '/r:System.Web.Extensions.dll','/r:System.Windows.Forms.dll','/r:System.Xaml.dll')
    foreach ($assembly in 'WindowsBase','PresentationCore','PresentationFramework') {
        $options += "/r:$framework\WPF\$assembly.dll"
    }
    [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'build'))
    if (Test-Path -LiteralPath 'src\Main.xaml') { $options += '/resource:src\Main.xaml,Main.xaml' }
    if (Test-Path -LiteralPath 'src\App.ico') { $options += '/win32icon:src\App.ico' }
    $sources = @(Get-ChildItem -Path 'src\*.cs' -File | ForEach-Object FullName)
    if ($Test) {
        $sources += 'tests\Tests.cs'
        $options += '/target:exe','/define:TESTS','/main:ClipBatch.Tests','/out:build\Tests.exe'
    } else {
        $options += '/target:winexe','/main:ClipBatch.Program','/out:build\OneBatch.exe'
    }
    & "$framework\csc.exe" @options @sources
    if ($LASTEXITCODE -ne 0) { throw "Compiler exit $LASTEXITCODE" }
} finally { Pop-Location }
