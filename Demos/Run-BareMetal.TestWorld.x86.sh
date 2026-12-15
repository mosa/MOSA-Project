#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../bin"
exec ./Mosa.Tool.Launcher -autostart -oMax Mosa.BareMetal.TestWorld.x86.dll "$@"

