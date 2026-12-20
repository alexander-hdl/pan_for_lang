@echo off
rem Explicit synonym of 1-pen.cmd: WpfStylusPenSource in the WPF pointer stack (Switch.System.Windows.Input.Stylus.EnablePointerSupport=true).
start "" "%~dp0PenForLang.App.Wpf.exe" --sandbox --source wpf-pointer --dev --exit-after 900 %*
