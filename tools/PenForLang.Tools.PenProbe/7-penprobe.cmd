@echo off
rem PenProbe (V0.5b): plain Win32 window on the pen monitor, counts which Windows messages the pen produces. Draw with the PEN for 20 seconds.
rem Result: summary in this console + penprobe-*.txt / .jsonl on the Desktop. Options: --seconds N, --monitor N, --suppress, --report-dir <folder>.
"%~dp0PenForLang.Tools.PenProbe.exe" --plain %*
echo.
pause
