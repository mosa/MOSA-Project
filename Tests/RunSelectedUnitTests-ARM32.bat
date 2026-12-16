cd /d "%~dp0..\bin"
dotnet Mosa.Utility.UnitTests.dll -arm32 -filter Arm32RunnerTests -oMax -check %*
