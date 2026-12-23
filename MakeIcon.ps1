# Optional. Run in Windows PowerShell (STA) if you change the vector logo.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$window=[Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'src\Main.xaml')))
$mark=$window.FindName('Mark')
$mark.Measure([Windows.Size]::new(40,40))
$mark.Arrange([Windows.Rect]::new(0,0,40,40))
$mark.UpdateLayout()
$target=Join-Path $PSScriptRoot 'src\App.ico'
$sizes=16,24,32,48,64,128,256
$icons=foreach($n in $sizes) {
    $visual=[Windows.Media.DrawingVisual]::new()
    $dc=$visual.RenderOpen()
    $dc.DrawRectangle([Windows.Media.VisualBrush]::new($mark),$null,[Windows.Rect]::new(0,0,$n,$n))
    $dc.Close()
    $img=[Windows.Media.Imaging.RenderTargetBitmap]::new($n,$n,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $img.Render($visual)
    $png=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($img))
    $stream=[IO.MemoryStream]::new()
    $png.Save($stream)
    [pscustomobject]@{Size=$n % 256; Bytes=$stream.ToArray()}
    $stream.Dispose()
}
$writer=[IO.BinaryWriter]::new([IO.File]::Open($target,[IO.FileMode]::CreateNew))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$icons.Count)
    $offset=6+16*$icons.Count
    foreach($icon in $icons) {
        $writer.Write([byte]$icon.Size)
        $writer.Write([byte]$icon.Size)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$icon.Bytes.Length)
        $writer.Write([int]$offset)
        $offset+=$icon.Bytes.Length
    }
    foreach($icon in $icons) { $writer.Write([byte[]]$icon.Bytes) }
} finally { $writer.Dispose() }
