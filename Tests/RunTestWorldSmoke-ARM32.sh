#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../bin"
exec dotnet Mosa.Tool.Launcher.Console.dll Mosa.BareMetal.TestWorld.ARM32.dll -arm32 -bin -test -o0 -timeout 120
