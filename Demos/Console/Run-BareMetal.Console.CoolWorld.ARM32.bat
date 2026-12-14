@echo off
pushd "%~dp0..\..\bin" || exit /b 1
dotnet Mosa.Tool.Launcher.Console.dll Mosa.BareMetal.CoolWorld.ARM32.dll -arm32 -bin -autostart -o0 -output-serial-connection true -timeout 3600 -bootoptions "serialdebug,coolworldui=consolemode" %*
set "result=%errorlevel%"
popd
exit /b %result%
