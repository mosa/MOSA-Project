param(
	[ValidateRange(0, 9)][int]$Optimization = 2,
	[ValidateSet(2, 4, 8)][int]$Cores = 2,
	[switch]$ExperimentalScheduler,
	[switch]$IdleWakeupProbe,
	[string]$OutputRoot = [System.IO.Path]::GetTempPath(),
	[ValidateRange(1, 600)][int]$TimeoutSeconds = 45
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$output = Join-Path ([System.IO.Path]::GetFullPath($OutputRoot)) ('mosa-lock-stress-' + [guid]::NewGuid().ToString('N'))
$bin = Join-Path $output 'bin'
$intermediate = Join-Path $output 'obj'
$runtime = Join-Path $output 'runtime'
New-Item -ItemType Directory -Force -Path $bin, $runtime | Out-Null
Write-Host "Isolated test output: $output"
$properties = @("-p:MosaOutputPath=$bin", "-p:MosaIntermediateRoot=$intermediate")
$projects = @(
	'Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.x86\Mosa.Plug.Korlib.x86.csproj',
	'Diagnostics\DeveloperValidation\MulticoreLockStress\MulticoreLockStress.csproj'
)
foreach ($project in $projects) {
	& dotnet build (Join-Path $root $project) -m:1 @properties --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$bootOptions = 'serialdebug,secondary-processors=1'
if ($ExperimentalScheduler) {
	Write-Host 'Enabling the experimental AP scheduler; SMP coordination is incomplete.'
	$bootOptions += ',experimental-secondary-scheduler=1'
}
if ($IdleWakeupProbe) {
	if (!$ExperimentalScheduler) { throw 'The idle wakeup probe requires -ExperimentalScheduler.' }
	$bootOptions += ',x86-idle-wakeup-test=1'
}

$launcher = Join-Path $bin 'Mosa.Tool.Launcher.Console.dll'
$image = Join-Path $bin 'MulticoreLockStress.dll'
$result = & dotnet $launcher $image -cores $Cores "-o$Optimization" -check -test -serial-output-all -timeout $TimeoutSeconds `
	-bootoptions $bootOptions -s "DefaultFolder=$runtime" `
	-s "TemporaryFolder=$runtime" -s "Image.Folder=$runtime" 2>&1 | Out-String
$exitCode = $LASTEXITCODE
Write-Host $result
if ($IdleWakeupProbe) {
	if ($exitCode -ne 0 -or !$result.Contains('Test Result: PASSED') -or !$result.Contains('x86 halted-core TLB shootdown verified')) {
		throw "Idle wakeup probe failed with $Cores CPUs."
	}
	for ($slot = 1; $slot -lt $Cores; $slot++) {
		if (!$result.Contains("x86 idle wakeup verified slot: $slot")) { throw "Idle wakeup was not verified for slot $slot." }
	}
	Write-Host "x86 idle wakeup probe passed with $Cores CPUs."
	return
}
$expectedMask = (1 -shl $Cores) - 1
$expectedCount = $Cores * 10000
$expectedSum = ($Cores * ($Cores + 1) / 2) * 10000
if ($exitCode -ne 0 -or !$result.Contains('Test Result: PASSED') -or
	!$result.Contains('Multicore lock stress: manual heap growth verified') -or
	$result -notmatch "(?m)Multicore lock stress: processors: $Cores\r?$" -or
	$result -notmatch "(?m)Multicore lock stress: processor mask: $expectedMask\r?$" -or
	$result -notmatch "(?m)Multicore lock stress: count: $expectedCount\r?$" -or
	$result -notmatch "(?m)Multicore lock stress: sum: $expectedSum\r?$" -or
	$result -notmatch '(?m)Multicore lock stress: overlaps: 0\r?$' -or
	!$result.Contains('Multicore lock stress: acknowledged TLB shootdowns verified') -or
	!$result.Contains('x86.alias_snapshot passed') -or
	!$result.Contains('page_frame.reservation_accounting passed') -or
	!$result.Contains('gc.heap_growth passed') -or
	!$result.Contains('Multicore lock stress: concurrent page faults verified') -or
	!$result.Contains('Multicore lock stress: shared page faults verified') -or
	!$result.Contains('Multicore lock stress: physical frame allocation verified') -or
	!$result.Contains('Multicore lock stress: virtual reservations verified') -or
	!$result.Contains('Multicore lock stress: managed objects verified') -or
	!$result.Contains('Multicore lock stress: manual blocks verified') -or
	!$result.Contains('Multicore lock stress: interrupt state verified') -or
	!$result.Contains('Multicore lock stress: per-processor yield and termination verified') -or
	!$result.Contains('Multicore lock stress: concurrent thread creation verified') -or
	!$result.Contains('Multicore lock stress: recyclable thread identities verified') -or
	!$result.Contains('Multicore lock stress: cross-core syscall return verified') -or
	!$result.Contains('Multicore lock stress: registered IPC services verified') -or
	!$result.Contains('Multicore lock stress: IPC service closure verified') -or
	!$result.Contains('Multicore lock stress: concurrent interrupt queue verified') -or
	!$result.Contains('Multicore lock stress: keyboard queue verified') -or
	!$result.Contains('Multicore lock stress: device dispatch verified') -or
	!$result.Contains('Multicore lock stress: extended register state verified') -or
	!$result.Contains('Multicore lock stress: same-core recursive monitors verified') -or
	!$result.Contains('Multicore lock stress: monitor ownership accounting verified') -or
	!$result.Contains('Multicore lock stress: per-processor timer preemption verified') -or
	!$result.Contains('Multicore lock stress: coordinated handoff completed') -or
	!$result.Contains('Multicore lock stress: all processor slots verified')) {
	throw "Multicore lock stress failed or timed out with $Cores CPUs (exit code $exitCode)."
}
for ($round = 1; $round -le $Cores; $round++) {
	for ($slot = 0; $slot -lt $Cores; $slot++) {
		if (!$result.Contains("tlb.unmap_confirmed round=$round slot=$slot")) {
			throw "Missing unmap shootdown confirmation for round $round, slot $slot."
		}
	}
}
for ($slot = 0; $slot -lt $Cores; $slot++) {
	if (!$result.Contains("tlb.protect_confirmed slot=$slot")) {
		throw "Missing poll-page protection shootdown confirmation for slot $slot."
	}
}
if ($ExperimentalScheduler) {
	Write-Host "Experimental AP scheduler lock stress passed with $Cores CPUs; general SMP safety remains unverified."
} else {
	Write-Host "Multicore lock stress passed with $Cores CPUs."
}
