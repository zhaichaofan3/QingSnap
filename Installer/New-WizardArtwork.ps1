$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-WizardBitmap([string]$Path, [int]$Width, [int]$Height, [bool]$Banner) {
    $bitmap = [Drawing.Bitmap]::new($Width, $Height)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $icon = [Drawing.Icon]::new((Join-Path $PSScriptRoot '..\Assets\QingSnap.ico'), 256, 256)
    try {
        if ($Banner) {
            $gradient = [Drawing.Drawing2D.LinearGradientBrush]::new(
                [Drawing.Rectangle]::new(0, 0, $Width, $Height),
                [Drawing.Color]::FromArgb(22, 89, 71),
                [Drawing.Color]::FromArgb(39, 133, 105), 70.0)
            try { $graphics.FillRectangle($gradient, 0, 0, $Width, $Height) } finally { $gradient.Dispose() }
            $ring = [Drawing.Pen]::new([Drawing.Color]::FromArgb(24, 255, 255, 255), 2)
            try {
                foreach ($size in @(230, 330, 430)) { $graphics.DrawEllipse($ring, 110, 470, $size, $size) }
            } finally { $ring.Dispose() }
            $graphics.DrawIcon($icon, [Drawing.Rectangle]::new(38, 70, 136, 136))
            $titleFont = [Drawing.Font]::new('Microsoft YaHei UI', 47, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
            $bodyFont = [Drawing.Font]::new('Microsoft YaHei UI', 25, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel)
            $labelFont = [Drawing.Font]::new('Segoe UI', 17, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
            $muted = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(204, 233, 221))
            try {
                $graphics.DrawString('轻截', $titleFont, [Drawing.Brushes]::White, 34, 240)
                $graphics.DrawString('QING SNAP', $labelFont, $muted, 39, 306)
                $graphics.DrawString("轻一点，`n截好每一刻。", $bodyFont, [Drawing.Brushes]::White, 36, 380)
                $graphics.DrawString('CAPTURE WHAT MATTERS', $labelFont, $muted, 38, 574)
            } finally { $titleFont.Dispose(); $bodyFont.Dispose(); $labelFont.Dispose(); $muted.Dispose() }
        } else {
            $graphics.Clear([Drawing.Color]::White)
            $graphics.DrawIcon($icon, [Drawing.Rectangle]::new(7, 7, 96, 96))
        }
        $bitmap.Save($Path, [Drawing.Imaging.ImageFormat]::Bmp)
    } finally { $icon.Dispose(); $graphics.Dispose(); $bitmap.Dispose() }
}

New-WizardBitmap (Join-Path $PSScriptRoot 'wizard-large.bmp') 328 628 $true
New-WizardBitmap (Join-Path $PSScriptRoot 'wizard-small.bmp') 110 110 $false
