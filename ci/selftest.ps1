# Spustí autotest rozhraní nativní aplikace na Windows a vypíše výsledky jako anotace GitHub Actions.
param([string]$Exe = "dist\app\Konfigurator.exe", [string]$Out = "shots")
$ErrorActionPreference = 'Continue'
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$out = (Resolve-Path $Out).Path
$p = Start-Process -FilePath $Exe -ArgumentList '--selftest', "`"$out`"" -PassThru
if (-not $p.WaitForExit(600000)) { Write-Output "::error title=Autotest::Aplikace neskončila do 10 minut"; $p.Kill(); exit 1 }
$code = $p.ExitCode
$rep = Join-Path $out 'report.txt'
if (Test-Path $rep) {
  $lines = Get-Content $rep -Encoding UTF8
  foreach ($l in $lines) { if ($l.StartsWith('FAIL')) { Write-Output "::error title=Autotest rozhraní::$l" } }
  $msg = ($lines -join '%0A')
  Write-Output "::notice title=Autotest rozhraní (exit $code)::$msg"
  Get-Content $rep -Encoding UTF8
} else {
  Write-Output "::error title=Autotest::Protokol report.txt nevznikl (exit $code)"
}
$log = Get-ChildItem -Path $env:TEMP -Recurse -Filter 'chyby.log' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($log) { $t = (Get-Content $log.FullName -Raw -Encoding UTF8); Write-Output "::warning title=chyby.log::$($t.Substring(0, [Math]::Min(6000, $t.Length)).Replace("`r",'').Replace("`n",'%0A'))" }
exit $code
