param([string]$Destination)
$ErrorActionPreference='Stop'
if (!$Destination) { $Destination=Join-Path $PSScriptRoot 'dist' }
$Destination=[IO.Directory]::CreateDirectory($Destination).FullName
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression
& "$PSScriptRoot\Build.ps1"
& "$PSScriptRoot\Test.ps1"
$binary=Join-Path $PSScriptRoot 'build\OneBatch.exe'
$version=[Diagnostics.FileVersionInfo]::GetVersionInfo($binary).FileVersion -replace '\.0$',''
$stem="OneBatch-$version"
$docs=@('LICENSE','THIRD_PARTY_NOTICES.md','README.md','README.en.md','CONTRIBUTING.md',
    'docs/testing.md','docs/zh.png','docs/en.png')
# Explicit allowlist. Local media, FFmpeg binaries and user preferences are never collected.
$source=$docs+@('.gitignore','Build.ps1','MakeIcon.ps1','Pack.ps1','Test.ps1','tests/Tests.cs',
    'src/App.ico','src/Main.xaml','src/Brand.cs','src/MainView.cs','src/QueueView.cs',
    'src/Preferences.cs','src/Preset.cs','src/Media.cs','src/Catalog.cs','src/Batch.cs')
function New-OneBatchArchive([string]$kind,[string[]]$files) {
    $target=Join-Path $Destination "$stem-$kind.zip"
    $zip=[IO.Compression.ZipFile]::Open($target,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($f in $files) {
            $entry=$f -replace '^build/',''
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PSScriptRoot $f),"$stem/$entry")
        }
    } finally { $zip.Dispose() }
    Write-Output $target
}
New-OneBatchArchive 'source' $source
New-OneBatchArchive 'win-x64' ($docs+@('build/OneBatch.exe'))
