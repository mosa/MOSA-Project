cd /d "%~dp0..\bin"
Mosa.Utility.UnitTests.exe -arm32 -oMax -check -fuzzy -diag -stats -output-counters -output-map -output-hash %*
pause
