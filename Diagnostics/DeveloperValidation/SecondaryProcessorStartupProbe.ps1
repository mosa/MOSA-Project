param(
	[ValidateRange(0, 9)][int]$Optimization = 2,
	[string]$OutputRoot = [System.IO.Path]::GetTempPath()
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root

# This probe builds isolated kernels with injected AP failures. Never use normal build output.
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
	'Diagnostics\DeveloperValidation\SecondaryProcessorSchedulerProbe\SecondaryProcessorSchedulerProbe.csproj'
)
foreach ($project in $projects) {
	& dotnet build (Join-Path $root $project) -m:1 @buildProperties --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$topologySource = Get-Content -Raw (Join-Path $root 'Source\Mosa.Kernel.BareMetal.x86\ProcessorTopology.cs')
$lookup = 'public static uint GetApicId(int index) => GetEntry(index).Load32();'
if (!$topologySource.Contains($lookup) -or !$topologySource.Contains('TrampolinePageOwnershipVerified = Multiboot.V2.IsLimineBootloader();')) {
	throw 'The topology startup-ownership contract no longer matches the probe assumptions.'
}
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
	$result = & dotnet $launcher $imagePath -cores $cores "-o$Optimization" -check -test -serial-output-all -timeout 30 -bootoptions 'serialdebug,secondary-processors=1' @runtimeSettings 2>&1 | Out-String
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
	if (!$result.Contains("M1 I smp x86_startup.processors_attempted count=$count") -or !$result.Contains("M1 I smp x86_startup.processors_parked count=$count")) {
		Write-Host $result
		throw "Incorrect processor counts with $cores CPUs."
	}
	for ($id = 1; $id -lt $cores; $id++) {
		if (!$result.Contains("M1 I smp x86_startup.processor_parked apic_id=$id`n") -and !$result.Contains("M1 I smp x86_startup.processor_parked apic_id=$id`r`n")) {
			Write-Host $result
			throw "Missing parked acknowledgement for APIC ID $id."
		}
	}
}

Write-Host 'Checking timer preemption with secondary processors disabled'
$result = & dotnet $launcher $schedulerImage -cores 8 "-o$Optimization" -check -test -serial-output-all -timeout 30 -bootoptions 'serialdebug,secondary-processors=0' @runtimeSettings 2>&1 | Out-String
if ($LASTEXITCODE -ne 0 -or !$result.Contains('Test Result: PASSED') -or !$result.Contains('M1 I smp startup.disabled') -or !$result.Contains('Scheduler probe: sixteen workers completed allocations') -or !$result.Contains('Scheduler probe: both threads observed preemption') -or !$result.Contains('Scheduler probe: processor slots: 1') -or !$result.Contains('Scheduler probe: environment processor count: 1')) {
	Write-Host $result
	throw 'Disabling secondary processors did not preserve single-processor scheduling and timer preemption.'
}

Write-Host 'Checking general thread distribution across eight scheduler processors'
$result = & dotnet $launcher $schedulerImage -cores 8 "-o$Optimization" -check -test -serial-output-all -timeout 45 -bootoptions 'serialdebug,secondary-processors=1,experimental-secondary-scheduler=1' @runtimeSettings 2>&1 | Out-String
if ($LASTEXITCODE -ne 0 -or !$result.Contains('M1 I smp x86_startup.processors_parked count=7') -or
	!$result.Contains('Scheduler probe: sixteen workers completed allocations') -or
	!$result.Contains('Scheduler probe: processors with workers: 8') -or
	!$result.Contains('Scheduler probe: online processor count: 8') -or
	!$result.Contains('Scheduler probe: environment processor count: 8') -or
	!$result.Contains('Scheduler probe: persistent parallel pool passed') -or
	!$result.Contains('Scheduler probe: processor slots: 8') -or !$result.Contains('Test Result: PASSED')) {
	Write-Host $result
	throw 'Ordinary scheduler threads were not distributed across all eight processors.'
}

$releasePoint = 'handoff.Store32(ManagedEntryOffset, entry.ToInt32());'
$statusCheck = 'if (handoff.IsNull || ReadStatus(handoff) != StatusOnline)'
$waitLimit = 'if (attempt >= ApStartupTimer.PollLimit)'
if (!$startupSource.Contains($releasePoint) -or !$startupSource.Contains($statusCheck) -or !$startupSource.Contains($waitLimit)) {
	throw 'The managed-start failure substitutions no longer match the production source.'
}
foreach ($case in @('invalid-status', 'unresponsive')) {
	Write-Host "Checking managed scheduler startup failure: $case"
	$probeStartup = if ($case -eq 'invalid-status') {
		$startupSource.Replace($statusCheck, 'if (index == 1 && !handoff.IsNull) handoff.Store32(24, uint.MaxValue); ' + $statusCheck)
	} else {
		$startupSource.Replace($releasePoint, 'if (index != 1) ' + $releasePoint).Replace($waitLimit, 'if (attempt >= 100000u)')
	}
	Build-Probe $topologySource $probeStartup
	$result = & dotnet $launcher $schedulerImage -cores 2 "-o$Optimization" -check -test -serial-output-all -timeout 15 -bootoptions 'serialdebug,secondary-processors=1,experimental-secondary-scheduler=1' @runtimeSettings 2>&1 | Out-String
	$expected = if ($case -eq 'invalid-status') { 'M1 E smp x86_startup.parked_state_lost' } else { 'M1 E smp x86_scheduler.start_timeout' }
	if (!$result.Contains($expected) -or !$result.Contains('##KILL##') -or $result.Contains('##PASS##') -or $result.Contains('Test Result: PASSED')) {
		Write-Host $result
		throw "Managed scheduler startup failure was not contained: $case."
	}
}

$managedWait = @'
		for (var attempt = 0u; BareMetal.Scheduler.StartedProcessorCount != processors; attempt++)
		{
			if (attempt >= ApStartupTimer.PollLimit)
			{
				Debug.WriteLineM1("E", "smp", "x86_scheduler.start_timeout");
				Debug.Fatal();
			}
			Native.Pause();
		}
'@
if (!$startupSource.Contains($managedWait)) { throw 'The managed-start completion point no longer matches.' }
$shootdownProbe = @'
		var probePage = BareMetal.VirtualPageAllocator.ReservePage();
		var probeFrame = BareMetal.PageFrameAllocator.Allocate();
		if (probeFrame.IsNull) Debug.Fatal();
		PageTable.MapVirtualAddressToPhysical(probePage, probeFrame);
		Debug.WriteLine("managed startup probe: shootdown acknowledged before dispatch");
'@
Build-Probe $topologySource ($startupSource.Replace($managedWait, $managedWait + "`n" + $shootdownProbe))
Write-Host 'Checking shootdown while AP waits for scheduler enablement'
$result = & dotnet $launcher $schedulerImage -cores 2 "-o$Optimization" -check -test -serial-output-all -timeout 30 -bootoptions 'serialdebug,secondary-processors=1,experimental-secondary-scheduler=1' @runtimeSettings 2>&1 | Out-String
if ($LASTEXITCODE -ne 0 -or !$result.Contains('managed startup probe: shootdown acknowledged before dispatch') -or
	!$result.Contains('Scheduler probe: both threads observed preemption') -or !$result.Contains('Test Result: PASSED')) {
	Write-Host $result
	throw 'A shootdown did not complete while the AP was waiting for scheduler enablement.'
}

$parkedPoint = 'Debug.WriteLineM1("I", "smp", "x86_startup.processor_parked", "apic_id", (ulong)apicId);'
$priorCheck = 'if (!CheckParkedProcessors(index))'
if (!$startupSource.Contains($parkedPoint) -or !$startupSource.Contains($priorCheck)) {
	throw 'The test-only parked-status substitutions no longer match the production source.'
}
$failedParked = $startupSource.Replace($parkedPoint, $parkedPoint + ' handoff.Store32(24, uint.MaxValue);')
Build-Probe $topologySource $failedParked
foreach ($cores in @(2, 4)) {
	Write-Host "Checking reported parked failure with $cores CPUs"
	$result = Run-Probe $cores $schedulerImage
	if (!$result.Contains('M1 I smp x86_startup.processor_parked apic_id=1') -or !$result.Contains('M1 E smp x86_startup.parked_failed apic_id=1') -or
		!$result.Contains('M1 I smp x86_startup.processors_attempted count=1') -or !$result.Contains('M1 I smp x86_startup.processors_parked count=0') -or
		$result.Contains('M1 I smp x86_startup.processor_starting apic_id=2') -or !$result.Contains('Scheduler probe: both threads observed preemption')) {
		Write-Host $result
		throw "Reported parked failure was not contained with $cores CPUs."
	}
}

$nmiProbe = @'
Debug.WriteLineM1("I", "smp", "x86_startup.processor_parked", "apic_id", (ulong)apicId);
		apicMapping.Store32(0x310, (uint)apicId << 24);
		apicMapping.Store32(0x300, 0x400);
		var nmiTimer = new ApStartupTimer();
		if (!nmiTimer.Start(ApStartupTimer.FiftyMilliseconds)) Debug.Fatal();
		for (var attempt = 0u; attempt < ApStartupTimer.PollLimit; attempt++)
		{
			if (ReadStatus(handoff) == uint.MaxValue || nmiTimer.HasElapsed()) break;
			Native.Pause();
		}
		nmiTimer.Stop();
		if (ReadStatus(handoff) != uint.MaxValue) Debug.Fatal();
		Debug.WriteLine("parked NMI probe: failure observed");
'@
Build-Probe $topologySource ($startupSource.Replace($parkedPoint, $nmiProbe))
Write-Host 'Checking parked NMI stops later startup'
$result = Run-Probe 4 $schedulerImage
if (!$result.Contains('parked NMI probe: failure observed') -or !$result.Contains('M1 E smp x86_startup.parked_failed apic_id=1') -or
	!$result.Contains('M1 I smp x86_startup.processors_attempted count=1') -or !$result.Contains('M1 I smp x86_startup.processors_parked count=0') -or
	$result.Contains('M1 I smp x86_startup.processor_starting apic_id=2') -or !$result.Contains('Scheduler probe: both threads observed preemption')) {
	Write-Host $result
	throw 'Parked NMI failure did not stop subsequent startup.'
}

$lateParkedFailure = $startupSource.Replace($priorCheck, 'if (apicId == 2) ProcessorTopology.GetStartupHandoff(1).Store32(24, uint.MaxValue); ' + $priorCheck)
Build-Probe $topologySource $lateParkedFailure
Write-Host 'Checking parked failure immediately before the next IPI'
$result = Run-Probe 4 $schedulerImage
if (!$result.Contains('M1 E smp x86_startup.parked_failed apic_id=1') -or !$result.Contains('M1 I smp x86_startup.processors_attempted count=2') -or
	!$result.Contains('M1 I smp x86_startup.processors_parked count=0') -or $result.Contains('M1 I smp x86_startup.processor_starting apic_id=2') -or
	!$result.Contains('Scheduler probe: both threads observed preemption')) {
	Write-Host $result
	throw 'A prior parked failure did not block the next IPI.'
}

$timerCheck = 'if (!ApStartupTimer.Delay(ApStartupTimer.TwoHundredMicroseconds))'
$timerFailure = 'Debug.WriteLineM1("W", "smp", "x86_startup.timer_unavailable");'
if (!$startupSource.Contains($timerCheck) -or !$startupSource.Contains($timerFailure)) {
	throw 'The test-only timer substitutions no longer match the production source.'
}
$unavailableTimer = $startupSource.Replace($timerCheck, 'if (!ApStartupTimer.Delay(0))')
Build-Probe $topologySource $unavailableTimer
Write-Host 'Checking a failed startup timer stops before IPIs'
$result = Run-Probe 4 $schedulerImage
if (!$result.Contains('M1 W smp x86_startup.timer_unavailable') -or
	!$result.Contains('M1 I smp x86_startup.processors_attempted count=0') -or !$result.Contains('M1 I smp x86_startup.processors_parked count=0') -or
	$result.Contains('M1 I smp x86_startup.processor_starting apic_id=') -or !$result.Contains('Scheduler probe: both threads observed preemption')) {
	Write-Host $result
	throw 'Failed startup timer did not block startup before an IPI.'
}

$broadcast = $topologySource.Replace($lookup, 'public static uint GetApicId(int index) => GetEntry(index).Load32() == 1 ? 255u : GetEntry(index).Load32();')
$slotPublication = 'ProcessorTopology.SetOnlineProcessorCount(onlineCount + 1);'
if (!$startupSource.Contains($slotPublication)) { throw 'The scheduler-slot publication point no longer matches.' }
$slotProbe = $slotPublication + ' if (ProcessorTopology.GetSchedulerSlot(1) != 0 || ProcessorTopology.GetSchedulerSlot(2) != 1 || ProcessorTopology.GetSchedulerSlot(3) != 2 || ProcessorTopology.OnlineProcessorCount != 3) Debug.Fatal(); Debug.WriteLine("scheduler slot probe: sparse inventory is compact");'
Build-Probe $broadcast ($startupSource.Replace($slotPublication, $slotProbe))
Write-Host 'Checking unsupported broadcast APIC ID is skipped'
$result = Run-Probe 4 $schedulerImage
if (!$result.Contains('M1 W smp x86_startup.destination_unsupported apic_id=255') -or !$result.Contains('M1 I smp x86_startup.processors_attempted count=2') -or
	!$result.Contains('M1 I smp x86_startup.processors_parked count=2') -or !$result.Contains('M1 I smp x86_startup.processor_parked apic_id=2') -or
	!$result.Contains('M1 I smp x86_startup.processor_parked apic_id=3') -or $result.Contains('M1 I smp x86_startup.processor_starting apic_id=255') -or
	!$result.Contains('scheduler slot probe: sparse inventory is compact') -or
	!$result.Contains('Scheduler probe: both threads observed preemption')) {
	Write-Host $result
	throw 'An unsupported broadcast APIC destination prevented later eligible processors from starting or compact slot assignment failed.'
}

$missing = $topologySource.Replace($lookup, 'public static uint GetApicId(int index) => GetEntry(index).Load32() == 1 ? 42u : GetEntry(index).Load32();')
Build-Probe $missing $startupSource
Write-Host 'Checking missing processor'
$result = Run-Probe 4 $image
if (!$result.Contains('M1 E smp x86_startup.acknowledgement_failed apic_id=42 status=0') -or
	!$result.Contains('M1 I smp x86_startup.processors_attempted count=1') -or !$result.Contains('M1 I smp x86_startup.processors_parked count=0') -or
	$result.Contains('M1 I smp x86_startup.processor_starting apic_id=2')) {
	Write-Host $result
	throw 'Missing-processor startup did not stop as expected.'
}
Write-Host 'Checking timer preemption after startup timeout'
$result = Run-Probe 4 $schedulerImage
if (!$result.Contains('M1 E smp x86_startup.acknowledgement_failed apic_id=42 status=0') -or
	!$result.Contains('M1 I smp x86_startup.processors_attempted count=1') -or !$result.Contains('Scheduler probe: both threads observed preemption')) {
	Write-Host $result
	throw 'Timer preemption was not verified after the startup timeout.'
}

$mappingCheck = 'if (!PageTable.IsStartupRangeIdentityMapped(cr3, Page.Size) ||'
$mappingFailure = 'Debug.WriteLineM1("E", "smp", "x86_startup.resource_mapping_unverified", "apic_id", (ulong)apicId);'
if (!$startupSource.Contains($mappingCheck) -or !$startupSource.Contains($mappingFailure)) {
	throw 'The test-only mapping substitutions no longer match the production source.'
}
$badMapping = $startupSource.Replace($mappingCheck, 'var testOffset = (stackLow.ToUInt32() & 0xFFFFF000u) >> 10; var testEntry = PageTable.PageTables.Load32(testOffset); PageTable.PageTables.Store32(testOffset, testEntry & ~2u); ' + $mappingCheck)
$badMapping = $badMapping.Replace($mappingFailure, 'PageTable.PageTables.Store32(testOffset, testEntry); ' + $mappingFailure)
Build-Probe $topologySource $badMapping
Write-Host 'Checking invalid stack mapping stops before IPIs'
$result = Run-Probe 4 $schedulerImage
if (!$result.Contains('M1 E smp x86_startup.resource_mapping_unverified apic_id=1') -or
	!$result.Contains('M1 I smp x86_startup.processors_attempted count=1') -or !$result.Contains('M1 I smp x86_startup.processors_parked count=0') -or
	$result.Contains('M1 I smp x86_startup.processor_starting apic_id=') -or !$result.Contains('Scheduler probe: both threads observed preemption')) {
	Write-Host $result
	throw 'Invalid stack mapping did not block startup before an IPI.'
}

$badTables = $startupSource.Replace($mappingCheck, 'var testOffset = (PageTable.PageTables.ToUInt32() + (PageTable.PageTableCount - 1) * Page.Size) >> 10; var testEntry = PageTable.PageTables.Load32(testOffset); PageTable.PageTables.Store32(testOffset, testEntry & ~2u); ' + $mappingCheck)
$badTables = $badTables.Replace($mappingFailure, 'PageTable.PageTables.Store32(testOffset, testEntry); ' + $mappingFailure)
Build-Probe $topologySource $badTables
Write-Host 'Checking invalid page-table mapping stops before IPIs'
$result = Run-Probe 4 $schedulerImage
if (!$result.Contains('M1 E smp x86_startup.resource_mapping_unverified apic_id=1') -or
	!$result.Contains('M1 I smp x86_startup.processors_attempted count=1') -or !$result.Contains('M1 I smp x86_startup.processors_parked count=0') -or
	$result.Contains('M1 I smp x86_startup.processor_starting apic_id=') -or !$result.Contains('Scheduler probe: both threads observed preemption')) {
	Write-Host $result
	throw 'Invalid page-table mapping did not block startup before an IPI.'
}

$aliasMapping = $startupSource.Replace($mappingCheck, 'var testOffset = 0xE0000000u >> 10; var testEntry = PageTable.PageTables.Load32(testOffset); PageTable.PageTables.Store32(testOffset, (stackLow.ToUInt32() & 0xFFFFF000u) | 3u); ' + $mappingCheck)
$aliasMapping = $aliasMapping.Replace($mappingFailure, 'PageTable.PageTables.Store32(testOffset, testEntry); ' + $mappingFailure)
Build-Probe $topologySource $aliasMapping
Write-Host 'Checking preexisting stack alias stops before IPIs'
$result = Run-Probe 4 $schedulerImage
if (!$result.Contains('M1 E smp x86_startup.resource_mapping_unverified apic_id=1') -or
	!$result.Contains('M1 I smp x86_startup.processors_attempted count=1') -or !$result.Contains('M1 I smp x86_startup.processors_parked count=0') -or
	$result.Contains('M1 I smp x86_startup.processor_starting apic_id=') -or !$result.Contains('Scheduler probe: both threads observed preemption')) {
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
	$result = & dotnet $launcher $schedulerImage -cores 4 "-o$Optimization" -check -test -serial-output-all -timeout 15 -bootoptions $options @runtimeSettings 2>&1 | Out-String
	if (!$result.Contains('mapping probe: identity preserved') -or
		!$result.Contains('x86.PageTable: refusing conflicting secondary-processor startup mapping') -or
		!$result.Contains('##KILL##') -or $result.Contains('mapping probe: conflict accepted') -or
		$result.Contains('M1 I smp x86_startup.processor_starting apic_id=') -or $result.Contains('Test Result: PASSED')) {
		Write-Host $result
		throw "Persistent mapping guard failed: $case."
	}
}

$releaseProbe = @'
PageTable.ProtectStartupMappings();
		var ordinary = PageFrameAllocator.Allocate();
		PageFrameAllocator.Release(ordinary, 1);
		Debug.WriteLine("release probe: ordinary release passed");
		var probe = BootOptions.IsValue("release-probe", "handoff") ? handoff : BootOptions.IsValue("release-probe", "directory") || BootOptions.IsValue("release-probe", "spanning") ? cr3 : BootOptions.IsValue("release-probe", "tables") ? PageTable.PageTables : BootOptions.IsValue("release-probe", "trampoline") ? trampolinePage : stackLow;
		var page = new Pointer(probe.ToUInt32() & 0xFFFFF000u);
		if (BootOptions.IsValue("release-probe", "spanning"))
			PageFrameAllocator.Release(page - Page.Size, 2);
		else
			PageFrameAllocator.Release(page, 1);
		Debug.WriteLine("release probe: protected release accepted");
'@
Build-Probe $topologySource ($startupSource.Replace($guardPoint, $releaseProbe))
foreach ($case in @('handoff', 'stack', 'directory', 'tables', 'trampoline', 'spanning')) {
	Write-Host "Checking persistent frame release guard: $case"
	$options = "serialdebug,secondary-processors=1,release-probe=$case"
	$result = & dotnet $launcher $schedulerImage -cores 4 "-o$Optimization" -check -test -serial-output-all -timeout 15 -bootoptions $options @runtimeSettings 2>&1 | Out-String
	if (!$result.Contains('release probe: ordinary release passed') -or
		!$result.Contains('PageFrameAllocator: refusing release of protected platform memory') -or
		!$result.Contains('##KILL##') -or $result.Contains('release probe: protected release accepted') -or
		$result.Contains('M1 I smp x86_startup.processor_starting apic_id=') -or $result.Contains('Test Result: PASSED')) {
		Write-Host $result
		throw "Persistent frame release guard failed: $case."
	}
}

$afterLoop = 'Debug.WriteLineM1("I", "smp", "x86_startup.processors_attempted", "count", (ulong)attemptedCount);'
if (!$startupSource.Contains($afterLoop)) { throw 'The post-startup guard substitution no longer matches.' }
$exhaustionProbe = 'Debug.WriteLine("frame exhaustion probe: starting"); PageFrameAllocator.Allocate(uint.MaxValue); Debug.WriteLine("frame exhaustion probe: returned"); ' + $afterLoop
Build-Probe $topologySource ($startupSource.Replace($afterLoop, $exhaustionProbe))
Write-Host 'Checking impossible frame allocation fails explicitly'
$result = & dotnet $launcher $schedulerImage -cores 2 "-o$Optimization" -check -test -serial-output-all -timeout 15 -bootoptions 'serialdebug,secondary-processors=1' @runtimeSettings 2>&1 | Out-String
if (!$result.Contains('frame exhaustion probe: starting') -or !$result.Contains('PageFrameAllocator: no suitable physical frames') -or
	!$result.Contains('##KILL##') -or $result.Contains('frame exhaustion probe: returned') -or $result.Contains('Test Result: PASSED')) {
	Write-Host $result
	throw 'Impossible frame allocation did not fail explicitly.'
}
$lateProbe = 'var probe = ProcessorTopology.GetStartupHandoff(1); Debug.WriteLine("mapping probe: after startup"); PageTable.MapVirtualAddressToPhysical(probe, probe, false); Debug.WriteLine("mapping probe: conflict accepted"); ' + $afterLoop
foreach ($case in @('parked', 'timeout')) {
	Write-Host "Checking mapping guard after $case"
	$probeTopology = if ($case -eq 'timeout') { $missing } else { $topologySource }
	Build-Probe $probeTopology ($startupSource.Replace($afterLoop, $lateProbe))
	$result = & dotnet $launcher $schedulerImage -cores 4 "-o$Optimization" -check -test -serial-output-all -timeout 15 -bootoptions 'serialdebug,secondary-processors=1' @runtimeSettings 2>&1 | Out-String
	$expected = if ($case -eq 'timeout') { 'M1 E smp x86_startup.acknowledgement_failed apic_id=42 status=0' } else { 'M1 I smp x86_startup.processor_parked apic_id=3' }
	if (!$result.Contains($expected) -or !$result.Contains('mapping probe: after startup') -or
		!$result.Contains('x86.PageTable: refusing conflicting secondary-processor startup mapping') -or
		!$result.Contains('##KILL##') -or $result.Contains('mapping probe: conflict accepted') -or
		$result.Contains('Test Result: PASSED')) {
		Write-Host $result
		throw "Persistent mapping guard did not survive $case."
	}
}

$lateReleaseProbe = 'var probe = ProcessorTopology.GetStartupHandoff(1); Debug.WriteLine("release probe: after startup"); PageFrameAllocator.Release(new Pointer(probe.ToUInt32() & 0xFFFFF000u), 1); Debug.WriteLine("release probe: protected release accepted"); ' + $afterLoop
foreach ($case in @('parked', 'timeout')) {
	Write-Host "Checking frame release guard after $case"
	$probeTopology = if ($case -eq 'timeout') { $missing } else { $topologySource }
	Build-Probe $probeTopology ($startupSource.Replace($afterLoop, $lateReleaseProbe))
	$result = & dotnet $launcher $schedulerImage -cores 4 "-o$Optimization" -check -test -serial-output-all -timeout 15 -bootoptions 'serialdebug,secondary-processors=1' @runtimeSettings 2>&1 | Out-String
	$expected = if ($case -eq 'timeout') { 'M1 E smp x86_startup.acknowledgement_failed apic_id=42 status=0' } else { 'M1 I smp x86_startup.processor_parked apic_id=3' }
	if (!$result.Contains($expected) -or !$result.Contains('release probe: after startup') -or
		!$result.Contains('PageFrameAllocator: refusing release of protected platform memory') -or
		!$result.Contains('##KILL##') -or $result.Contains('release probe: protected release accepted') -or
		$result.Contains('Test Result: PASSED')) {
		Write-Host $result
		throw "Frame release guard did not survive $case."
	}
}
Write-Host 'Test-only secondary-processor startup probe passed; AP startup, BSP scheduler activity, startup guards and eight-processor general thread distribution were verified.'
