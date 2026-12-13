param(
	[ValidateRange(0, 9)][int]$Optimization = 2,
	[string]$OutputRoot = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
Set-Location $root

$buildProperties = @()
$runtimeSettings = @()
$bin = Join-Path $root 'bin'
if (![string]::IsNullOrWhiteSpace($OutputRoot)) {
	$output = [System.IO.Path]::GetFullPath($OutputRoot)
	$bin = Join-Path $output 'bin'
	$intermediate = Join-Path $output 'obj'
	$runtime = Join-Path $output 'runtime'
	New-Item -ItemType Directory -Force -Path $bin, $runtime | Out-Null
	$buildProperties = @("-p:MosaOutputPath=$bin", "-p:MosaIntermediateRoot=$intermediate")
	$runtimeSettings = @('-s', "DefaultFolder=$runtime", '-s', "TemporaryFolder=$runtime", '-s', "Image.Folder=$runtime")
}

$projects = @(
	'Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.x86\Mosa.Plug.Korlib.x86.csproj',
	'Source\Mosa.BareMetal.TestWorld.x86\Mosa.BareMetal.TestWorld.x86.csproj'
)
foreach ($project in $projects) {
	& dotnet build (Join-Path $root $project) -m:1 @buildProperties --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$launcher = Join-Path $bin 'Mosa.Tool.Launcher.Console.dll'
$image = Join-Path $bin 'Mosa.BareMetal.TestWorld.x86.dll'
$cases = @(
	@{ Name = 'single-core opt-in'; Cores = 1; Options = 'serialdebug,secondary-processors=1'; Expected = 'startup unavailable; trampoline page ownership is not verified' },
	@{ Name = 'four-core opt-in'; Cores = 4; Options = 'serialdebug,secondary-processors=1'; Expected = 'startup unavailable; trampoline page ownership is not verified' },
	@{ Name = 'legacy opt-in'; Cores = 2; Options = 'serialdebug,experimental-secondary-processor-start=1'; Expected = 'startup unavailable; trampoline page ownership is not verified' },
	@{ Name = 'default-off'; Cores = 2; Options = 'serialdebug'; Expected = 'startup disabled;' },
	@{ Name = 'non-opt-in value'; Cores = 2; Options = 'serialdebug,secondary-processors=0'; Expected = 'startup disabled;' }
)

foreach ($case in $cases) {
	Write-Host "Checking $($case.Name)"
	$output = & dotnet $launcher $image -cores $case.Cores "-o$Optimization" -check -test -timeout 30 -bootoptions $case.Options @runtimeSettings 2>&1 | Out-String
	$exitCode = $LASTEXITCODE
	if ($exitCode -ne 0 -or !$output.Contains('Test Result: PASSED') -or !$output.Contains($case.Expected) -or
		$output -match 'x86\.AP: (starting APIC ID|parked APIC ID|startup IPI failed)') {
		Write-Host $output
		throw "Unexpected result for $($case.Name): exit code $exitCode."
	}
}

Write-Host 'Secondary-processor gate validation passed.'
