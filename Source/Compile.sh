script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
dotnet build "$script_dir/../Mosa.Linux.sln"
