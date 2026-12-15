param([string] $In, [string] $Out)
Add-Type -AssemblyName System.Drawing
$image = [System.Drawing.Bitmap]::FromFile($In)
$copy = New-Object System.Drawing.Bitmap $image
$image.Dispose()
$c = $copy.GetPixel(100, 100)
$copy.SetPixel(100, 100, [System.Drawing.Color]::FromArgb(255, 255 - $c.R, 255 - $c.G, 255 - $c.B))
$copy.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$copy.Dispose()
