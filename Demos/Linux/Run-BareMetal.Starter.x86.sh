#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../bin"
exec ./Mosa.Tool.Launcher -autostart -oMax Mosa.BareMetal.Starter.x86.dll "$@"

