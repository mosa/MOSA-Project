#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../../bin"
exec dotnet Mosa.Tool.Launcher.Console.dll Mosa.BareMetal.CoolWorld.x86.dll -autostart -oMax -virtualbox -vdi -include Include "$@"
