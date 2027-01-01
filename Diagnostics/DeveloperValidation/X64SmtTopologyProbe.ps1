# Verifies x64 CPUID topology discovery and scheduler-slot reporting in QEMU UEFI.
param(
	[ValidateRange(0, 9)][int]$Optimization = 0,
	[string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$output = if ($OutputRoot) { [IO.Path]::GetFullPath($OutputRoot) } else { Join-Path $root 'artifacts\x64-smt-topology-probe' }
$buildOutput = Join-Path $output 'bin'
$intermediate = Join-Path $output 'obj'
New-Item -ItemType Directory -Force -Path $buildOutput | Out-Null
$env:TEMP = $output
$env:TMP = $output

$projects = @(
	'Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.x64\Mosa.Plug.Korlib.x64.csproj',
	'Source\Mosa.BareMetal.TestWorld.x64\Mosa.BareMetal.TestWorld.x64.csproj'
)
foreach ($project in $projects) {
	& dotnet build (Join-Path $root $project) --nologo -v quiet "-p:OutputPath=$buildOutput" "-p:MosaIntermediateRoot=$intermediate"
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$launcher = Join-Path $buildOutput 'Mosa.Tool.Launcher.Console.dll'
$app = Join-Path $buildOutput 'Mosa.BareMetal.TestWorld.x64.dll'
$qemu = Join-Path $root 'Tools\qemu\qemu-system-x86_64.exe'
$firmware = Join-Path $root 'Tools\qemu\share\edk2-x86_64-code.fd'
if (!(Test-Path $qemu) -or !(Test-Path $firmware)) { throw 'QEMU x64 or its UEFI firmware is missing.' }

function Build-Image([string]$name, [string]$bootOptions) {
	$image = Join-Path $output "$name.img"
	$bootArguments = if ($bootOptions) { @('-bootoptions', $bootOptions) } else { @() }
	$result = & dotnet $launcher $app -x64 -uefi -img "-o$Optimization" -scanner -check -cores 4 -memory 512 @bootArguments `
		-s 'Launcher.Launch=false' -s "Image.ImageFile=$image" `
		-s "DefaultFolder=$output" -s "TemporaryFolder=$output" -s "Image.Folder=$output" 2>&1 | Out-String
	if ($LASTEXITCODE -ne 0 -or !(Test-Path $image)) {
		Write-Host $result
		throw "Failed to build the $name UEFI image."
	}
	return $image
}

$enabledImage = Build-Image 'x64-topology-enabled' 'x64-topology-test=1'
$disabledImage = Build-Image 'x64-topology-disabled' 'x64-topology-test=1,secondary-processors=0'
$preflightImage = Build-Image 'x64-topology-preflight-failure' 'x64-topology-test=1,x64-ap-preflight-failure-test=1'
$trampolineImage = Build-Image 'x64-topology-trampoline-failure' 'x64-topology-test=1,x64-ap-trampoline-failure-test=1'
$timeoutImage = Build-Image 'x64-topology-timeout' 'x64-topology-test=1,x64-ap-startup-timeout-test=1'
$handoffImage = Build-Image 'x64-topology-handoff-failure' 'x64-topology-test=1,x64-ap-handoff-failure-test=1'
$lateImage = Build-Image 'x64-topology-late-ready' 'x64-topology-test=1,x64-ap-late-ready-test=1'
$beforeImage = Build-Image 'x64-topology-before-registration' 'x64-topology-test=1,x64-ap-before-registration-test=1'
$afterImage = Build-Image 'x64-topology-after-registration' 'x64-topology-test=1,x64-ap-after-registration-test=1'
$lockImage = Build-Image 'x64-topology-lock-stall' 'x64-topology-test=1,x64-ap-mapping-lock-stall-test=1'
$workerImage = Build-Image 'x64-topology-early-worker' 'x64-topology-test=1,x64-ap-before-registration-test=1,x64-ap-worker-before-revocation-test=1'

function Read-SerialLog([string]$path) {
	if (!(Test-Path $path)) { return '' }
	$stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
	try {
		$reader = New-Object System.IO.StreamReader($stream)
		return $reader.ReadToEnd()
	}
	finally {
		$reader.Dispose()
		$stream.Dispose()
	}
}

function Invoke-Qemu([string]$name, [string]$image, [string]$smp, [int]$expectedSlots, [int]$expectedCores, [int]$expectedSiblings, [int]$revokedSlot = -1) {
	$serial = Join-Path $output "$name.serial.log"
	if (Test-Path $serial) { Remove-Item -LiteralPath $serial }
	$arguments = @(
		'-machine q35', '-cpu Haswell-v1', '-m 512', "-smp $smp", '-no-reboot', '-display none', '-monitor none',
		"-serial file:`"$serial`"",
		"-drive if=pflash,format=raw,readonly=on,file=`"$firmware`"",
		"-drive format=raw,file=`"$image`""
	) -join ' '
	$process = Start-Process -FilePath $qemu -ArgumentList $arguments -PassThru -NoNewWindow
	try {
		$deadline = [DateTime]::UtcNow.AddSeconds(90)
		$log = ''
		$expected = "topology.summary slots=$expectedSlots platform=$expectedSlots started=0"
		$expectedStarted = if ($revokedSlot -ge 0) { $expectedSlots - 1 } else { $expectedSlots }
		$started = "topology.started slots=$expectedSlots started=$expectedStarted"
		while ([DateTime]::UtcNow -lt $deadline -and !$process.HasExited) {
			$log = Read-SerialLog $serial
			if ($log.Contains('##PASS##')) { break }
			Start-Sleep -Milliseconds 250
		}
		$log = Read-SerialLog $serial
		if (!$log.Contains($expected) -or !$log.Contains($started) -or !$log.Contains('##PASS##')) {
			throw "Topology probe did not complete for $name. Serial output:`n$log"
		}
		if ($expectedStarted -gt 1 -and !$log.Contains('topology.parallel_workers_ok')) {
			throw "Per-processor parallel workers were not verified for $name. Serial output:`n$log"
		}
		$slots = [regex]::Matches($log, 'topology\.slot slot=(\d+) apic_id=(\d+) package=(\w+) core=(\w+) sibling=(\w+) group=(\w+) rank=(\d+) type=(\w+) l1d=(\w+) l1i=(\w+) l2=(\w+)')
		if ($slots.Count -ne $expectedSlots) { throw "Expected $expectedSlots detailed slot records for $name; got $($slots.Count)." }
		$slotNumbers = @($slots | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique)
		$apicIds = @($slots | ForEach-Object { [int]$_.Groups[2].Value } | Sort-Object -Unique)
		if ($slotNumbers.Count -ne $expectedSlots -or $apicIds.Count -ne $expectedSlots) {
			throw "Slot indices or APIC IDs were missing or duplicated for $name."
		}
		if ($expectedSlots -gt 1) {
			$prepared = [regex]::Matches($log, '(?m)^topology\.prepared slot=(\d+) startup_slot=(\d+) apic_id=(\d+) stack=([1-9]\d*) gdt=([1-9]\d*) idt=([1-9]\d*) tss=([1-9]\d*) per_cpu=([1-9]\d*)\r?$')
			if ($prepared.Count -ne $expectedSlots) { throw "Missing prepared processor resources for $name. Serial output:`n$log" }
			foreach ($entry in $prepared) {
				$slot = [int]$entry.Groups[1].Value
				$matching = @($slots | Where-Object { [int]$_.Groups[1].Value -eq $slot -and $_.Groups[2].Value -eq $entry.Groups[3].Value })
				if ($matching.Count -ne 1) { throw "Prepared resource mapping does not match topology slot $slot for $name." }
			}
			foreach ($field in 4..8) {
				$unique = @($prepared | ForEach-Object { $_.Groups[$field].Value } | Sort-Object -Unique)
				if ($unique.Count -ne $expectedSlots) { throw "Prepared processor resources are not distinct for $name (field $field)." }
			}
		}
		for ($slot = 0; $slot -lt $expectedSlots; $slot++) {
			if ($slot -eq $revokedSlot) { continue }
			if ($slot -gt 0 -and $log -notmatch "(?m)^topology\.idle slot=$slot ticks=[1-9][0-9]*\r?$") {
				throw "Secondary slot $slot did not demonstrate managed idle execution for $name. Serial output:`n$log"
			}
			$tick = [regex]::Match($log, "(?m)^topology\.tick slot=$slot before=(\d+) after=(\d+)\r?$")
			if (!$tick.Success -or [uint32]$tick.Groups[1].Value -eq [uint32]$tick.Groups[2].Value) {
				throw "Scheduler timer did not advance on slot $slot for $name. Serial output:`n$log"
			}
		}
		if ($expectedStarted -gt 1) {
			$parallel = [regex]::Matches($log, '(?m)^topology\.parallel slot=(\d+) iterations=(\d+)\r?$')
			$sum = 0
			$participating = 0
			foreach ($entry in $parallel) {
				$count = [int]$entry.Groups[2].Value
				$sum += $count
				if ($count -gt 0) { $participating++ }
			}
			if ($parallel.Count -ne $expectedSlots -or $sum -ne 256 -or $participating -lt 2) {
				throw "ParallelFor did not distribute all 256 iterations across processors for $name. Serial output:`n$log"
			}
		}
		if ($expectedSiblings -gt 1) {
			$siblingGroups = @($slots | ForEach-Object { $_.Groups[6].Value } | Sort-Object -Unique)
			if ($siblingGroups.Count -ne $expectedCores) { throw "SMT sibling groups did not match physical cores for $name." }
			foreach ($group in $siblingGroups) {
				$groupSlots = @($slots | Where-Object { $_.Groups[6].Value -eq $group })
				$siblingIds = @($groupSlots | ForEach-Object { [int]$_.Groups[5].Value } | Sort-Object -Unique)
				if ($groupSlots.Count -ne $expectedSiblings -or $siblingIds.Count -ne $expectedSiblings) {
					throw "SMT group $group did not report $expectedSiblings distinct siblings for $name."
				}
			}
		} else {
			$coreGroups = @($slots | ForEach-Object { $_.Groups[3].Value + ':' + $_.Groups[4].Value } | Sort-Object -Unique)
			if ($coreGroups.Count -ne $expectedCores) { throw "Non-SMT core IDs were not distinct for $name." }
		}
		Write-Host "$name passed: $expectedSlots slots, $expectedCores physical cores, $expectedSiblings sibling(s) per core."
	}
	finally {
		if (!$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
	}
}

Invoke-Qemu 'smt-boot-1' $enabledImage '4,sockets=1,cores=2,threads=2' 4 2 2
Invoke-Qemu 'no-smt' $enabledImage '4,sockets=1,cores=4,threads=1' 4 4 1
Invoke-Qemu 'before-registration' $beforeImage '4,sockets=1,cores=4,threads=1' 4 4 1 1
Invoke-Qemu 'after-registration' $afterImage '4,sockets=1,cores=4,threads=1' 4 4 1 1
Invoke-Qemu 'before-registration-bsp-only' $beforeImage '2,sockets=1,cores=2,threads=1' 2 2 1 1
Invoke-Qemu 'after-registration-bsp-only' $afterImage '2,sockets=1,cores=2,threads=1' 2 2 1 1
foreach ($name in @('before-registration', 'after-registration', 'before-registration-bsp-only', 'after-registration-bsp-only')) {
	$log = Read-SerialLog (Join-Path $output "$name.serial.log")
	$stage = if ($name.StartsWith('before')) { 'before' } else { 'after' }
	if (!$log.Contains('x64_scheduler.processor_revoked slot=1 apic_id=1') -or
		!$log.Contains("x64_scheduler.${stage}_registration_rejected") -or
		!$log.Contains('topology.revoked_pinned_ok') -or !$log.Contains('scheduler processor_worker.slot_revoked slot=1') -or
		([regex]::Matches($log, 'scheduler thread\.processor_redirected slot=1')).Count -ne 2 -or
		!$log.Contains('topology.revoked_mapping_ok') -or !$log.Contains('topology.revoked_work_ok')) {
		throw "Late scheduler revocation was not verified for $name. Serial output:`n$log"
	}
}
Invoke-Qemu 'single-cpu' $enabledImage '1,sockets=1,cores=1,threads=1' 1 1 1
Invoke-Qemu 'secondary-processors-disabled' $disabledImage '4,sockets=1,cores=2,threads=2' 1 1 1
Invoke-Qemu 'preflight-failure' $preflightImage '4,sockets=1,cores=4,threads=1' 1 1 1
$preflightLog = Read-SerialLog (Join-Path $output 'preflight-failure.serial.log')
if (!$preflightLog.Contains('x64_scheduler.apic_or_timer_unavailable')) {
	throw "AP preflight failure was not reported. Serial output:`n$preflightLog"
}
Invoke-Qemu 'trampoline-failure' $trampolineImage '4,sockets=1,cores=4,threads=1' 1 1 1
$trampolineLog = Read-SerialLog (Join-Path $output 'trampoline-failure.serial.log')
if (!$trampolineLog.Contains('x64_scheduler.trampoline_unavailable')) {
	throw "AP trampoline failure was not reported. Serial output:`n$trampolineLog"
}
Invoke-Qemu 'ap-timeout' $timeoutImage '4,sockets=1,cores=4,threads=1' 3 3 1
Invoke-Qemu 'all-aps-timeout' $timeoutImage '2,sockets=1,cores=2,threads=1' 1 1 1
foreach ($name in @('ap-timeout', 'all-aps-timeout')) {
	$timeoutLog = Read-SerialLog (Join-Path $output "$name.serial.log")
	if (!$timeoutLog.Contains('x64_scheduler.timeout_probe_entered apic_id=1') -or
		!$timeoutLog.Contains('x64_scheduler.processor_start_failed apic_id=1') -or
		$timeoutLog -match 'topology\.slot slot=\d+ apic_id=1\b') {
		throw "Timed-out AP was not excluded for $name. Serial output:`n$timeoutLog"
	}
}
Invoke-Qemu 'ap-handoff-failure' $handoffImage '4,sockets=1,cores=4,threads=1' 3 3 1
Invoke-Qemu 'all-aps-handoff-failure' $handoffImage '2,sockets=1,cores=2,threads=1' 1 1 1
foreach ($name in @('ap-handoff-failure', 'all-aps-handoff-failure')) {
	$handoffLog = Read-SerialLog (Join-Path $output "$name.serial.log")
	if (!$handoffLog.Contains('x64_scheduler.rejection_observed apic_id=1') -or
		!$handoffLog.Contains('x64_scheduler.processor_start_failed apic_id=1') -or
		$handoffLog -match 'topology\.slot slot=\d+ apic_id=1\b') {
		throw "Ready AP did not observe its rejection for $name. Serial output:`n$handoffLog"
	}
}
Invoke-Qemu 'ap-late-ready' $lateImage '4,sockets=1,cores=4,threads=1' 3 3 1
Invoke-Qemu 'all-aps-late-ready' $lateImage '2,sockets=1,cores=2,threads=1' 1 1 1
foreach ($name in @('ap-late-ready', 'all-aps-late-ready')) {
	$lateLog = Read-SerialLog (Join-Path $output "$name.serial.log")
	if (!$lateLog.Contains('x64_scheduler.timeout_probe_entered apic_id=1') -or
		!$lateLog.Contains('x64_scheduler.late_ready_rejected') -or
		!$lateLog.Contains('x64_scheduler.processor_start_failed apic_id=1') -or
		$lateLog -match 'topology\.slot slot=\d+ apic_id=1\b') {
		throw "Late AP was not safely rejected for $name. Serial output:`n$lateLog"
	}
}
Invoke-Qemu 'smt-boot-2' $enabledImage '4,sockets=1,cores=2,threads=2' 4 2 2

$serial = Join-Path $output 'mapping-lock-stall.serial.log'
if (Test-Path $serial) { Remove-Item -LiteralPath $serial }
$arguments = @('-machine q35', '-cpu Haswell-v1', '-m 512', '-smp 4', '-no-reboot', '-display none', '-monitor none',
	"-serial file:`"$serial`"", "-drive if=pflash,format=raw,readonly=on,file=`"$firmware`"", "-drive format=raw,file=`"$lockImage`"") -join ' '
$process = Start-Process -FilePath $qemu -ArgumentList $arguments -PassThru -NoNewWindow
try {
	$deadline = [DateTime]::UtcNow.AddSeconds(90)
	$log = ''
	while ([DateTime]::UtcNow -lt $deadline -and !$process.HasExited) {
		$log = Read-SerialLog $serial
		if ($log.Contains('##KILL##')) { break }
		Start-Sleep -Milliseconds 250
	}
	$log = Read-SerialLog $serial
	if (!$log.Contains('x64_scheduler.lock_probe_entered') -or
		!$log.Contains('x64_page_table.lock_timeout holder_slot=1 holder_apic_id=1') -or !$log.Contains('##KILL##')) {
		throw "Mapping-lock holder was not diagnosed on fatal timeout. Serial output:`n$log"
	}
	Write-Host 'mapping-lock-stall passed: fatal identified slot 1 and APIC ID 1.'
}
finally {
	if (!$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
}

$serial = Join-Path $output 'early-worker.serial.log'
if (Test-Path $serial) { Remove-Item -LiteralPath $serial }
$arguments = @('-machine q35', '-cpu Haswell-v1', '-m 512', '-smp 4', '-no-reboot', '-display none', '-monitor none',
	"-serial file:`"$serial`"", "-drive if=pflash,format=raw,readonly=on,file=`"$firmware`"", "-drive format=raw,file=`"$workerImage`"") -join ' '
$process = Start-Process -FilePath $qemu -ArgumentList $arguments -PassThru -NoNewWindow
try {
	$deadline = [DateTime]::UtcNow.AddSeconds(90)
	$log = ''
	while ([DateTime]::UtcNow -lt $deadline -and !$process.HasExited) {
		$log = Read-SerialLog $serial
		if ($log.Contains('##KILL##')) { break }
		Start-Sleep -Milliseconds 250
	}
	$log = Read-SerialLog $serial
	if (!$log.Contains('scheduler processor_worker.revoke_invalid name="early-worker" slot=1') -or !$log.Contains('##KILL##') -or $log.Contains('##PASS##')) {
		throw "Early processor-worker ordering violation was not fatal. Serial output:`n$log"
	}
	Write-Host 'early-worker passed: fatal identified the processor worker and slot.'
}
finally {
	if (!$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
}
