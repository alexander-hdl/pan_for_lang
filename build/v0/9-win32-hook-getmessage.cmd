@echo off
rem V0.5c diagnostics: Win32 pen source, WH_GETMESSAGE thread hook, the earliest level. Draw with the PEN; Esc closes; the report is saved on the Desktop.
start "" "%~dp0PenForLang.App.Wpf.exe" --sandbox --source win32 --pen-hook getmessage --dev --exit-after 15 %*
