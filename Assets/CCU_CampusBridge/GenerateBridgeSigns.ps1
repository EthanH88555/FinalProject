Add-Type -AssemblyName System.Drawing
$textureDirectory = Join-Path $PSScriptRoot 'Textures'
[System.IO.Directory]::CreateDirectory($textureDirectory) | Out-Null
function Save-Plate($filename, $width, $height, $text, $background, $foreground, $fontSize) {
    $bitmap = New-Object System.Drawing.Bitmap($width, $height)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.Clear([System.Drawing.ColorTranslator]::FromHtml($background))
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $font = New-Object System.Drawing.Font('Microsoft JhengHei', $fontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml($foreground))
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = [System.Drawing.StringAlignment]::Center
    $format.LineAlignment = [System.Drawing.StringAlignment]::Center
    $rect = New-Object System.Drawing.RectangleF(8, 0, ($width-16), $height)
    $g.DrawString($text, $font, $brush, $rect, $format)
    $bitmap.Save((Join-Path $textureDirectory $filename), [System.Drawing.Imaging.ImageFormat]::Png)
    $font.Dispose(); $brush.Dispose(); $format.Dispose(); $g.Dispose(); $bitmap.Dispose()
}
Save-Plate 'GateBoothName.png' 1024 256 "國立中正大學`nNational Chung Cheng University" '#283B35' '#E2C880' 52
Save-Plate 'LakeName.png' 768 256 '寧靜湖' '#E1D5B9' '#475D52' 134
Save-Plate 'CampusBanner.png' 256 768 "CCU`n中`n正`n大`n學" '#285D75' '#F2EEE0' 100
Save-Plate 'Speed25.png' 256 256 '25' '#F6F2E4' '#22282A' 160
