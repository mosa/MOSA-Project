#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../../bin"
exec dotnet Mosa.Tool.Launcher.Console.dll Mosa.BareMetal.Nova.ARM32.dll -arm32 -bin -autostart -oMax -output-serial-connection true -serial-output-all -timeout 3600 -console "$@"
