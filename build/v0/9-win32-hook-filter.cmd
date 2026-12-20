@echo off
rem V0.5c diagnostics: Win32 pen source, WM_POINTER taken from ComponentDispatcher.ThreadFilterMessage (any window of the thread). Draw with the PEN; Esc closes; the report is saved on the Desktop.
start "" "%~dp0PenForLang.App.Wpf.exe" --sandbox --source win32 --pen-hook filter --dev --exit-after 15 %*
