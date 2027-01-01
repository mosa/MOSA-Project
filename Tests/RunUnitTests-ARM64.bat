cd /d "%~dp0..\bin"
Mosa.Utility.UnitTests.exe -arm64 -oMax -check -diag -stats -output-counters -output-map -output-hash %*
pause
