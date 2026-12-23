cd /d "%~dp0..\bin"
.\Mosa.Tool.Launcher.Console.exe Mosa.BareMetal.Nova.x86.dll -autostart -oMax -cores 4 -memory 512 -virtio-vga -host-screen -fullscreen -video -gui %*
