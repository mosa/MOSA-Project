@echo off
setlocal
pushd "%~dp0..\bin" || exit /b 1
if "%~1"=="" (
  dotnet Mosa.Utility.UnitTests.dll -arm32 -filter Arm32RunnerTests -o0 -check
) else (
  dotnet Mosa.Utility.UnitTests.dll -arm32 -o0 -check %*
)
set "result=%errorlevel%"
popd
exit /b %result%
