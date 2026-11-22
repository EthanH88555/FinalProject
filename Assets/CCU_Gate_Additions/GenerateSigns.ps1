Add-Type -AssemblyName System.Drawing
$outputDir = Join-Path $PSScriptRoot 'Textures'
[System.IO.Directory]::CreateDirectory($outputDir) | Out-Null
function Make-Sign($name, $width, $height, $text, $vertical, $background) {
    $bitmap = New-Object System.Drawing.Bitmap($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.Clear([System.Drawing.ColorTranslator]::FromHtml($background))
    $graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $fontSize = if ($vertical) { 160 } else { 125 }
    $font = New-Object System.Drawing.Font('Microsoft JhengHei', $fontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $gold = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml('#E9C875'))
    $shadow = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml('#59432A'))
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = [System.Drawing.StringAlignment]::Center
    $format.LineAlignment = [System.Drawing.StringAlignment]::Center
    if ($vertical) {
        $step = $height / $text.Length
        for($i=0; $i -lt $text.Length; $i++) {
            $rect = New-Object System.Drawing.RectangleF(0, ($i*$step), $width, $step)
            $shadowRect = New-Object System.Drawing.RectangleF(4, ($i*$step+4), $width, $step)
            $graphics.DrawString([string]$text[$i], $font, $shadow, $shadowRect, $format)
            $graphics.DrawString([string]$text[$i], $font, $gold, $rect, $format)
        }
    } else {
        $rect = New-Object System.Drawing.RectangleF(0,0,$width,$height)
        $graphics.DrawString($text,$font,$gold,$rect,$format)
    }
    $bitmap.Save((Join-Path $outputDir $name), [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose(); $bitmap.Dispose(); $font.Dispose(); $gold.Dispose(); $shadow.Dispose(); $format.Dispose()
}
Make-Sign 'UniversityVertical.png' 256 1536 '國立中正大學' $true '#E1DFCF'
Make-Sign 'UniversityHorizontal.png' 1536 256 '國立中正大學' $false '#683E3A'
Make-Sign 'BusStop.png' 1024 256 '中正大學　公車站' $false '#254F4C'
