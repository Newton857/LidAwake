param(
    [string]$OutIcon = "$PSScriptRoot\LidAwake.ico"
)

$ErrorActionPreference = "Stop"

Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition (Get-Content "$PSScriptRoot\IconFactory.cs" -Raw -Encoding UTF8)

$sizes = @(16, 32, 48, 64, 256)
$pngBlobs = New-Object System.Collections.Generic.List[byte[]]

foreach ($sz in $sizes) {
    $bmp = [LidAwake.IconFactory]::RenderAppIconBitmap($sz)
    try {
        $ms = New-Object System.IO.MemoryStream
        try {
            $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
            $pngBlobs.Add($ms.ToArray())
        } finally {
            $ms.Dispose()
        }
    } finally {
        $bmp.Dispose()
    }
}

$outStream = [System.IO.File]::Create($OutIcon)
$writer = New-Object System.IO.BinaryWriter($outStream)
try {
    # ICONDIR header: Reserved=0, Type=1 (icon), Count=N
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)

    $offset = 6 + (16 * $sizes.Count)
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $sz = $sizes[$i]
        $blob = $pngBlobs[$i]
        $wByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
        $hByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }

        $writer.Write($wByte)            # bWidth
        $writer.Write($hByte)            # bHeight
        $writer.Write([byte]0)           # bColorCount
        $writer.Write([byte]0)           # bReserved
        $writer.Write([uint16]1)         # wPlanes
        $writer.Write([uint16]32)        # wBitCount
        $writer.Write([uint32]$blob.Length)
        $writer.Write([uint32]$offset)
        $offset += $blob.Length
    }

    foreach ($blob in $pngBlobs) {
        $writer.Write($blob)
    }
} finally {
    $writer.Dispose()
    $outStream.Dispose()
}

Write-Output "Generated icon: $OutIcon ($((Get-Item $OutIcon).Length) bytes)"
