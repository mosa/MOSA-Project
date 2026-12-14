@echo off
pushd "%~dp0..\bin" || exit /b 1
dotnet Mosa.Tool.Launcher.Console.dll Mosa.BareMetal.TestWorld.ARM32.dll -arm32 -bin -test -o0 -timeout 120
set "result=%errorlevel%"
popd
exit /b %result%
