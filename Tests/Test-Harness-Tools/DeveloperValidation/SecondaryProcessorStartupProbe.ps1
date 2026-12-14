param(
	[ValidateRange(0, 9)][int]$Optimization = 2,
	[string]$OutputRoot = [System.IO.Path]::GetTempPath()
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
Set-Location $root

# The test kernel bypasses an unresolved safety gate. Never place it in normal build output.
$output = Join-Path ([System.IO.Path]::GetFullPath($OutputRoot)) ('mosa-secondary-probe-' + [guid]::NewGuid().ToString('N'))
$bin = Join-Path $output 'bin'
$intermediate = Join-Path $output 'obj'
$runtime = Join-Path $output 'runtime'
New-Item -ItemType Directory -Force -Path $bin, $runtime | Out-Null
Write-Host "Isolated test output: $output"
$buildProperties = @("-p:MosaOutputPath=$bin", "-p:MosaIntermediateRoot=$intermediate")
$runtimeSettings = @('-s', "DefaultFolder=$runtime", '-s', "TemporaryFolder=$runtime", '-s', "Image.Folder=$runtime")

$projects = @(
	'Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.x86\Mosa.Plug.Korlib.x86.csproj',
	'Source\Mosa.BareMetal.TestWorld.x86\Mosa.BareMetal.TestWorld.x86.csproj',
	'Tests\Test-Harness-Tools\DeveloperValidation\SecondaryProcessorSchedulerProbe\SecondaryProcessorSchedulerProbe.csproj'
)
foreach ($project in $projects) {
	& dotnet build (Join-Path $root $project) -m:1 @buildProperties --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$topologySource = Get-Content -Raw (Join-Path $root 'Source\Mosa.Kernel.BareMetal.x86\ProcessorTopology.cs')
$gate = 'public static bool TrampolinePageOwnershipVerified => false;'
$lookup = 'public static uint GetApicId(int index) => GetEntry(index).Load32();'
if (!$topologySource.Contains($gate) -or !$topologySource.Contains($lookup)) {
	throw 'The test-only topology substitutions no longer match the production source.'
}
$topologySource = $topologySource.Replace($gate, 'public static bool TrampolinePageOwnershipVerified => true;')
$startupSource = Get-Content -Raw (Join-Path $root 'Source\Mosa.Kernel.BareMetal.x86\ApStartup.cs')
$topologyFile = Join-Path $output 'ProcessorTopology.cs'
$startupFile = Join-Path $output 'ApStartup.cs'
$probeProject = Join-Path $PSScriptRoot 'SecondaryProcessorProbe\SecondaryProcessorProbe.csproj'
$launcher = Join-Path $bin 'Mosa.Tool.Launcher.Console.dll'
$image = Join-Path $bin 'Mosa.BareMetal.TestWorld.x86.dll'
$schedulerImage = Join-Path $bin 'SecondaryProcessorSchedulerProbe.dll'

function Build-Probe([string]$source, [string]$startup) {
	[System.IO.File]::WriteAllText($topologyFile, $source)
	[System.IO.File]::WriteAllText($startupFile, $startup)
	& dotnet build $probeProject -m:1 @buildProperties "-p:ProbeTopology=$topologyFile" "-p:ProbeStartup=$startupFile" --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw 'Test-only kernel build failed.' }
}

function Run-Probe([int]$cores, [string]$imagePath) {
	$result = & dotnet $launcher $imagePath -cores $cores "-o$Optimization" -check -test -timeout 30 -bootoptions 'serialdebug,secondary-processors=1' @runtimeSettings 2>&1 | Out-String
	if ($LASTEXITCODE -ne 0 -or !$result.Contains('Test Result: PASSED')) {
		Write-Host $result
		throw "Probe image failed with $cores CPUs."
	}
	return $result
}

Build-Probe $topologySource $startupSource
foreach ($cores in @(2, 4, 8)) {
	Write-Host "Checking $cores CPUs"
	$result = Run-Probe $cores $image
	$count = $cores - 1
	if (!$result.Contains("x86.AP: attempted: $count") -or !$result.Contains("x86.AP: online (parked): $count")) {
		Write-Host $result
		throw "Incorrect processor counts with $cores CPUs."
	}
	for ($id = 1; $id -lt $cores; $id++) {
		if (!$result.Contains("x86.AP: parked APIC ID: $id`n") -and !$result.Contains("x86.AP: parked APIC ID: $id`r`n")) {
			Write-Host $result
			throw "Missing parked acknowledgement for APIC ID $id."
		}
	}
}

Write-Host 'Checking timer preemption after eight-CPU startup'
$result = Run-Probe 8 $schedulerImage
if (!$result.Contains('x86.AP: online (parked): 7') -or !$result.Contains('Scheduler probe: both threads observed preemption')) {
	Write-Host $result
	throw 'Timer preemption was not verified after secondary-processor startup.'
}

$missing = $topologySource.Replace($lookup, 'public static uint GetApicId(int index) => GetEntry(index).Load32() == 1 ? 42u : GetEntry(index).Load32();')
Build-Probe $missing $startupSource
Write-Host 'Checking missing processor'
$result = Run-Probe 4 $image
if (!$result.Contains('parked acknowledgement failed for APIC ID: 42 status: 0') -or
	!$result.Contains('x86.AP: attempted: 1') -or !$result.Contains('x86.AP: online (parked): 0') -or
	$result.Contains('x86.AP: starting APIC ID: 2')) {
	Write-Host $result
	throw 'Missing-processor startup did not stop as expected.'
}
Write-Host 'Checking timer preemption after startup timeout'
$result = Run-Probe 4 $schedulerImage
if (!$result.Contains('parked acknowledgement failed for APIC ID: 42 status: 0') -or
	!$result.Contains('x86.AP: attempted: 1') -or !$result.Contains('Scheduler probe: both threads observed preemption')) {
	Write-Host $result
	throw 'Timer preemption was not verified after the startup timeout.'
}

$mappingCheck = 'if (!PageTable.IsStartupRangeIdentityMapped(cr3, Page.Size) ||'
$mappingFailure = 'Debug.WriteLine("x86.AP: startup resource mapping is not verified for APIC ID: ", (ulong)apicId);'
if (!$startupSource.Contains($mappingCheck) -or !$startupSource.Contains($mappingFailure)) {
	throw 'The test-only mapping substitutions no longer match the production source.'
}
$badMapping = $startupSource.Replace($mappingCheck, 'var testOffset = (stackLow.ToUInt32() & 0xFFFFF000u) >> 10; var testEntry = PageTable.PageTables.Load32(testOffset); PageTable.PageTables.Store32(testOffset, testEntry & ~2u); ' + $mappingCheck)
$badMapping = $badMapping.Replace($mappingFailure, 'PageTable.PageTables.Store32(testOffset, testEntry); ' + $mappingFailure)
Build-Probe $topologySource $badMapping
Write-Host 'Checking invalid stack mapping stops before IPIs'
$result = Run-Probe 4 $schedulerImage
if (!$result.Contains('startup resource mapping is not verified for APIC ID: 1') -or
	!$result.Contains('x86.AP: attempted: 1') -or !$result.Contains('x86.AP: online (parked): 0') -or
	$result.Contains('x86.AP: starting APIC ID:') -or !$result.Contains('Scheduler probe: both threads observed preemption')) {
	Write-Host $result
	throw 'Invalid stack mapping did not block startup before an IPI.'
}

$badTables = $startupSource.Replace($mappingCheck, 'var testOffset = (PageTable.PageTables.ToUInt32() + (PageTable.PageTableCount - 1) * Page.Size) >> 10; var testEntry = PageTable.PageTables.Load32(testOffset); PageTable.PageTables.Store32(testOffset, testEntry & ~2u); ' + $mappingCheck)
$badTables = $badTables.Replace($mappingFailure, 'PageTable.PageTables.Store32(testOffset, testEntry); ' + $mappingFailure)
Build-Probe $topologySource $badTables
Write-Host 'Checking invalid page-table mapping stops before IPIs'
$result = Run-Probe 4 $schedulerImage
if (!$result.Contains('startup resource mapping is not verified for APIC ID: 1') -or
	!$result.Contains('x86.AP: attempted: 1') -or !$result.Contains('x86.AP: online (parked): 0') -or
	$result.Contains('x86.AP: starting APIC ID:') -or !$result.Contains('Scheduler probe: both threads observed preemption')) {
	Write-Host $result
	throw 'Invalid page-table mapping did not block startup before an IPI.'
}

$aliasMapping = $startupSource.Replace($mappingCheck, 'var testOffset = 0xE0000000u >> 10; var testEntry = PageTable.PageTables.Load32(testOffset); PageTable.PageTables.Store32(testOffset, (stackLow.ToUInt32() & 0xFFFFF000u) | 3u); ' + $mappingCheck)
$aliasMapping = $aliasMapping.Replace($mappingFailure, 'PageTable.PageTables.Store32(testOffset, testEntry); ' + $mappingFailure)
Build-Probe $topologySource $aliasMapping
Write-Host 'Checking preexisting stack alias stops before IPIs'
$result = Run-Probe 4 $schedulerImage
if (!$result.Contains('startup resource mapping is not verified for APIC ID: 1') -or
	!$result.Contains('x86.AP: attempted: 1') -or !$result.Contains('x86.AP: online (parked): 0') -or
	$result.Contains('x86.AP: starting APIC ID:') -or !$result.Contains('Scheduler probe: both threads observed preemption')) {
	Write-Host $result
	throw 'A preexisting stack alias did not block startup before an IPI.'
}

$guardPoint = 'PageTable.ProtectStartupMappings();'
if (!$startupSource.Contains($guardPoint)) { throw 'The test-only mapping guard substitution no longer matches.' }
$guardProbe = @'
PageTable.ProtectStartupMappings();
		var probe = BootOptions.IsValue("mapping-probe", "handoff") ? handoff : BootOptions.IsValue("mapping-probe", "directory") ? cr3 : BootOptions.IsValue("mapping-probe", "tables") ? PageTable.PageTables : stackLow;
		var probeOffset = (probe.ToUInt32() & 0xFFFFF000u) >> 10;
		var before = PageTable.PageTables.Load32(probeOffset);
		PageTable.MapVirtualAddressToPhysical(probe, probe, true);
		if (before != PageTable.PageTables.Load32(probeOffset)) { Debug.WriteLine("mapping probe: identity changed"); Debug.Fatal(); }
		Debug.WriteLine("mapping probe: identity preserved");
		if (BootOptions.IsValue("mapping-probe", "alias"))
			PageTable.MapVirtualAddressToPhysical(new Pointer(0xE0000000u), probe, true);
		else
			PageTable.MapVirtualAddressToPhysical(probe, probe, false);
		Debug.WriteLine("mapping probe: conflict accepted");
'@
Build-Probe $topologySource ($startupSource.Replace($guardPoint, $guardProbe))
foreach ($case in @('handoff', 'stack', 'directory', 'tables', 'alias')) {
	Write-Host "Checking persistent mapping guard: $case"
	$options = "serialdebug,secondary-processors=1,mapping-probe=$case"
	$result = & dotnet $launcher $schedulerImage -cores 4 "-o$Optimization" -check -test -timeout 15 -bootoptions $options @runtimeSettings 2>&1 | Out-String
	if (!$result.Contains('mapping probe: identity preserved') -or
		!$result.Contains('x86.PageTable: refusing conflicting secondary-processor startup mapping') -or
		!$result.Contains('##KILL##') -or $result.Contains('mapping probe: conflict accepted') -or
		$result.Contains('x86.AP: starting APIC ID:') -or $result.Contains('Test Result: PASSED')) {
		Write-Host $result
		throw "Persistent mapping guard failed: $case."
	}
}

$afterLoop = 'Debug.WriteLine("x86.AP: attempted: ", (ulong)attemptedCount);'
if (!$startupSource.Contains($afterLoop)) { throw 'The post-startup guard substitution no longer matches.' }
$lateProbe = 'var probe = ProcessorTopology.GetStartupHandoff(1); Debug.WriteLine("mapping probe: after startup"); PageTable.MapVirtualAddressToPhysical(probe, probe, false); Debug.WriteLine("mapping probe: conflict accepted"); ' + $afterLoop
foreach ($case in @('parked', 'timeout')) {
	Write-Host "Checking mapping guard after $case"
	$probeTopology = if ($case -eq 'timeout') { $missing } else { $topologySource }
	Build-Probe $probeTopology ($startupSource.Replace($afterLoop, $lateProbe))
	$result = & dotnet $launcher $schedulerImage -cores 4 "-o$Optimization" -check -test -timeout 15 -bootoptions 'serialdebug,secondary-processors=1' @runtimeSettings 2>&1 | Out-String
	$expected = if ($case -eq 'timeout') { 'parked acknowledgement failed for APIC ID: 42 status: 0' } else { 'x86.AP: parked APIC ID: 3' }
	if (!$result.Contains($expected) -or !$result.Contains('mapping probe: after startup') -or
		!$result.Contains('x86.PageTable: refusing conflicting secondary-processor startup mapping') -or
		!$result.Contains('##KILL##') -or $result.Contains('mapping probe: conflict accepted') -or
		$result.Contains('Test Result: PASSED')) {
		Write-Host $result
		throw "Persistent mapping guard did not survive $case."
	}
}
Write-Host 'Test-only secondary-processor startup probe passed; ownership remains unverified.'
