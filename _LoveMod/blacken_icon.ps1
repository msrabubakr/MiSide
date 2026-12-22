# MiSide_icon.ico -> qora (black) versiya
Add-Type -AssemblyName System.Drawing

$src = "D:\MiSide\7launcher\MiSide_icon.ico"
$bytes = [System.IO.File]::ReadAllBytes($src)
$count = [BitConverter]::ToUInt16($bytes, 4)

$images = @()  # @{ W; H; PngBytes }

for ($i = 0; $i -lt $count; $i++) {
    $off = 6 + 16 * $i
    $w = [int]$bytes[$off];  if ($w -eq 0) { $w = 256 }
    $h = [int]$bytes[$off + 1]; if ($h -eq 0) { $h = 256 }
    $size = [int][BitConverter]::ToUInt32($bytes, $off + 8)
    $doff = [int][BitConverter]::ToUInt32($bytes, $off + 12)

    # Bitta rasmli ICO konteyner yasash: 6 bayt sarlavha + 16 bayt yozuv + rasm
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]1)
    $bw.Write([Byte]$(if ($w -ge 256) { 0 } else { $w }))
    $bw.Write([Byte]$(if ($h -ge 256) { 0 } else { $h }))
    $bw.Write([Byte]0); $bw.Write([Byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$size); $bw.Write([UInt32]22)
    $bw.Write($bytes, $doff, $size)
    $bw.Flush()
    $ms.Position = 0

    $icon = New-Object System.Drawing.Icon($ms)
    $bmp = $icon.ToBitmap()

    # Qora qilish: alfa saqlanadi, RGB = qora
    for ($y = 0; $y -lt $bmp.Height; $y++) {
        for ($x = 0; $x -lt $bmp.Width; $x++) {
            $c = $bmp.GetPixel($x, $y)
            if ($c.A -gt 0) {
                $bmp.SetPixel($x, $y, [System.Drawing.Color]::FromArgb($c.A, 0, 0, 0))
            }
        }
    }

    # PNG sifatida saqlash (ICO ichida PNG qo'llab-quvvatlanadi)
    $pngMs = New-Object System.IO.MemoryStream
    $bmp.Save($pngMs, [System.Drawing.Imaging.ImageFormat]::Png)
    $images += ,@($w, $h, $pngMs.ToArray())

    $icon.Dispose(); $bmp.Dispose(); $ms.Dispose()
}

# Yangi ICO yozish
$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($out)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $w = $img[0]; $h = $img[1]; $data = $img[2]
    $bw.Write([Byte]$(if ($w -ge 256) { 0 } else { $w }))
    $bw.Write([Byte]$(if ($h -ge 256) { 0 } else { $h }))
    $bw.Write([Byte]0); $bw.Write([Byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length); $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($img in $images) { $bw.Write($img[2]) }
$bw.Flush()

$dest = "D:\MiSide\7launcher\MiSide_icon_black.ico"
[System.IO.File]::WriteAllBytes($dest, $out.ToArray())
$bw.Dispose(); $out.Dispose()

Write-Output "Yasaldi: $dest ($((Get-Item $dest).Length) bytes, $($images.Count) ta o'lcham)"
