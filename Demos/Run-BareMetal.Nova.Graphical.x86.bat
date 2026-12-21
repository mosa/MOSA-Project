cd /d "%~dp0..\bin"
.\Mosa.Tool.Launcher.Console.exe Mosa.BareMetal.Nova.x86.dll -autostart -oMax -cores 4 -virtio-vga -video -video-width 1280 -video-height 720 -include NovaAssets -bootoptions serialdebug,novaui=windows,windowsdisplay=virtio,wallpaper=nova,secondary-processors=1,experimental-secondary-scheduler=1 %*
