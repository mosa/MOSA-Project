# Experimental managed-scheduler probe: runs one pinned worker on each of four ARM64 CPUs.
param(
	[ValidateRange(0, 9)][int]$Optimization = 0,
	[string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$output = if ($OutputRoot) { [IO.Path]::GetFullPath($OutputRoot) } else { Join-Path $root 'artifacts\arm64-scheduler-probe' }
New-Item -ItemType Directory -Force $output | Out-Null
$env:TEMP = $output
$env:TMP = $output
$buildOutput = Join-Path $output 'bin'
$intermediate = Join-Path $output 'obj'
$projects = @(
	'Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.ARM64\Mosa.Plug.Korlib.ARM64.csproj',
	'Diagnostics\DeveloperValidation\ARM64SchedulerProbe\ARM64SchedulerProbe.csproj'
)
foreach ($project in $projects) {
	& dotnet build $project --nologo -v quiet "-p:OutputPath=$buildOutput" "-p:MosaIntermediateRoot=$intermediate"
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$app = Join-Path $buildOutput 'ARM64SchedulerProbe.dll'
$launcher = Join-Path $buildOutput 'Mosa.Tool.Launcher.Console.dll'
& dotnet $launcher $app -arm64 -uefi -img "-o$Optimization" -scanner -check -test -network none -timeout 30 -cores 4 -memory 512 `
	-s 'Emulator.Graphics=ramfb' -s "DefaultFolder=$output" -s "TemporaryFolder=$output" -s "Image.Folder=$output" | Tee-Object -Variable launcherOutput
$exitCode = $LASTEXITCODE
$outputText = $launcherOutput -join "`n"
if ($exitCode -ne 0 -or $outputText -match 'Missing Code Transformation:' -or
	$outputText -notmatch '(?s)SCHEDULER BOOT.*processors.online arch=arm64 count=4.*SCHEDULER START.*WORKERS 4.*##PASS##') {
	throw 'ARM64 scheduler probe did not execute all four pinned workers.'
}
