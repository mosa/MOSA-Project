cd /d "%~dp0..\bin"
dotnet Mosa.Tool.Launcher.Console.dll Mosa.BareMetal.Nova.x64.dll -autostart -x64 -uefi -oMax -cores 4 -memory 512 -gui -bootoptions experimental-x64-nova=1,wallpaper=mosa %*
