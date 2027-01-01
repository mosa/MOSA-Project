#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../bin"
exec dotnet Mosa.Utility.UnitTests.dll -arm64 -oMax -check "$@"
