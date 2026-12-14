cd %~dp0
cd ..\bin
Mosa.Tool.Launcher -autostart -x64 -uefi -o0 -output-asm -output-debug -output-hash -bootoptions coolworldui=consolemode Mosa.BareMetal.CoolWorld.x64.dll
