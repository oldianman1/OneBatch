param(
    [string]$ToolFolder,
    [string]$Scratch,
    [string]$WithAudio,
    [string]$Silent,
    [string]$ScreenshotFolder
)
$ErrorActionPreference='Stop'
& "$PSScriptRoot\Build.ps1" -Test
$exe=Join-Path $PSScriptRoot 'build\Tests.exe'
if ($ScreenshotFolder) {
    & $exe ([IO.Path]::GetFullPath($ScreenshotFolder))
} elseif ($ToolFolder -or $Scratch -or $WithAudio -or $Silent) {
    foreach ($item in @($ToolFolder,$Scratch,$WithAudio,$Silent)) {
        if (!$item -or !(Test-Path -LiteralPath $item)) {throw 'Pass existing tool folder, scratch folder, audio clip and silent clip.'}
    }
    $old=@($env:TEMP,$env:TMP,$env:TMPDIR)
    try {
        $env:TEMP=$env:TMP=$env:TMPDIR=(Resolve-Path -LiteralPath $Scratch).Path
        & $exe (Resolve-Path -LiteralPath $ToolFolder).Path $env:TEMP (Resolve-Path -LiteralPath $WithAudio).Path (Resolve-Path -LiteralPath $Silent).Path
    } finally { $env:TEMP,$env:TMP,$env:TMPDIR=$old }
} else {
    & $exe
}
if ($LASTEXITCODE -ne 0) {throw "Tests failed with code $LASTEXITCODE"}
