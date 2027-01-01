@ECHO OFF
PUSHD "%~dp0"
IF ERRORLEVEL 1 EXIT /B 1

dotnet build ..\Mosa.sln -nologo --configuration Debug
IF ERRORLEVEL 1 GOTO :failed

dotnet build Mosa.UnitTests.Fuzzy\Mosa.UnitTests.Fuzzy.csproj -nologo --configuration Debug
IF ERRORLEVEL 1 GOTO :failed

POPD
EXIT /B 0

:failed
POPD
EXIT /B 1
