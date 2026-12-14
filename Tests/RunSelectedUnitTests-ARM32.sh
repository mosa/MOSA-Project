#!/usr/bin/env bash
set -e
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../bin"
if [ "$#" -eq 0 ]; then
	exec dotnet Mosa.Utility.UnitTests.dll -arm32 -filter Arm32RunnerTests -o0 -check
fi
exec dotnet Mosa.Utility.UnitTests.dll -arm32 -o0 -check "$@"
