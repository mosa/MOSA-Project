#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../../bin"
exec dotnet Mosa.Tool.Launcher.Console.dll Mosa.BareMetal.Nova.x86.dll -autostart -oMax -cores 4 -bootoptions serialdebug,novaui=consolemode "$@"
