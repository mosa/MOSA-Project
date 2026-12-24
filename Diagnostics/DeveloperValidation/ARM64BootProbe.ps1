# Verifies Limine boot, managed calls and unsigned arithmetic over the virt PL011 UART.
# This is not the host-driven unit-test suite or full ARM64 kernel initialization.
param(
	[ValidateRange(0, 9)][int]$Optimization = 0,
	[string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$output = if ($OutputRoot) { [IO.Path]::GetFullPath($OutputRoot) } else { Join-Path $root 'artifacts\arm64-boot-probe' }
New-Item -ItemType Directory -Force $output | Out-Null
$env:TEMP = $output
$env:TMP = $output

$projects = @(
	'Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.ARM64\Mosa.Plug.Korlib.ARM64.csproj',
	'Diagnostics\DeveloperValidation\ARM64BootProbe\ARM64BootProbe.csproj'
)
foreach ($project in $projects) {
	& dotnet build $project --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$app = Join-Path $root 'bin\ARM64BootProbe.dll'
$launcher = Join-Path $root 'bin\Mosa.Tool.Launcher.Console.dll'
& dotnet $launcher $app -arm64 -uefi -img "-o$Optimization" -scanner -check -test -network none -timeout 30 `
	-s Emulator.Graphics=none -s "DefaultFolder=$output" -s "TemporaryFolder=$output" -s "Image.Folder=$output" | Tee-Object -Variable launcherOutput
if ($LASTEXITCODE -ne 0) { throw 'ARM64 boot probe failed.' }
if ($launcherOutput -match 'Missing Code Transformation:') { throw 'ARM64 boot probe compiled with missing transformations.' }
