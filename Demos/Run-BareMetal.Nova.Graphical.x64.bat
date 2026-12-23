cd /d "%~dp0..\bin"
Mosa.Tool.Launcher.Console.exe Mosa.BareMetal.Nova.x64.dll -autostart -x64 -uefi -oMax -cores 1 -memory 512 -bootoptions serialdebug,novaui=windows,experimental-x64-nova=1 %*
