#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../bin"
exec dotnet Mosa.Utility.UnitTests.dll -x64 -oMax -diag -stats -output-asm -output-counters -output-map -output-hash "$@"
