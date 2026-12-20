@echo off
rem Developer script: builds the self-contained V0 package for the protocol docs\spikes\V0-hardware.md.
rem Result: publish\win-x64\ (the program + InkLab + PenProbe + 0-mouse.cmd ... 7-penprobe-mip.cmd for the sandbox protocol and lesson-*.cmd for the V0.8 playtest) and publish\PenForLang-V0-win-x64.zip.
rem Run from anywhere; requires the .NET SDK from global.json.
setlocal
cd /d "%~dp0.."
if exist publish\win-x64 rmdir /s /q publish\win-x64
dotnet publish src\PenForLang.App.Wpf -c Release -r win-x64 --self-contained -o publish\win-x64
if errorlevel 1 exit /b 1
rem InkLab (V0.9) goes into the same folder (shared runtime and content). It is published to a temporary folder first and merged by
rem build\merge-publish.ps1, which STOPS if any overlapping file differs from the main package (no silent version mix).
if exist publish\inklab-tmp rmdir /s /q publish\inklab-tmp
dotnet publish tools\PenForLang.Tools.InkLab -c Release -r win-x64 --self-contained -o publish\inklab-tmp
if errorlevel 1 exit /b 1
powershell -NoProfile -ExecutionPolicy Bypass -File build\merge-publish.ps1 -Source publish\inklab-tmp -Target publish\win-x64
if errorlevel 1 (
  echo ERROR: InkLab publish conflicts with the main package, see above.
  exit /b 1
)
rmdir /s /q publish\inklab-tmp
rem PenProbe (V0.5b, plain Win32 window: which messages the pen produces) goes into the same folder by the same rule: temp folder + merge-publish.ps1.
if exist publish\penprobe-tmp rmdir /s /q publish\penprobe-tmp
dotnet publish tools\PenForLang.Tools.PenProbe -c Release -r win-x64 --self-contained -o publish\penprobe-tmp
if errorlevel 1 exit /b 1
powershell -NoProfile -ExecutionPolicy Bypass -File build\merge-publish.ps1 -Source publish\penprobe-tmp -Target publish\win-x64
if errorlevel 1 (
  echo ERROR: PenProbe publish conflicts with the main package, see above.
  exit /b 1
)
rmdir /s /q publish\penprobe-tmp
rem PenProbeWpf (V0.5c, the same probe inside a WPF window: where WM_POINTER disappears) - same rule.
if exist publish\penprobewpf-tmp rmdir /s /q publish\penprobewpf-tmp
dotnet publish tools\PenForLang.Tools.PenProbeWpf -c Release -r win-x64 --self-contained -o publish\penprobewpf-tmp
if errorlevel 1 exit /b 1
powershell -NoProfile -ExecutionPolicy Bypass -File build\merge-publish.ps1 -Source publish\penprobewpf-tmp -Target publish\win-x64
if errorlevel 1 (
  echo ERROR: PenProbeWpf publish conflicts with the main package, see above.
  exit /b 1
)
rmdir /s /q publish\penprobewpf-tmp
if exist publish\PenForLang-V0-win-x64.zip del publish\PenForLang-V0-win-x64.zip
powershell -NoProfile -Command "Compress-Archive -Path 'publish\win-x64\*' -DestinationPath 'publish\PenForLang-V0-win-x64.zip'"
if errorlevel 1 exit /b 1
echo.
echo Done: publish\win-x64 and publish\PenForLang-V0-win-x64.zip
