@echo off
rem PenProbeWpf (V0.5c): WPF window, pointer stack (EnablePointerSupport=true). Draw with the PEN for 15 seconds.
"%~dp0PenForLang.Tools.PenProbeWpf.exe" --wpf-pointer --seconds 15 %*
echo.
pause
