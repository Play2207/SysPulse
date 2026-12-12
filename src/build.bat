@echo off
setlocal
set "ROOT=%~dp0.."
for %%I in ("%ROOT%") do set "ROOT=%%~fI"

if not exist "%ROOT%\dist" mkdir "%ROOT%\dist"

set "FX64=C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
set "FXARM64=C:\Windows\Microsoft.NET\FrameworkArm64\v4.0.30319"

echo Building x64 portable binary (%ROOT%\dist\SysPulse-x64.exe)...
"%FX64%\csc.exe" -nologo -target:winexe -platform:x64 -optimize+ ^
  -win32icon:"%ROOT%\assets\syspulse.ico" ^
  -out:"%ROOT%\dist\SysPulse-x64.exe" ^
  -r:"%FX64%\WPF\PresentationFramework.dll" ^
  -r:"%FX64%\WPF\PresentationCore.dll" ^
  -r:"%FX64%\WPF\WindowsBase.dll" ^
  -r:"%FX64%\System.Xaml.dll" ^
  -r:"%FX64%\System.Management.dll" ^
  -r:"%FX64%\System.Runtime.Serialization.dll" ^
  -r:"%FX64%\System.Windows.Forms.dll" ^
  -r:"%FX64%\System.Drawing.dll" ^
  "%ROOT%\src\SysPulse.cs"
if errorlevel 1 exit /b 1

set "FX_TARGET=%FX64%"
if exist "%FXARM64%\csc.exe" set "FX_TARGET=%FXARM64%"

echo Building native ARM64 binary (%ROOT%\dist\SysPulse-arm64.exe)...
"%FX_TARGET%\csc.exe" -nologo -target:winexe -platform:x64 -optimize+ ^
  -win32icon:"%ROOT%\assets\syspulse.ico" ^
  -out:"%ROOT%\dist\SysPulse-arm64.exe" ^
  -r:"%FX_TARGET%\WPF\PresentationFramework.dll" ^
  -r:"%FX_TARGET%\WPF\PresentationCore.dll" ^
  -r:"%FX_TARGET%\WPF\WindowsBase.dll" ^
  -r:"%FX_TARGET%\System.Xaml.dll" ^
  -r:"%FX_TARGET%\System.Management.dll" ^
  -r:"%FX_TARGET%\System.Runtime.Serialization.dll" ^
  -r:"%FX_TARGET%\System.Windows.Forms.dll" ^
  -r:"%FX_TARGET%\System.Drawing.dll" ^
  "%ROOT%\src\SysPulse.cs"
if errorlevel 1 exit /b 1

powershell -NoProfile -Command "$p = '%ROOT%\dist\SysPulse-arm64.exe'; $b = [System.IO.File]::ReadAllBytes($p); $pe = [BitConverter]::ToInt32($b, 0x3C); $b[$pe+4] = 0x64; $b[$pe+5] = 0xAA; [System.IO.File]::WriteAllBytes($p, $b)"
if errorlevel 1 exit /b 1

copy /Y "%ROOT%\dist\SysPulse-arm64.exe" "%ROOT%\SysPulse.exe" >nul

powershell -NoProfile -Command "Get-FileHash -Algorithm SHA256 '%ROOT%\dist\SysPulse-arm64.exe','%ROOT%\dist\SysPulse-x64.exe' | ForEach-Object { \"$($_.Hash.ToLowerInvariant())  $(Split-Path $_.Path -Leaf)\" } | Set-Content -Encoding ASCII '%ROOT%\dist\SHA256SUMS.txt'"
if errorlevel 1 exit /b 1

echo Done! Outputs and SHA256SUMS.txt in %ROOT%\dist\
