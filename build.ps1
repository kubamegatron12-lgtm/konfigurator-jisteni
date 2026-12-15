# Sestavení ve Windows (PowerShell): instalátor a přenosná verze do složky dist\
# Potřebuje .NET SDK 10 (https://dotnet.microsoft.com) a NSIS 3 (makensis.exe v PATH nebo v "C:\Program Files (x86)\NSIS").
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = ([xml](Get-Content src\Kj.App\Kj.App.csproj)).Project.PropertyGroup.Version | Select-Object -First 1
$makensis = (Get-Command makensis -ErrorAction SilentlyContinue).Source
if (-not $makensis) { $makensis = "${env:ProgramFiles(x86)}\NSIS\makensis.exe" }
if (Test-Path dist) { Remove-Item dist -Recurse -Force }
dotnet test tests\Kj.Tests -c Release --nologo
dotnet publish src\Kj.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o dist\app --nologo
dotnet publish src\Kj.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist\portable --nologo
Copy-Item dist\portable\Konfigurator.exe "dist\Konfigurator-jisteni-$version-portable.exe"
& $makensis -V2 -INPUTCHARSET UTF8 "-DVERSION=$version" "-DVERSION4=$version.0" "-DSRC=$PWD\dist\app" "-DOUT=$PWD\dist\Konfigurator-jisteni-$version-setup.exe" "-DICON=$PWD\assets\icon.ico" installer\installer.nsi
Get-FileHash dist\Konfigurator-jisteni-*.exe -Algorithm SHA256 | Format-Table -AutoSize
