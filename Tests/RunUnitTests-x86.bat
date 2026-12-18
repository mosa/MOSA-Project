cd /d "%~dp0..\bin"
Mosa.Utility.UnitTests.exe -x86 -oMax -check -fuzzy -diag -stats -output-asm -output-counters -output-map -output-hash -test-workers 8 %*
pause
