#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../bin"
exec dotnet Mosa.Utility.UnitTests.dll -x86 -oMax -check -fuzzy -diag -stats -output-asm -output-counters -output-map -output-hash "$@"
