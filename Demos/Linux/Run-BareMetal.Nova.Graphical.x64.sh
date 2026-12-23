#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../../bin"
exec dotnet Mosa.Tool.Launcher.Console.dll Mosa.BareMetal.Nova.x64.dll -autostart -x64 -uefi -oMax -cores 1 -memory 512 -gui -bootoptions experimental-x64-nova=1 "$@"
