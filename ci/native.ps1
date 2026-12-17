# Sestaví nativní knihovnu kjcore (NativeAOT, win-x64) s rozhraním C, přeloží ukázku a testy v C
# překladačem MSVC, spustí je a porovná výstup s řízenou implementací. Výsledky jako anotace GitHub Actions.
param([string]$Out = "dist\kjcore")
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = $PSScriptRoot | Split-Path
Set-Location $root
function Note([string]$title, [string]$text, [string]$kind = 'notice') {
  $t = $text.Replace("`r", '').Replace('%', '%25').Replace("`n", '%0A')
  if ($t.Length -gt 4000) { $t = $t.Substring(0, 4000) }
  Write-Output "::${kind} title=${title}::$t"
}
function Run([string]$title, [scriptblock]$cmd) {
  $o = (& $cmd 2>&1 | Out-String)
  $code = $LASTEXITCODE
  Write-Output $o
  Note "$title (exit $code)" $o ($(if ($code -eq 0) { 'notice' } else { 'error' }))
  if ($code -ne 0) { throw "$title selhalo (exit $code)" }
}

# prostředí MSVC x64 (NativeAOT ho potřebuje k linkování, ukázka k překladu)
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
Import-Module (Join-Path $vs 'Common7\Tools\Microsoft.VisualStudio.DevShell.dll')
Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64' | Out-Null

$version = ([xml](Get-Content src\Kj.Native\Kj.Native.csproj)).Project.PropertyGroup.Version | Select-Object -First 1
if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
New-Item -ItemType Directory -Force -Path "$Out\bin", "$Out\lib", "$Out\include", "$Out\examples", "$Out\docs" | Out-Null

dotnet publish src\Kj.Native -c Release -r win-x64 -o "$Out\bin" --nologo
if ($LASTEXITCODE -ne 0) { throw "publish selhal" }
# import knihovna: z mezivýstupu NativeAOT, jinak vytvořená z exportů DLL
$lib = Get-ChildItem src\Kj.Native\obj -Recurse -Filter kjcore.lib -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($lib) { Copy-Item $lib.FullName "$Out\lib\kjcore.lib" }
else {
  $names = (dumpbin /nologo /exports "$Out\bin\kjcore.dll") | Select-String '\s(kj_\w+)$' | ForEach-Object { $_.Matches[0].Groups[1].Value }
  @('LIBRARY kjcore', 'EXPORTS') + $names | Set-Content "$Out\lib\kjcore.def" -Encoding ascii
  lib /nologo /machine:x64 "/def:$Out\lib\kjcore.def" "/out:$Out\lib\kjcore.lib" | Out-Null
  Remove-Item "$Out\lib\kjcore.def"
}
Get-ChildItem "$Out\bin" | Where-Object { $_.Name -notmatch '^kjcore\.(dll|pdb)$' } | Remove-Item -Force
Run 'Exporty kjcore.dll' { dumpbin /nologo /exports "$Out\bin\kjcore.dll" | Select-String 'kj_' }

Copy-Item include\kjcore.h "$Out\include\"
Copy-Item examples\c\example.c "$Out\examples\"
Copy-Item docs\C-API.md "$Out\docs\"
if (Test-Path docs\INTEGRACE.md) { Copy-Item docs\INTEGRACE.md "$Out\docs\" }

# překlad ukázky a testů v C (MSVC)
$work = "dist\c-test"
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force -Path $work | Out-Null
Copy-Item "$Out\bin\kjcore.dll" $work
foreach ($src in @('examples\c\example.c', 'tests\c\smoke.c', 'tests\c\replay.c')) {
  $name = [IO.Path]::GetFileNameWithoutExtension($src)
  Run "MSVC: $name.c" { cl /nologo /W4 /utf-8 /D_CRT_SECURE_NO_WARNINGS /I include $src "/Fe:$work\$name.exe" "/Fo:$work\$name.obj" /link "$Out\lib\kjcore.lib" }
}
Push-Location $work
try {
  Run 'Ukázka v C (example.exe)' { .\example.exe }
  Run 'Kouřový test v C (smoke.exe)' { .\smoke.exe ukazka.kjp }
} finally { Pop-Location }

# porovnání nativní knihovny s řízenou implementací na referenčních projektech
python tests\c\make_requests.py "$work\req.jsonl"
Run 'Přehrání přes kjcore.dll' { & "$work\replay.exe" "$work\req.jsonl" "$work\native.jsonl" "$work\s1\db.json" }
dotnet run --project tests\Kj.Replay -c Release -- "$work\req.jsonl" "$work\managed.jsonl" "$work\s2\db.json"
$h1 = (Get-FileHash "$work\native.jsonl").Hash; $h2 = (Get-FileHash "$work\managed.jsonl").Hash
$fails = (Select-String -Path "$work\native.jsonl" -Pattern '"ok":false').Count
if ($h1 -ne $h2) { Note 'Porovnání nativní × řízená' "ROZDÍL: $h1 × $h2" 'error'; throw 'výstupy se liší' }
Note 'Porovnání nativní × řízená' "SHODA bajt po bajtu ($((Get-Content "$work\req.jsonl").Count) požadavků, chybových odpovědí: $fails), SHA-256 $h1"

$zip = "dist\kjcore-$version-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path "$Out\*" -DestinationPath $zip
$size = (Get-Item "$Out\bin\kjcore.dll").Length
Note 'Balík kjcore' "$zip; kjcore.dll $([Math]::Round($size / 1MB, 1)) MB; SHA-256 $((Get-FileHash $zip).Hash)"
