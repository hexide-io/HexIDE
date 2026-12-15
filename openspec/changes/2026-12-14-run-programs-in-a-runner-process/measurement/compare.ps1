param([string] $A, [string] $B)
Add-Type -AssemblyName System.Drawing
$imageA = [System.Drawing.Bitmap]::FromFile($A)
$imageB = [System.Drawing.Bitmap]::FromFile($B)
$w = $imageA.Width; $h = $imageA.Height
if ($w -ne $imageB.Width -or $h -ne $imageB.Height) { "size differs: ${w}x${h} vs $($imageB.Width)x$($imageB.Height)"; return }
$diff = 0
for ($y = 0; $y -lt $h; $y++) {
    for ($x = 0; $x -lt $w; $x++) {
        if ($imageA.GetPixel($x, $y).ToArgb() -ne $imageB.GetPixel($x, $y).ToArgb()) { $diff++ }
    }
}
"${w}x${h}: $diff of $($w * $h) pixels differ"
