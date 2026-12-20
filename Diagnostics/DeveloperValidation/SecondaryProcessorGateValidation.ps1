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
	@{ Name = 'single-core opt-in'; Cores = 1; Candidates = 0; Online = 0; Options = 'serialdebug,secondary-processors=1'; Expected = 'x86.AP: online (parked): 0' },
	@{ Name = 'four-core opt-in'; Cores = 4; Candidates = 3; Online = 3; Options = 'serialdebug,secondary-processors=1'; Expected = 'x86.AP: online (parked): 3' },
	@{ Name = 'eight-core opt-in'; Cores = 8; Candidates = 7; Online = 7; Options = 'serialdebug,secondary-processors=1'; Expected = 'x86.AP: online (parked): 7' },
	@{ Name = 'legacy opt-in'; Cores = 2; Candidates = 1; Online = 1; Options = 'serialdebug,experimental-secondary-processor-start=1'; Expected = 'x86.AP: online (parked): 1' },
	@{ Name = 'default-off'; Cores = 2; Candidates = 0; Online = 0; Options = 'serialdebug'; Expected = 'startup disabled;' },
	@{ Name = 'non-opt-in value'; Cores = 2; Candidates = 0; Online = 0; Options = 'serialdebug,secondary-processors=0'; Expected = 'startup disabled;' },
	@{ Name = 'scheduler without startup'; Cores = 2; Candidates = 0; Online = 0; Options = 'serialdebug,experimental-secondary-scheduler=1'; Expected = 'startup disabled;' },
	@{ Name = 'sentinel across highest candidate'; Cores = 2; Candidates = 0; Online = 0; Options = 'serialdebug,secondary-processors=1'; Expected = 'trampoline page ownership is not verified'; Stack = 0x9E004 }
)

foreach ($case in $cases) {
	Write-Host "Checking $($case.Name)"
	$extraSettings = @()
	if ($case.ContainsKey('Stack')) { $extraSettings = @('-s', "Compiler.InitialStackAddress=$($case.Stack)") }
	$output = & dotnet $launcher $image -cores $case.Cores "-o$Optimization" -check -test -timeout 30 -bootoptions $case.Options @runtimeSettings @extraSettings 2>&1 | Out-String
	$exitCode = $LASTEXITCODE
	if ($exitCode -ne 0 -or !$output.Contains('Test Result: PASSED') -or !$output.Contains($case.Expected) -or
		!$output.Contains('x86.LocalAPIC: attached to existing BSP configuration; firmware routing unchanged')) {
		Write-Host $output
		throw "Unexpected result for $($case.Name): exit code $exitCode."
	}
	if ($output.Contains('x86.AP: entering managed mode') -or $output.Contains('x86.AP: experimental scheduler enabled')) {
		Write-Host $output
		throw "An AP scheduler was unexpectedly enabled for $($case.Name)."
	}
	if ($case.Online -gt 0) {
		for ($id = 1; $id -le $case.Online; $id++) {
			if (!$output.Contains("x86.AP: parked APIC ID: $id")) {
				Write-Host $output
				throw "APIC ID $id did not reach the parked state for $($case.Name)."
			}
		}
	}
	elseif ($output -match 'x86\.AP: (starting APIC ID|parked APIC ID|startup IPI or delay failed)') {
		Write-Host $output
		throw "An AP was unexpectedly started for $($case.Name)."
	}
	if ($case.ContainsKey('Stack') -and (!$output.Contains('Initial Stack @ 9DFFC') -or !$output.Contains('no verified low-memory trampoline candidate'))) {
		Write-Host $output
		throw "Sentinel-boundary boot did not use the expected stack or reject the overlapping candidate."
	}

	$candidates = [regex]::Matches($output, 'x86\.AP: trampoline candidate for APIC ID: (\d+) page: ([0-9A-Fa-f]+)')
	if ($candidates.Count -ne $case.Candidates) { throw "Unexpected candidate count for $($case.Name): $($candidates.Count)." }
	$ids = @{}
	$pages = @{}
	foreach ($candidate in $candidates) {
		$id = [uint32]$candidate.Groups[1].Value
		$page = [Convert]::ToUInt32($candidate.Groups[2].Value, 16)
		if ($id -eq 0 -or $id -ge $case.Cores -or $page -lt 0x10000 -or $page -ge 0xA0000 -or
			($page -band 0xFFF) -ne 0 -or $ids.ContainsKey($id) -or $pages.ContainsKey($page)) {
			throw "Duplicate or invalid candidate for $($case.Name): APIC ID $id, page $($candidate.Groups[2].Value)."
		}
		$ids[$id] = $true
		$pages[$page] = $true
		$hex = $page.ToString('X')
		$entry = 'Start: 0x' + $page.ToString('X8') + ' Size: 0x00001000 Type: 2'
		if (!$output.Contains($entry) -or !$output.Contains("trampoline candidate identity mapping verified, writable supervisor mapping: $hex")) {
			throw "Candidate $hex for $($case.Name) was not reserved and mapped as expected."
		}
	}
}

Write-Host 'Secondary-processor gate validation passed.'
