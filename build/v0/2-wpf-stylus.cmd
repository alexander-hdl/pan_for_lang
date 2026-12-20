@echo off
rem Comparison run: the same WpfStylusPenSource, but in the old WPF stylus stack (WISP, DisableStylusAndTouchSupport=false).
rem Same writing scenario as 1-pen.cmd; the report shows what changes.
start "" "%~dp0PenForLang.App.Wpf.exe" --sandbox --source wpf-stylus --dev --exit-after 900 %*
