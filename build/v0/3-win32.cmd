@echo off
rem Comparison run: the OLD source Win32PointerPenSource (WM_POINTER in the window hook, WPF stylus OFF, ADR-003).
rem On the XPPen machine it received no WM_POINTER (the pen came as a mouse); kept to compare after driver/settings changes.
start "" "%~dp0PenForLang.App.Wpf.exe" --sandbox --source win32 --dev --exit-after 900 %*
