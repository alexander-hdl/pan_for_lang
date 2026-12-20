@echo off
rem Windowed run (default source wpf-pointer; not fullscreen, not topmost): needed to check strokes that leave the canvas and touches outside the window.
start "" "%~dp0PenForLang.App.Wpf.exe" --sandbox --windowed --dev --exit-after 900 %*
