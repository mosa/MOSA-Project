#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../../bin"
exec dotnet Mosa.Tool.Launcher.Console.dll Mosa.BareMetal.CoolWorld.ARM32.dll -arm32 -bin -autostart -o0 -output-serial-connection true -timeout 3600 -bootoptions 'serialdebug,coolworldui=consolemode' "$@"
