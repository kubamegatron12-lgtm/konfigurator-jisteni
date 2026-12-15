# Zmenšené snímky autotestu jako anotace (kontrola vzhledu bez stahování artefaktů). Job $Part zpracuje dávku částí.
param([string]$Dir = "shots", [int]$Part = 0, [int]$PerJob = 45, [int]$Chunk = 30000)
Add-Type -AssemblyName System.Drawing
$names = 'start','vykres-ac','vyber','panel-msg','panel-list','panel-bom','kusovnik-zakazka','dialog-ac','dialog-prj','sprava-vyrobku','svetle','tisk-kusovniku','dialog-ac-vysledky','vykres-dc','dialog-pv','aktualizace','panel-norm','dialog-ac-artikly','vykres-ac-cela','dialog-dc','dialog-ws','panel-dcc','panel-cmp'
$codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq 'image/jpeg' }
$ep = New-Object System.Drawing.Imaging.EncoderParameters(1)
$ep.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter([System.Drawing.Imaging.Encoder]::Quality, [long]55)
$chunks = @()
foreach ($n in $names) {
  $f = Get-ChildItem -Path $Dir -Filter "??-$n.png" | Select-Object -First 1; if (-not $f) { continue }
  $img = [System.Drawing.Image]::FromFile($f.FullName)
  $w = [Math]::Min(1200, $img.Width); $h = [int]($img.Height * $w / $img.Width)
  $bmp = New-Object System.Drawing.Bitmap($w, $h); $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.InterpolationMode = 'HighQualityBicubic'; $g.DrawImage($img, 0, 0, $w, $h); $g.Dispose(); $img.Dispose()
  $ms = New-Object System.IO.MemoryStream; $bmp.Save($ms, $codec, $ep); $bmp.Dispose()
  $b64 = [Convert]::ToBase64String($ms.ToArray())
  $cnt = [Math]::Ceiling($b64.Length / $Chunk)
  for ($i = 0; $i -lt $cnt; $i++) { $chunks += ,@("shot-$n-$($i+1)-of-$cnt", $b64.Substring($i * $Chunk, [Math]::Min($Chunk, $b64.Length - $i * $Chunk))) }
}
$from = $Part * $PerJob; $to = [Math]::Min($chunks.Count, $from + $PerJob)
Write-Output "Částí celkem $($chunks.Count), job $Part posílá $from..$($to-1)"
# nejvýše 10 anotací na krok: tento skript se volá v krocích s parametrem -Step
for ($k = $from; $k -lt $to; $k++) { if ([int](($k - $from) / 9) -eq $env:SHOT_STEP) { Write-Output "::notice title=$($chunks[$k][0])::$($chunks[$k][1])" } }
