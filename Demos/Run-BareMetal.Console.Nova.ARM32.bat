cd /d "%~dp0..\bin"
Mosa.Tool.Launcher.Console.exe Mosa.BareMetal.Nova.ARM32.dll -arm32 -bin -autostart -oMax -output-serial-connection true -timeout 3600 -bootoptions "serialdebug,novaui=consolemode" %*
