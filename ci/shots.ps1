# Zmenšený snímek autotestu jako anotace GitHub Actions (kontrola vzhledu bez stahování artefaktů).
# Anotace se ořezávají na 4096 znaků a krok smí vytvořit nejvýše 10 anotací – snímek se dělí na části po 4000 znacích.
param([string]$Dir = "shots", [string]$Name = "start", [int]$Width = 1100, [int]$Quality = 50)
Add-Type -AssemblyName System.Drawing
$f = Get-ChildItem -Path $Dir -Filter "??-$Name.png" | Select-Object -First 1
if (-not $f) { Write-Output "Snímek $Name nenalezen"; exit 0 }
$codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq 'image/jpeg' }
$ep = New-Object System.Drawing.Imaging.EncoderParameters(1)
$ep.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter([System.Drawing.Imaging.Encoder]::Quality, [long]$Quality)
$img = [System.Drawing.Image]::FromFile($f.FullName)
$w = [Math]::Min($Width, $img.Width); $h = [int]($img.Height * $w / $img.Width)
$bmp = New-Object System.Drawing.Bitmap($w, $h); $g = [System.Drawing.Graphics]::FromImage($bmp)
$g.InterpolationMode = 'HighQualityBicubic'; $g.DrawImage($img, 0, 0, $w, $h); $g.Dispose(); $img.Dispose()
$ms = New-Object System.IO.MemoryStream; $bmp.Save($ms, $codec, $ep); $bmp.Dispose()
$b64 = [Convert]::ToBase64String($ms.ToArray()); $chunk = 4000
$cnt = [Math]::Ceiling($b64.Length / $chunk)
if ($cnt -gt 45) { $cnt = 45; Write-Output "::warning::Snímek $Name je příliš velký, bude oříznut" }
$step = [int]$env:SHOT_STEP
for ($i = $step * 9; $i -lt [Math]::Min($cnt, ($step + 1) * 9); $i++) {
  $part = $b64.Substring($i * $chunk, [Math]::Min($chunk, $b64.Length - $i * $chunk))
  Write-Output "::notice title=shot-$Name-$($i+1)-of-$cnt::$part"
}
