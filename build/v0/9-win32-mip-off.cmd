@echo off
rem V0.5c diagnostics: Win32 pen source, EnableMouseInPointer(FALSE) forced after the window is created. Draw with the PEN; Esc closes; the report is saved on the Desktop.
start "" "%~dp0PenForLang.App.Wpf.exe" --sandbox --source win32 --mip off --dev --exit-after 15 %*
