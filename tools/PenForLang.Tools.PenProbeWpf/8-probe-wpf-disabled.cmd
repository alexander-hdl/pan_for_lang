@echo off
rem PenProbeWpf (V0.5c): WPF window, DisableStylusAndTouchSupport=true (as in the product). Draw with the PEN for 15 seconds.
rem Counts WM_POINTER at several levels (WH_GETMESSAGE, ThreadFilterMessage, window subclass, HwndSource hook). Report on the Desktop: probewpf-*.txt
"%~dp0PenForLang.Tools.PenProbeWpf.exe" --wpf-disable-stylus --seconds 15 %*
echo.
pause
