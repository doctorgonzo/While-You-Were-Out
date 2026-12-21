# Draws the key icons in Resources/Keys: cream keycaps with dark letters, and the mouse. Run it from the repo's top folder.
param([string]$Out = 'Game/Assets/WhileYouWereOut/Resources/Keys', [string]$Sheet)
Add-Type -AssemblyName System.Drawing
$Out = (Resolve-Path $Out).Path
$fonts = New-Object Drawing.Text.PrivateFontCollection
$fonts.AddFontFile((Resolve-Path 'Game/Assets/WhileYouWereOut/Resources/Fonts/Bungee.ttf').Path)
$face = [Drawing.Color]::FromArgb(255, 0xf4, 0xf0, 0xe2); $side = [Drawing.Color]::FromArgb(255, 0xb3, 0xac, 0x98)
$ink = [Drawing.Color]::FromArgb(255, 0x0f, 0x14, 0x20); $pink = [Drawing.Color]::FromArgb(255, 0xf0, 0x7f, 0xa2)
$T = 128
$center = New-Object Drawing.StringFormat; $center.Alignment = 'Center'; $center.LineAlignment = 'Center'

function New-Round([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath; $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90); $p.CloseFigure(); , $p
}
function New-Page([int]$w, [int]$h) {
    $b = New-Object Drawing.Bitmap $w, $h; $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.InterpolationMode = 'HighQualityBicubic'
    $b, $g
}
function Add-Cap($g, [float]$x, [float]$y, [float]$w, [float]$h) {
    $k = $h / 128
    $g.FillPath((New-Object Drawing.SolidBrush $ink), (New-Round ($x + 2 * $k) ($y + 2 * $k) ($w - 4 * $k) ($h - 4 * $k) (24 * $k)))
    $g.FillPath((New-Object Drawing.SolidBrush $side), (New-Round ($x + 9 * $k) ($y + 9 * $k) ($w - 18 * $k) ($h - 18 * $k) (18 * $k)))
    $g.FillPath((New-Object Drawing.SolidBrush $face), (New-Round ($x + 9 * $k) ($y + 9 * $k) ($w - 18 * $k) ($h - 34 * $k) (18 * $k)))
}
function Add-Word($g, [string]$text, [float]$cx, [float]$cy, [float]$size) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddString($text, $fonts.Families[0], 0, $size, (New-Object Drawing.PointF 0, 0), [Drawing.StringFormat]::GenericTypographic)
    $b = $p.GetBounds(); $m = New-Object Drawing.Drawing2D.Matrix; $m.Translate($cx - $b.X - $b.Width / 2, $cy - $b.Y - $b.Height / 2); $p.Transform($m)
    $g.FillPath((New-Object Drawing.SolidBrush $ink), $p)
}
function Get-Wide([string]$text, [float]$size) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddString($text, $fonts.Families[0], 0, $size, (New-Object Drawing.PointF 0, 0), [Drawing.StringFormat]::GenericTypographic); $p.GetBounds().Width
}
function Add-Arrow($g, [float]$cx, [float]$cy, [float]$r, [int]$turn, $color) {
    $was = $g.Save(); $g.TranslateTransform($cx, $cy); $g.RotateTransform($turn)
    $pts = @((0, -1), (0.95, 0.05), (0.36, 0.05), (0.36, 0.9), (-0.36, 0.9), (-0.36, 0.05), (-0.95, 0.05)) | ForEach-Object { New-Object Drawing.PointF ($_[0] * $r), ($_[1] * $r) }
    $g.FillPolygon((New-Object Drawing.SolidBrush $color), [Drawing.PointF[]]$pts); $g.Restore($was)
}
$made = New-Object Collections.ArrayList
function Save-Icon([string]$name, $b, $g) {
    $g.Dispose()
    $b.Save("$Out\$name.png", [Drawing.Imaging.ImageFormat]::Png); [void]$made.Add($name)
    $meta = "$Out\$name.png.meta"
    if (-not (Test-Path $meta)) { # like the menu's, but any width, and with its edges looked after
        $lines = (Get-Content 'Game/Assets/WhileYouWereOut/Resources/Menu/icon_go_in.png.meta') -replace '^guid: .*', "guid: $([guid]::NewGuid().ToString('N'))" -replace 'nPOTScale: 1', 'nPOTScale: 0' -replace 'alphaIsTransparency: 0', 'alphaIsTransparency: 1' -replace 'textureCompression: 1', 'textureCompression: 0' -replace 'wrap([UV]): 0', 'wrap$1: 1'
        [IO.File]::WriteAllText($meta, ($lines -join "`n") + "`n")
    }
}

# Letters, numbers, and the keys with words on
foreach ($c in [char[]]'ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789') { $b, $g = New-Page $T $T; Add-Cap $g 0 0 $T $T; Add-Word $g "$c" 64 57 74; Save-Icon "$c".ToLower() $b $g }
$words = [ordered]@{ esc = 'ESC'; tab = 'TAB'; shift = 'SHIFT'; ctrl = 'CTRL'; alt = 'ALT'; space = 'SPACE'; enter = 'ENTER'; backspace = 'BACK'; caps_lock = 'CAPS'; right_shift = 'R SHIFT'; right_ctrl = 'R CTRL'; right_alt = 'R ALT'; '1_8' = '1-8' }
1..12 | ForEach-Object { $words["f$_"] = "F$_" }
foreach ($name in $words.Keys) {
    $w = [Math]::Max($T, [Math]::Ceiling((Get-Wide $words[$name] 48) + 56)); if ($name -eq 'space') { $w = 300 }
    $b, $g = New-Page $w $T; Add-Cap $g 0 0 $w $T; Add-Word $g $words[$name] ($w / 2) 57 48; Save-Icon $name $b $g
}
$b, $g = New-Page $T $T; Add-Cap $g 0 0 $T $T; Save-Icon 'blank' $b $g
foreach ($a in @(('up', 0), ('right', 90), ('down', 180), ('left', 270))) { $b, $g = New-Page $T $T; Add-Cap $g 0 0 $T $T; Add-Arrow $g 64 57 30 $a[1] $ink; Save-Icon "$($a[0])_arrow" $b $g }

# The four that move you, the way they sit on the keyboard
$b, $g = New-Page 384 256
foreach ($k in @(('W', 128, 0), ('A', 0, 128), ('S', 128, 128), ('D', 256, 128))) { Add-Cap $g $k[1] $k[2] 128 128; Add-Word $g $k[0] ($k[1] + 64) ($k[2] + 57) 74 }
Save-Icon 'wasd' $b $g

# The mouse, with the part that matters in pink
foreach ($m in 'left_mouse', 'right_mouse', 'middle_mouse', 'wheel_up', 'wheel_down', 'wheel', 'right_drag') {
    $w = if ($m -eq 'right_drag') { 160 } else { 100 }; $x = ($w - 84) / 2
    $b, $g = New-Page $w $T
    $g.FillPath((New-Object Drawing.SolidBrush $ink), (New-Round $x 2 84 124 40))
    $body = New-Round ($x + 7) 9 70 110 34
    $g.FillPath((New-Object Drawing.SolidBrush $face), $body)
    $g.SetClip($body)
    if ($m -eq 'left_mouse') { $g.FillRectangle((New-Object Drawing.SolidBrush $pink), [float]$x, 0, 42, 58) }
    if ($m -like 'right_*') { $g.FillRectangle((New-Object Drawing.SolidBrush $pink), [float]($x + 42), 0, 42, 58) }
    $pen = New-Object Drawing.Pen $ink, 6
    $g.DrawLine($pen, [float]$x, 58, [float]($x + 84), 58); $g.DrawLine($pen, [float]($x + 42), 0, [float]($x + 42), 58); $g.ResetClip()
    $lit = $m -like 'wheel*' -or $m -eq 'middle_mouse'
    $g.FillPath((New-Object Drawing.SolidBrush $ink), (New-Round ($x + 28) 18 28 40 13))
    $g.FillPath((New-Object Drawing.SolidBrush $(if ($lit) { $pink } else { $side })), (New-Round ($x + 33) 23 18 30 8))
    if ($m -in 'wheel_up', 'wheel') { Add-Arrow $g ($x + 42) $(if ($m -eq 'wheel') { 77 } else { 88 }) $(if ($m -eq 'wheel') { 13 } else { 21 }) 0 $ink }
    if ($m -in 'wheel_down', 'wheel') { Add-Arrow $g ($x + 42) $(if ($m -eq 'wheel') { 102 } else { 88 }) $(if ($m -eq 'wheel') { 13 } else { 21 }) 180 $ink }
    if ($m -eq 'right_drag') { foreach ($s in @((18, 270), (142, 90))) { Add-Arrow $g $s[0] 70 17 $s[1] $ink; Add-Arrow $g $s[0] 70 12 $s[1] $face } }
    Save-Icon $m $b $g
}
"$($made.Count) icons"

if ($Sheet) {
    $page, $g = New-Page 1500 640
    $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 0x6d, 0x9c, 0xd0))), 0, 0, 1500, 150)
    $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 0x22, 0x26, 0x2e))), 0, 150, 1500, 490)
    $f = New-Object Drawing.Font 'Arial', 21; $white = [Drawing.Brushes]::White
    $x = 30
    foreach ($h in @(('wasd', 'move'), ('shift', 'run'), ('space', 'jump'), ('e', 'use'), ('left_mouse', 'swing'), ('right_mouse', 'camera'))) {
        $i = [Drawing.Image]::FromFile("$Out\$($h[0]).png"); $tall = if ($h[0] -eq 'wasd') { 88 } else { 50 }; $w = $i.Width * $tall / $i.Height
        $g.DrawImage($i, [float]$x, [float](75 - $tall / 2), [float]$w, [float]$tall); $x += $w + 8; $g.DrawString($h[1], $f, $white, [float]$x, 58); $x += $g.MeasureString($h[1], $f).Width + 26; $i.Dispose()
    }
    $x = 30; $y = 180
    foreach ($n in $made) { $i = [Drawing.Image]::FromFile("$Out\$n.png"); $tall = if ($n -eq 'wasd') { 112 } else { 56 }; $w = $i.Width * $tall / $i.Height
        if ($x + $w -gt 1470) { $x = 30; $y += 72 }
        $g.DrawImage($i, [float]$x, [float]$y, [float]$w, [float]$tall); $x += $w + 12; $i.Dispose() }
    $page.Save($Sheet)
}
