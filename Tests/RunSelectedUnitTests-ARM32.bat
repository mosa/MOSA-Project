cd /d "%~dp0..\bin"
if "%~1"=="" (
  dotnet Mosa.Utility.UnitTests.dll -arm32 -filter Arm32RunnerTests -oMax -check
) else (
  dotnet Mosa.Utility.UnitTests.dll -arm32 -oMax -check %*
)
