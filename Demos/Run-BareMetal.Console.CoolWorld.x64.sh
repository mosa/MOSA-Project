#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../bin"
exec dotnet Mosa.Tool.Launcher.Console.dll Mosa.BareMetal.CoolWorld.x64.dll -autostart -x64 -uefi -oMax -bootoptions coolworldui=consolemode "$@"
