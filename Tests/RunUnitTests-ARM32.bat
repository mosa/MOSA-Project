cd /d "%~dp0..\bin"
dotnet Mosa.Utility.UnitTests.dll -arm32 -oMax -check %*
