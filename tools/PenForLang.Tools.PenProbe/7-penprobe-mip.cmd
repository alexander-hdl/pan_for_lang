@echo off
rem PenProbe (V0.5b), variant with EnableMouseInPointer(TRUE): the mouse also arrives as WM_POINTER (shows what the app would see in that mode).
"%~dp0PenForLang.Tools.PenProbe.exe" --enable-mouse-in-pointer %*
echo.
pause
