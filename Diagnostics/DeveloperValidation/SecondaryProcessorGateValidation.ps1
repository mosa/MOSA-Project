param(
	[ValidateRange(0, 9)][int]$Optimization = 2,
	[string]$OutputRoot = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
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
	@{ Name = 'single-core default'; Cores = 1; Candidates = 0; Online = 0; Options = 'serialdebug'; Expected = 'x86.AP: online (parked): 0' },
	@{ Name = 'four-core default'; Cores = 4; Candidates = 3; Online = 3; Options = 'serialdebug'; Expected = 'x86.AP: online (parked): 3' },
	@{ Name = 'eight-core default'; Cores = 8; Candidates = 7; Online = 7; Options = 'serialdebug'; Expected = 'x86.AP: online (parked): 7' },
	@{ Name = 'explicitly enabled'; Cores = 2; Candidates = 1; Online = 1; Options = 'serialdebug,secondary-processors=1'; Expected = 'x86.AP: online (parked): 1' },
	@{ Name = 'explicitly disabled'; Cores = 4; Candidates = 0; Online = 0; Options = 'serialdebug,secondary-processors=0'; Expected = 'M1 I smp startup.disabled' },
	@{ Name = 'sentinel across highest candidate'; Cores = 2; Candidates = 0; Online = 0; Options = 'serialdebug'; Expected = 'M1 W smp trampoline.ownership_unverified'; Stack = 0x9E004 }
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
	if (($case.Online -gt 0) -ne $output.Contains('x86.AP: secondary scheduler enabled')) {
		Write-Host $output
		throw "Unexpected AP scheduler state for $($case.Name)."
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
	if ($case.ContainsKey('Stack') -and (!$output.Contains('M1 I boot initial_stack address=647164') -or !$output.Contains('M1 W smp x86_trampoline.candidate_unavailable'))) {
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
		$prefix = '(?:\d+\.\d+ \| )?'
		$start = [regex]::Match($output, "(?m)^${prefix}M1 D memory boot_map\.entry\.start slot=(\d+) address=$page\r?$")
		$slot = $start.Groups[1].Value
		if (!$start.Success -or $output -notmatch "(?m)^${prefix}M1 D memory boot_map\.entry\.size slot=$slot bytes=4096\r?$" -or
			$output -notmatch "(?m)^${prefix}M1 D memory boot_map\.entry\.type slot=$slot type=2\r?$" -or
			!$output.Contains("M1 D memory x86_page_table.trampoline_verified address=$page")) {
			throw "Candidate $hex for $($case.Name) was not reserved and mapped as expected."
		}
	}
}

Write-Host 'Secondary-processor gate validation passed.'
