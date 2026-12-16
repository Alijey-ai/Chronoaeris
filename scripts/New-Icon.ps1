# Package the approved artwork directly. Source rectangles are in original pixels.
param([string]$Destination = (Join-Path $PSScriptRoot '../src/RecoverDesk.App/Assets/Chronoaeris.ico'))
$ErrorActionPreference = 'Stop'
if ($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')) { throw 'Investigation' }
Add-Type -AssemblyName System.Drawing
$sizes = 16, 24, 32, 48, 64, 128, 256
$data = [Collections.Generic.List[byte[]]]::new()

$assets = Join-Path $PSScriptRoot '../src/RecoverDesk.App/Assets'
$source = Join-Path $PSScriptRoot '../docs/brand/Chronoaeris.png'
if ((Get-FileHash -LiteralPath $source).Hash -ne '57B69E565BC2F108519239F7C466C630796BC01582F7B886819470DBB2668871') {
    throw 'The approved master is required.'
}
$master = [Drawing.Bitmap]::new($source)
# Remove only the dark navy matte. Sample the original emblem at native resolution.
function Get-IconSource {
    $canvas=[Drawing.Bitmap]::new(570,570)
    for($y=0;$y -lt 547;$y++){
        for($x=0;$x -lt 570;$x++){
            $pixel=$master.GetPixel(439+$x,117+$y)
            $coverage=[Math]::Max(($pixel.R+0.5*$pixel.G-33)/25,($pixel.G-31)/30)
            if($coverage -gt 0){
                $canvas.SetPixel($x,$y,[Drawing.Color]::FromArgb([int](255*[Math]::Min(1.0,$coverage)),$pixel))
            }
        }
    }
    return $canvas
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
    Export-BrandResource 'Splash.png' 616 462 ([Drawing.Rectangle]::new(0,0,1448,1086))
    Export-BrandResource 'Header.png' 612 360 ([Drawing.Rectangle]::new(78,132,1292,760))
    foreach ($size in $sizes) {
        $name = if ($size -eq 256) { 'Emblem.png' } else { '' }
        Export-BrandResource $name $size $size ([Drawing.Rectangle]::new(0,0,570,570))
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
$banner='<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="1280" height="640" viewBox="0 0 1280 640" role="img" aria-label="CHRONOAERIS — The File Time Machine"><rect width="1280" height="640" fill="#01051B"/><image x="213" y="0" width="854" height="640" xlink:href="data:image/png;base64,'+$encoded+'"/></svg>'
[IO.File]::WriteAllText("$PSScriptRoot/../docs/brand/banner.svg",$banner)
