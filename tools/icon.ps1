# 第三版 mμ 声波图标。程序、窗口、标题栏和托盘共用同一张 256×256 原图。
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore
$root = Split-Path -Parent $PSScriptRoot
$blue = [Windows.Media.BrushConverter]::new().ConvertFromString('#78D2FF')
$ink = [Windows.Media.BrushConverter]::new().ConvertFromString('#0B1B28')
$visual = [Windows.Media.DrawingVisual]::new()
$dc = $visual.RenderOpen()
$dc.DrawRoundedRectangle($blue,$null,[Windows.Rect]::new(0,0,256,256),61.44,61.44)
$pen = [Windows.Media.Pen]::new($ink,22)
$pen.StartLineCap = $pen.EndLineCap = 'Round'
$pen.LineJoin = 'Round'

# 两个渐高的拱和右侧的 u 共用竖笔，圆弧与竖笔相切。
$path = 'M33,135 V107.5 C33,77.5 78,77.5 78,107.5 V148 ' +
        'M78,107.5 V80 C78,53.333 118,53.333 118,80 V196 ' +
        'M118,126 C118,172.667 188,172.667 188,126 M188,95 V161'
$dc.DrawGeometry($null,$pen,[Windows.Media.Geometry]::Parse($path))
$dc.DrawRoundedRectangle($ink,$null,[Windows.Rect]::new(210,97,22,44),11,11)
$dc.Close()
$frame = [Windows.Media.Imaging.RenderTargetBitmap]::new(256,256,96,96,[Windows.Media.PixelFormats]::Pbgra32)
$frame.Render($visual)
$encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($frame))

$stream = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($stream)
try {
    # 6 字节 ICO 文件头和一个 16 字节目录项。宽高为 0 表示 256。
    $writer.Write([byte[]](0,0,1,0,1,0, 0,0,0,0,1,0,32,0))
    $writer.Write([uint32]0)
    $writer.Write([uint32]22)
    $encoder.Save($stream)
    $stream.Position = 14
    $writer.Write([uint32]($stream.Length - 22))
    [IO.File]::WriteAllBytes("$root\src\Assets\app.ico", $stream.ToArray())
} finally {
    $writer.Dispose()
    $stream.Dispose()
}
