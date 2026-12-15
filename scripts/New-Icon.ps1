# Package the approved artwork directly. Source rectangles are in original pixels.
param([string]$Destination = (Join-Path $PSScriptRoot '../src/RecoverDesk.App/Assets/RecoverDesk.ico'))
$ErrorActionPreference = 'Stop'
if ($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')) { throw 'Investigation' }
Add-Type -AssemblyName System.Drawing
$sizes = 16, 24, 32, 48, 64, 128, 256
$data = [Collections.Generic.List[byte[]]]::new()

$assets = Join-Path $PSScriptRoot '../src/RecoverDesk.App/Assets'
$source = Join-Path $PSScriptRoot '../docs/brand/SaveTrace.png'
if ((Get-FileHash -LiteralPath $source).Hash -ne '7EDBDA076C1949BAEF8B1B604EF4F3CBB9066D583879544E13BAFA959C74386C') {
    throw 'The approved master is required.'
}
$master = [Drawing.Bitmap]::new($source)
# The ICO alpha mask follows the outer contour and both openings of the orbit.
# All visible pixels come from the master at its original coordinates.
function Get-IconSource {
    $canvas=[Drawing.Bitmap]::new($master.Width,$master.Height)
    $context=[Drawing.Graphics]::FromImage($canvas)
    $mask=[Drawing.Drawing2D.GraphicsPath]::new()
    try {
        $mask.AddBezier(429,237,429,201,458,173,494,173)
        $mask.AddLine(494,173,668,173)
        $mask.AddBezier(668,173,689,173,696,180,714,198)
        $mask.AddLine(714,198,789,271)
        $mask.AddBezier(789,271,968,248,1005,364,854,470)
        $mask.AddBezier(854,470,861,513,843,550,818,574)
        $mask.AddBezier(818,574,812,605,786,625,755,625)
        $mask.AddLine(755,625,494,625)
        $mask.AddBezier(494,625,475,625,459,616,446,604)
        $mask.AddBezier(446,604,300,604,291,532,429,421)
        $mask.CloseFigure()
        $mask.AddBezier(429,430,337,501,329,560,431,570)
        $mask.AddLine(431,570,429,550)
        $mask.CloseFigure()
        $mask.AddBezier(797,278,953,260,967,351,846,441)
        $mask.AddBezier(846,441,839,426,829,413,817,403)
        $mask.AddLine(817,403,817,323)
        $mask.AddBezier(817,323,817,300,810,292,797,278)
        $mask.CloseFigure()
        $context.SetClip($mask)
        $context.DrawImageUnscaled($master,0,0)
        return $canvas
    } finally { $context.Dispose(); $mask.Dispose() }
}
$iconSource=Get-IconSource
function Export-BrandResource([string]$Name, [int]$Width, [int]$Height, [Drawing.Rectangle]$Region) {
    $bmp = [Drawing.Bitmap]::new($Width,$Height)
    $graphics = [Drawing.Graphics]::FromImage($bmp)
    $stream = [IO.MemoryStream]::new()
    try {
        $graphics.InterpolationMode = 'HighQualityBicubic'
        $graphics.PixelOffsetMode = 'HighQuality'
        $h = $Width * $Region.Height / $Region.Width
        $target = [Drawing.RectangleF]::new(0,($Height-$h)/2,$Width,$h)
        $pixels=if($Width -le 256){$iconSource}else{$master}
        $graphics.DrawImage($pixels,$target,[Drawing.RectangleF]$Region,[Drawing.GraphicsUnit]::Pixel)
        $bmp.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
        if ($Name) { [IO.File]::WriteAllBytes((Join-Path $assets $Name),$stream.ToArray()) }
        if ($Width -le 256) { $data.Add($stream.ToArray()) }
    } finally { $stream.Dispose(); $graphics.Dispose(); $bmp.Dispose() }
}
try {
    Export-BrandResource 'Splash.png' 440 440 ([Drawing.Rectangle]::new(0,0,1254,1254))
    Export-BrandResource 'Header.png' 408 288 ([Drawing.Rectangle]::new(49,117,1156,816))
    foreach ($size in $sizes) {
        $name = if ($size -eq 256) { 'Emblem.png' } else { '' }
        Export-BrandResource $name $size $size ([Drawing.Rectangle]::new(318,148,640,502))
    }
} finally { $iconSource.Dispose(); $master.Dispose() }
$full = [IO.Path]::GetFullPath($Destination)
$file = [IO.File]::Open($full, [IO.FileMode]::Create)
$writer = [IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $sizeByte = [byte]($sizes[$i] % 256)
        $writer.Write($sizeByte)
        $writer.Write($sizeByte)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$data[$i].Length)
        $writer.Write([uint32]$offset)
        $offset += $data[$i].Length
    }
    foreach ($png in $data) { $writer.Write($png) }
} finally { $writer.Dispose() }
$encoded=[Convert]::ToBase64String([IO.File]::ReadAllBytes("$assets/Splash.png"))
$banner='<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="1280" height="640" viewBox="0 0 1280 640" role="img" aria-label="SaveTrace — The File Time Machine"><rect width="1280" height="640" fill="#05192F"/><image x="320" y="0" width="640" height="640" xlink:href="data:image/png;base64,'+$encoded+'"/></svg>'
[IO.File]::WriteAllText("$PSScriptRoot/../docs/brand/banner.svg",$banner)
