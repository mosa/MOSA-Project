# Verifies Limine boot, framebuffer metadata, ARM64 SMP startup, and scheduler SVC return over PL011.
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
$buildOutput = Join-Path $output 'bin'
$intermediate = Join-Path $output 'obj'

$projects = @(
	'Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.ARM64\Mosa.Plug.Korlib.ARM64.csproj',
	'Diagnostics\DeveloperValidation\ARM64BootProbe\ARM64BootProbe.csproj'
)
foreach ($project in $projects) {
	& dotnet build $project --nologo -v quiet "-p:OutputPath=$buildOutput" "-p:MosaIntermediateRoot=$intermediate"
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$app = Join-Path $buildOutput 'ARM64BootProbe.dll'
$launcher = Join-Path $buildOutput 'Mosa.Tool.Launcher.Console.dll'
& dotnet $launcher $app -arm64 -uefi -img "-o$Optimization" -scanner -check -test -network none -timeout 30 -cores 4 `
	-s Emulator.Graphics=ramfb -s "DefaultFolder=$output" -s "TemporaryFolder=$output" -s "Image.Folder=$output" | Tee-Object -Variable launcherOutput
if ($LASTEXITCODE -ne 0) { throw 'ARM64 boot probe failed.' }
if ($launcherOutput -match 'Missing Code Transformation:') { throw 'ARM64 boot probe compiled with missing transformations.' }
if (($launcherOutput -join "`n") -notmatch '(?s)FB OK.*SMP 4.*SVC 0.*SVC 1.*SVC 2.*SVC 3.*SVC 4.*##PASS##') {
	throw 'ARM64 boot probe did not validate the framebuffer, start four processors, and complete all scheduler SVCs.'
}
