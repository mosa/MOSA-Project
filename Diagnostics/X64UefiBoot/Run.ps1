param(
	[ValidateRange(0, 9)]
	[int] $Optimization = 0,
	[ValidateRange(10, 300)]
	[int] $TimeoutSeconds = 60,
	[ValidateRange(1, 16)]
	[int] $Processors = 1,
	[ValidateRange(256, 4096)]
	[int] $MemoryMB = 256,
	[switch] $DisableXsave,
	[switch] $IntelMtrrProbe,
	[switch] $ApicRegisterProbe,
	[switch] $ApicRegisterFailureProbe,
	[switch] $SecondaryProcessors,
	[switch] $DisableSecondaryProcessors,
	[switch] $DefaultSmpStartupProbe,
	[switch] $ApQuarantine,
	[switch] $ApManagedProbe,
	[switch] $ApParallelProbe,
	[switch] $ApParallelFailureProbe,
	[switch] $ApInterruptProbe,
	[switch] $ApMtrrProbe,
	[switch] $ApMtrrFailureProbe,
	[switch] $ApApicRegisterProbe,
	[switch] $ApApicRegisterFailureProbe,
	[switch] $ApIpiProbe,
	[switch] $ApIpiFailureProbe,
	[switch] $ApIpiLateProbe,
	[switch] $ApIpiPreflightFailureProbe,
	[switch] $ApIpiCleanupFailureProbe,
	[switch] $ApTlbProbe,
	[switch] $ApTlbFailureProbe,
	[switch] $ApTimerProbe,
	[switch] $ApManagedFailureProbe,
	[switch] $ApIdentityFailureProbe,
	[switch] $ApTimeoutProbe,
	[switch] $ApPrerequisiteProbe,
	[switch] $ApExceptionProbe,
	[switch] $PageFaultProbe,
	[switch] $InterruptReturnProbe,
	[switch] $SchedulerProbe,
	[switch] $UnexpectedVectorProbe,
	[switch] $ProtectedMappingProbe,
	[switch] $NonCanonicalMappingProbe,
	[switch] $ProtectedFrameProbe,
	[string] $SerialOutput
)

$ErrorActionPreference = 'Stop'
$smpRequested = ($SecondaryProcessors -or $DefaultSmpStartupProbe) -and !$DisableSecondaryProcessors
if ($DefaultSmpStartupProbe -and ($Processors -lt 2 -or !$IntelMtrrProbe -or $SecondaryProcessors -or $DisableSecondaryProcessors -or $ApQuarantine -or $SchedulerProbe -or $ApicRegisterProbe -or $ApicRegisterFailureProbe -or $ProtectedMappingProbe -or $NonCanonicalMappingProbe -or $ProtectedFrameProbe)) { throw 'Default SMP startup requires IntelMtrrProbe, at least two CPUs and no other SMP or mapping probes.' }
if (@($PageFaultProbe, $InterruptReturnProbe, $SchedulerProbe, $ApicRegisterFailureProbe, $UnexpectedVectorProbe, $ProtectedMappingProbe, $NonCanonicalMappingProbe, $ProtectedFrameProbe, $ApIdentityFailureProbe, $ApTimeoutProbe, $ApPrerequisiteProbe, $ApExceptionProbe, $ApManagedFailureProbe, $ApMtrrFailureProbe, $ApParallelFailureProbe, $ApApicRegisterFailureProbe, $ApIpiFailureProbe, $ApIpiLateProbe, $ApIpiPreflightFailureProbe, $ApIpiCleanupFailureProbe, $ApTlbFailureProbe).Where({ $_ }).Count -gt 1) { throw 'Select only one fatal fault probe per boot.' }
if ($SchedulerProbe -and ($Processors -ne 1 -or $SecondaryProcessors -or $ApQuarantine -or $ApManagedProbe)) { throw 'The scheduler probe requires one processor and no SMP or AP probes.' }
if (($ProtectedMappingProbe -or $NonCanonicalMappingProbe -or $ProtectedFrameProbe -or ($ApQuarantine -and !$ApPrerequisiteProbe)) -and !$smpRequested) { throw 'The selected probe requires an enabled SecondaryProcessors request.' }
if (($ApIdentityFailureProbe -or $ApTimeoutProbe -or $ApExceptionProbe -or $ApManagedProbe) -and (!$ApQuarantine -or $Processors -lt 2)) { throw 'AP probes require ApQuarantine and at least two processors.' }
if ($ApManagedProbe -and ($ApIdentityFailureProbe -or $ApTimeoutProbe -or $ApPrerequisiteProbe -or $ApExceptionProbe -or $PageFaultProbe -or $InterruptReturnProbe -or $UnexpectedVectorProbe -or $ProtectedMappingProbe -or $NonCanonicalMappingProbe -or $ProtectedFrameProbe)) { throw 'Run the managed AP probe separately from other fatal probes.' }
if (($ApManagedFailureProbe -or $ApInterruptProbe -or $ApMtrrProbe -or $ApParallelProbe) -and !$ApManagedProbe) { throw 'Managed AP failure, interrupt, MTRR and parallel probes require ApManagedProbe.' }
if ($ApParallelProbe -and ($ApManagedFailureProbe -or $ApMtrrProbe)) { throw 'Run the parallel AP probe separately from managed identity-failure and MTRR probes.' }
if ($ApParallelFailureProbe -and (!$ApParallelProbe -or $Processors -lt 3)) { throw 'The parallel AP failure probe requires ApParallelProbe and at least three processors.' }
if ($ApMtrrProbe -and !$IntelMtrrProbe) { throw 'The AP MTRR probe requires IntelMtrrProbe.' }
if ($ApMtrrFailureProbe -and !$ApMtrrProbe) { throw 'The AP MTRR failure probe requires ApMtrrProbe.' }
if ($ApApicRegisterProbe -and (!$ApMtrrProbe -or $ApMtrrFailureProbe -or $ApManagedFailureProbe)) { throw 'The AP APIC register probe requires ApMtrrProbe without another failure probe.' }
if ($ApApicRegisterFailureProbe -and (!$ApApicRegisterProbe -or $Processors -lt 3)) { throw 'The AP APIC register failure probe requires ApApicRegisterProbe and at least three processors.' }
if ($ApIpiProbe -and (!$ApApicRegisterProbe -or $ApApicRegisterFailureProbe)) { throw 'The IPI probe requires ApApicRegisterProbe without its failure probe.' }
if (($ApIpiFailureProbe -or $ApIpiLateProbe -or $ApIpiPreflightFailureProbe -or $ApIpiCleanupFailureProbe) -and (!$ApIpiProbe -or $Processors -lt 3)) { throw 'The IPI failure and late probes require ApIpiProbe and at least three processors.' }
if ($ApTlbProbe -and (!$ApIpiProbe -or $ApIpiFailureProbe -or $ApIpiLateProbe -or $ApIpiPreflightFailureProbe -or $ApIpiCleanupFailureProbe)) { throw 'The AP TLB probe requires ApIpiProbe without IPI failure probes.' }
if ($ApTlbFailureProbe -and (!$ApTlbProbe -or $Processors -lt 3)) { throw 'The AP TLB failure probe requires ApTlbProbe and at least three processors.' }
if ($ApTimerProbe -and (!$ApIpiProbe -or $ApIpiFailureProbe -or $ApIpiLateProbe -or $ApIpiPreflightFailureProbe -or $ApIpiCleanupFailureProbe -or $ApTlbFailureProbe)) { throw 'The AP timer probe requires ApIpiProbe without failure probes.' }
if ($ApicRegisterProbe -and (!$IntelMtrrProbe -or $Processors -ne 1 -or $SecondaryProcessors -or $ApQuarantine -or $ApicRegisterFailureProbe)) { throw 'The APIC register probe requires IntelMtrrProbe, one processor and no SMP request.' }
if ($ApicRegisterFailureProbe -and ($ApQuarantine -or (!$smpRequested -and ($IntelMtrrProbe -or $Processors -ne 1)) -or ($smpRequested -and $Processors -lt 2))) { throw 'The APIC register failure probe requires either one default CPU or an SMP request with at least two CPUs.' }
if ($ApManagedFailureProbe -and ($ApInterruptProbe -or $ApMtrrProbe)) { throw 'Run managed AP failure and interrupt or MTRR probes separately.' }
if ($ApPrerequisiteProbe -and (!$ApQuarantine -or $smpRequested)) { throw 'The prerequisite probe requires ApQuarantine without an enabled SMP request.' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$qemu = Join-Path $root 'Tools\qemu\qemu-system-x86_64.exe'
$firmware = Join-Path $root 'Tools\qemu\share\edk2-x86_64-code.fd'
$launcher = Join-Path $root 'bin\Mosa.Tool.Launcher.Console.dll'
$kernel = Join-Path $root 'bin\Mosa.BareMetal.TestWorld.x64.dll'
$trampolineFile = Join-Path $root 'Source\Mosa.Kernel.BareMetal.x64\LimineApTrampoline.bin'
$work = Join-Path ([System.IO.Path]::GetTempPath()) ("mosa-x64-uefi-" + [Guid]::NewGuid().ToString('N'))
$image = Join-Path $work 'disk.img'
$binary = Join-Path $work 'kernel.bin'
$serial = Join-Path $work 'serial.txt'
$screen = Join-Path $work 'screen.ppm'
$process = $null
$client = $null

foreach ($file in @($qemu, $firmware, $launcher, $kernel)) {
	if (!(Test-Path -LiteralPath $file)) { throw "Required file not found: $file" }
}
if ($ApQuarantine -and !(Test-Path -LiteralPath $trampolineFile)) { throw "Required file not found: $trampolineFile" }
New-Item -ItemType Directory -Path $work | Out-Null
try {
	$bootOptions = 'x64-interrupt-test=1'
	if ($DefaultSmpStartupProbe) { $bootOptions += ',serialdebug,x64-ap-startup-test=1' }
	if ($ApicRegisterProbe -or $ApicRegisterFailureProbe) { $bootOptions += ',x64-apic-register-test=1' }
	if ($ApicRegisterFailureProbe) { $bootOptions += ',x64-apic-register-failure-test=1' }
	if ($SecondaryProcessors) { $bootOptions += ',secondary-processors=1' }
	if ($DisableSecondaryProcessors -or (!$SecondaryProcessors -and !$DefaultSmpStartupProbe)) { $bootOptions += ',secondary-processors=0' }
	if ($smpRequested -and !$ApQuarantine -and !$DefaultSmpStartupProbe) { $bootOptions += ',x64-ap-inventory-test=1' }
	if ($ApQuarantine) { $bootOptions += ',x64-ap-quarantine=1' }
	if ($ApManagedProbe) { $bootOptions += ',x64-ap-managed-test=1' }
	if ($ApParallelProbe) { $bootOptions += ',x64-ap-parallel-test=1' }
	if ($ApParallelFailureProbe) { $bootOptions += ',x64-ap-parallel-failure-test=1' }
	if ($ApInterruptProbe) { $bootOptions += ',x64-ap-interrupt-test=1' }
	if ($ApMtrrProbe) { $bootOptions += ',x64-ap-mtrr-test=1' }
	if ($ApMtrrFailureProbe) { $bootOptions += ',x64-ap-mtrr-failure-test=1' }
	if ($ApApicRegisterProbe) { $bootOptions += ',x64-ap-apic-register-test=1' }
	if ($ApApicRegisterFailureProbe) { $bootOptions += ',x64-ap-apic-register-failure-test=1' }
	if ($ApIpiProbe) { $bootOptions += ',x64-ap-ipi-test=1' }
	if ($ApIpiFailureProbe) { $bootOptions += ',x64-ap-ipi-failure-test=1' }
	if ($ApIpiLateProbe) { $bootOptions += ',x64-ap-ipi-late-test=1' }
	if ($ApIpiPreflightFailureProbe) { $bootOptions += ',x64-ap-ipi-preflight-failure-test=1' }
	if ($ApIpiCleanupFailureProbe) { $bootOptions += ',x64-ap-ipi-cleanup-failure-test=1' }
	if ($ApTlbProbe) { $bootOptions += ',x64-ap-tlb-test=1' }
	if ($ApTlbFailureProbe) { $bootOptions += ',x64-ap-tlb-failure-test=1' }
	if ($ApTimerProbe) { $bootOptions += ',x64-ap-timer-test=1' }
	if ($ApManagedFailureProbe) { $bootOptions += ',x64-ap-managed-failure-test=1' }
	if ($ApIdentityFailureProbe) { $bootOptions += ',x64-ap-identity-failure-test=1' }
	if ($ApTimeoutProbe) { $bootOptions += ',x64-ap-timeout-test=1' }
	if ($ApExceptionProbe) { $bootOptions += ',x64-ap-exception-test=1' }
	if ($PageFaultProbe) { $bootOptions += ',x64-page-fault-test=1' }
	if ($InterruptReturnProbe) { $bootOptions += ',x64-interrupt-return-test=1' }
	if ($SchedulerProbe) { $bootOptions += ',x64-scheduler-test=1' }
	if ($UnexpectedVectorProbe) { $bootOptions += ',x64-unexpected-vector-test=1' }
	if ($ProtectedMappingProbe) { $bootOptions += ',x64-protected-mapping-test=1' }
	if ($NonCanonicalMappingProbe) { $bootOptions += ',x64-noncanonical-mapping-test=1' }
	if ($ProtectedFrameProbe) { $bootOptions += ',x64-protected-frame-test=1' }
	& dotnet $launcher $kernel '-x64' "-o$Optimization" '-check' '-uefi' '-autolaunch-off' '-bootoptions' $bootOptions '-o' $binary '-image' $image
	if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $image)) { throw 'Image compilation failed.' }

	$elf = [IO.File]::ReadAllBytes($binary)
	if ($elf.Length -lt 64 -or [BitConverter]::ToUInt32($elf, 0) -ne 0x464c457f -or $elf[4] -ne 2 -or [BitConverter]::ToUInt16($elf, 18) -ne 62) {
		throw 'Kernel is not an x86-64 ELF64 image.'
	}
	$entry = [BitConverter]::ToUInt64($elf, 24)
	$phoff = [BitConverter]::ToUInt64($elf, 32)
	$phsize = [BitConverter]::ToUInt16($elf, 54)
	$phcount = [BitConverter]::ToUInt16($elf, 56)
	if ($phsize -lt 56 -or $phoff + $phsize * $phcount -gt $elf.Length) { throw 'Invalid ELF program headers.' }
	$magic = @('c7b1dd30df4c8b88', '0a82e883a194f07b', '9d5827dcd881dd75', 'a3148604f6fab11b', '0', '0',
		'c7b1dd30df4c8b88', '0a82e883a194f07b', '67cf3d9d378a806f', 'e304acdfc50c3c62', '0', '0',
		'c7b1dd30df4c8b88', '0a82e883a194f07b', '48dcf1cb8ad2b852', '63984e959a98244b', '0', '0',
		'c7b1dd30df4c8b88', '0a82e883a194f07b', 'c5e77b6b397e7b43', '27637845accdcf3c', '0', '0')
	if ($smpRequested) {
		$magic += @('c7b1dd30df4c8b88', '0a82e883a194f07b', '95a67b819a1b857e', 'a0b61b723b6a73e0', '0', '0', '0')
	} else {
		$magic += @('0', '0', '0', '0', '0', '0', '0')
	}
	$found = 0
	$trampolineMatches = 0
	$trampoline = if ($ApQuarantine) { [IO.File]::ReadAllBytes($trampolineFile) } else { @() }
	if ($ApQuarantine -and $trampoline.Length -ne 160) { throw 'Unexpected AP trampoline size.' }
	$entryOffset = -1
	$requestAddress = [UInt64]0
	for ($i = 0; $i -lt $phcount; $i++) {
		$p = [int]$phoff + $i * $phsize
		if ([BitConverter]::ToUInt32($elf, $p) -ne 1) { continue }
		$flags = [BitConverter]::ToUInt32($elf, $p + 4)
		$fileOffset = [BitConverter]::ToUInt64($elf, $p + 8)
		$address = [BitConverter]::ToUInt64($elf, $p + 16)
		$fileSize = [BitConverter]::ToUInt64($elf, $p + 32)
		if ($fileOffset + $fileSize -gt $elf.Length) { throw 'ELF segment extends beyond the file.' }
		if (($flags -band 1) -and $entry -ge $address -and $entry - $address -lt $fileSize) {
			$entryOffset = [int]($fileOffset + ($entry - $address))
		}
		if ($ApQuarantine -and ($flags -band 1)) {
			$firstPage = (4096 - ($address -band 4095)) -band 4095
			for ($j = [UInt64]$firstPage; $j + $trampoline.Length -le $fileSize; $j += 4096) {
				$at = [int]($fileOffset + $j)
				if ($elf[$at] -ne $trampoline[0] -or $elf[$at + 1] -ne $trampoline[1]) { continue }
				$matches = $true
				for ($k = 2; $k -lt $trampoline.Length; $k++) {
					if ($elf[$at + $k] -ne $trampoline[$k]) { $matches = $false; break }
				}
				if ($matches) { $trampolineMatches++ }
			}
		}
		if (($flags -band 2) -eq 0) { continue }
		for ($j = [UInt64]0; $j + 8 * $magic.Length -le $fileSize; $j++) {
			if ((($address + $j) -band 7) -ne 0) { continue }
			$at = [int]($fileOffset + $j)
			if ([BitConverter]::ToUInt64($elf, $at) -ne [Convert]::ToUInt64($magic[0], 16)) { continue }
			$matches = $true
			for ($k = 1; $k -lt $magic.Length; $k++) {
				if ([BitConverter]::ToUInt64($elf, $at + 8 * $k) -ne [Convert]::ToUInt64($magic[$k], 16)) { $matches = $false; break }
			}
			if ($matches) { $found++; $requestAddress = $address + $j }
		}
	}
	if ($found -ne 1 -or $entryOffset -lt 0 -or $entryOffset + 11 -gt $elf.Length) { throw 'Limine requests or executable entry missing from ELF load segments.' }
	if ($ApQuarantine -and $trampolineMatches -ne 1) { throw 'Expected exactly one page-aligned AP trampoline in an executable ELF segment.' }
	if ($elf[$entryOffset] -ne 0x48 -or $elf[$entryOffset + 1] -ne 0xb8 -or
		[BitConverter]::ToUInt64($elf, $entryOffset + 2) -ne $requestAddress -or $elf[$entryOffset + 10] -ne 0x50) {
		throw 'The entry trampoline does not pass the full-width request address.'
	}

	$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
	$listener.Start()
	$port = $listener.LocalEndpoint.Port
	$listener.Stop()
	$cpu = if ($IntelMtrrProbe) { 'max,vendor=GenuineIntel' } else { 'max' }
	if ($DisableXsave) { $cpu += ',-xsave' }
	$arguments = "-machine q35 -cpu $cpu -smp $Processors -m $MemoryMB -display none -no-reboot -monitor tcp:127.0.0.1:$port,server,nowait -serial file:serial.txt -drive if=pflash,format=raw,readonly=on,file=`"$firmware`" -drive format=raw,file=disk.img"
	$process = Start-Process -FilePath $qemu -WorkingDirectory $work -ArgumentList $arguments -PassThru -WindowStyle Hidden
	$deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
	$framebufferMarker = 'MOSA X64 MANAGED BOOT OK'
	$startupMarker = 'Mosa.BareMetal.TextWorld.x64'
	$interruptMarker = 'MOSA X64 INTERRUPT PROBE OK'
	$hardwareInterruptMarker = 'MOSA X64 HARDWARE IRQ PROBE OK'
	$portInputMarker = 'MOSA X64 32-BIT PORT INPUT PROBE OK'
	$apicMsrMarker = 'MOSA X64 APIC MSR PROBE OK'
	$directMappingMarker = 'MOSA X64 DIRECT MAPPING PROBE OK'
	$apicMappingPattern = 'MOSA X64 APIC MAPPING (CANDIDATE|UNAVAILABLE)'
	$apicAliasPattern = '(?m)^MOSA X64 APIC ALIASES: 2 CONFLICTS: 2\r?$'
	$mtrrPattern = if ($IntelMtrrProbe) { '(?m)^MOSA X64 APIC BSP MTRR TYPE: 0\r?$' } else { '(?m)^MOSA X64 APIC BSP MTRR (TYPE: [01456]|UNAVAILABLE)\r?$' }
	$effectivePattern = if ($IntelMtrrProbe) { '(?m)^MOSA X64 APIC BSP EFFECTIVE UC AUDIT PROVEN\r?$' } else { '(?m)^MOSA X64 APIC BSP EFFECTIVE UC AUDIT (PROVEN|INCONCLUSIVE|UNAVAILABLE)\r?$' }
	$cpuPattern = "(?m)^MOSA X64 ACPI ENABLED CPUS: $Processors\r?$"
	$parkedPattern = "(?m)^MOSA X64 LIMINE PARKED CPUS: $($Processors - 1)\r?$"
	$quarantinePattern = "(?m)^MOSA X64 QUARANTINED CPUS: $($Processors - 1)\r?$"
	$managedPattern = "(?m)^MOSA X64 MANAGED AP PROBES: $($Processors - 1)\r?$"
	$apParallelPattern = "(?m)^MOSA X64 PARALLEL AP PROBES: $($Processors - 1)\r?$"
	$apInterruptPattern = "(?m)^MOSA X64 AP INTERRUPT PROBES: $($Processors - 1)\r?$"
	$apMtrrPattern = "(?m)^MOSA X64 AP MTRR PROBES: $($Processors - 1)\r?$"
	$apApicRegisterPattern = "(?m)^MOSA X64 AP APIC REGISTER PROBES: $($Processors - 1)\r?$"
	$apIpiPattern = "(?m)^MOSA X64 AP IPI PROBES: $($Processors - 1)\r?$"
	$frameProtectionMarker = 'MOSA X64 LIMINE FRAME PROTECTION OK'
	$faultStart = 'MOSA X64 PAGE FAULT PROBE START'
	$faultPattern = '(?m)^x64\.IDT: unexpected interrupt vector E error 0\r?$'
	if ($InterruptReturnProbe) {
		$faultStart = 'MOSA X64 INTERRUPT RETURN PROBE START'
		$faultPattern = '(?m)^MOSA X64 INTERRUPT RETURN PROBE OK\r?$'
	}
	if ($SchedulerProbe) {
		$faultStart = 'MOSA X64 SCHEDULER PROBE START'
		$faultPattern = '(?m)^MOSA X64 SCHEDULER PROBE OK\r?$'
	}
	if ($ApicRegisterFailureProbe) {
		$faultStart = if ($smpRequested) { 'x64.LocalAPIC: register probe requires one processor and no SMP request' } else { 'x64.LocalAPIC: register probe cannot prove uncached aliases' }
		$faultPattern = '(?m)^MOSA X64 APIC REGISTER PROBE REJECTED\r?$'
	}
	if ($UnexpectedVectorProbe) {
		$faultStart = 'MOSA X64 UNEXPECTED VECTOR PROBE START'
		$faultPattern = '(?m)^x64\.IDT: unexpected interrupt vector C8 error 0\r?$'
	}
	if ($ProtectedMappingProbe) {
		$faultStart = 'MOSA X64 PROTECTED MAPPING PROBE START'
		$faultPattern = '(?m)^x64\.PageTable: refusing to change or alias protected memory\r?$'
	}
	if ($ProtectedFrameProbe) {
		$faultStart = 'MOSA X64 PROTECTED FRAME PROBE START'
		$faultPattern = '(?m)^PageFrameAllocator: refusing release of protected platform memory\r?$'
	}
	if ($NonCanonicalMappingProbe) {
		$faultStart = 'MOSA X64 NONCANONICAL MAPPING PROBE START'
		$faultPattern = '(?m)^x64\.PageTable: refusing non-canonical virtual address\r?$'
	}
	if ($ApIdentityFailureProbe) {
		$faultStart = 'x64.AP: quarantine identity failure probe'
		$faultPattern = '(?m)^x64\.AP: quarantine acknowledgement failed for APIC ID: 1\r?$'
	}
	if ($ApTimeoutProbe) {
		$faultStart = 'x64.AP: quarantine timeout probe'
		$faultPattern = '(?m)^x64\.AP: quarantine acknowledgement timed out for APIC ID: 1\r?$'
	}
	if ($ApPrerequisiteProbe) {
		$faultStart = 'x64.AP: quarantine requires an enabled Limine SMP request'
		$faultPattern = 'x64\.AP: quarantine requires an enabled Limine SMP request'
	}
	if ($ApExceptionProbe) {
		$faultStart = 'x64.AP: quarantine acknowledged before exception: 1'
		$faultPattern = '(?m)^x64\.AP: quarantined processor failed for APIC ID: 1\r?$'
	}
	if ($ApManagedFailureProbe) {
		$faultStart = 'x64.AP: managed identity failure probe'
		$faultPattern = '(?m)^x64\.AP: managed probe failed for APIC ID: 1\r?$'
	}
	if ($ApParallelFailureProbe) {
		$faultStart = 'x64.AP: releasing APIC ID: 1'
		$faultPattern = '(?m)^x64\.AP: parallel managed readiness failed for APIC ID: 1\r?$'
	}
	if ($ApMtrrFailureProbe) {
		$faultStart = 'x64.AP: MTRR comparison failure probe'
		$faultPattern = '(?m)^x64\.AP: managed probe failed for APIC ID: 1\r?$'
	}
	if ($ApApicRegisterFailureProbe) {
		$faultStart = 'x64.AP: APIC register identity failure probe'
		$faultPattern = '(?m)^x64\.AP: managed probe failed for APIC ID: 1\r?$'
	}
	if ($ApIpiFailureProbe) {
		$faultStart = 'x64.AP: IPI first acknowledgement observed'
		$faultPattern = '(?m)^x64\.AP: IPI exchange failed for APIC ID: 1\r?$'
	}
	if ($ApIpiLateProbe) {
		$faultStart = 'x64.AP: IPI acknowledgement timed out before delayed delivery'
		$faultPattern = '(?m)^x64\.AP: IPI exchange failed for APIC ID: 1\r?$'
	}
	if ($ApIpiPreflightFailureProbe) {
		$faultStart = 'x64.AP: unmasked LVT rejected before IPI send'
		$faultPattern = '(?m)^x64\.AP: IPI exchange failed for APIC ID: 1\r?$'
	}
	if ($ApIpiCleanupFailureProbe) {
		$faultStart = 'x64.AP: IPI cleanup failure retained target and mapping'
		$faultPattern = '(?m)^x64\.AP: IPI cleanup failure retained target and mapping\r?$'
	}
	if ($ApTlbFailureProbe) {
		$faultStart = 'x64.AP: TLB replacement mismatch detected after IPI'
		$faultPattern = '(?m)^x64\.AP: IPI exchange failed for APIC ID: 1\r?$'
	}
	$expectFatal = $PageFaultProbe -or $InterruptReturnProbe -or $SchedulerProbe -or $ApicRegisterFailureProbe -or $UnexpectedVectorProbe -or $ProtectedMappingProbe -or $NonCanonicalMappingProbe -or $ProtectedFrameProbe -or $ApIdentityFailureProbe -or $ApTimeoutProbe -or $ApPrerequisiteProbe -or $ApExceptionProbe -or $ApManagedFailureProbe -or $ApMtrrFailureProbe -or $ApParallelFailureProbe -or $ApApicRegisterFailureProbe -or $ApIpiFailureProbe -or $ApIpiLateProbe -or $ApIpiPreflightFailureProbe -or $ApIpiCleanupFailureProbe -or $ApTlbFailureProbe
	$output = ''
	$probesComplete = $false
	$faultComplete = $false
	while ([DateTime]::UtcNow -lt $deadline) {
		if ($process.HasExited) { throw "QEMU exited early with code $($process.ExitCode). Serial output: $output" }
		if (Test-Path -LiteralPath $serial) {
			$stream = [IO.File]::Open($serial, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
			try {
				$reader = [IO.StreamReader]::new($stream)
				try { $output = $reader.ReadToEnd() } finally { $reader.Dispose() }
			} finally { $stream.Dispose() }
			if ($output -match 'MOSA X64 ERROR:') { throw "Kernel startup failed: $output" }
			if ($IntelMtrrProbe -and $output -match '(?m)^MOSA X64 APIC BSP MTRR (TYPE: [1456]|UNAVAILABLE)\r?$') { throw "Unexpected Intel QEMU MTRR result: $output" }
			if ($IntelMtrrProbe -and $output -match '(?m)^MOSA X64 APIC BSP EFFECTIVE UC AUDIT (INCONCLUSIVE|UNAVAILABLE)\r?$') { throw "Unexpected Intel QEMU effective UC audit: $output" }
			if ($ApicRegisterProbe -and $output.Contains('MOSA X64 APIC REGISTER PROBE OK') -and $output -notmatch '(?m)^x64\.LocalAPIC: BSP spurious register 10F\r?$') { throw "Unexpected QEMU firmware spurious register: $output" }
			$faultComplete = $output.Contains($faultStart) -and ($output -match $faultPattern) -and $output.Contains('***Fatal***') -and (!$ApIpiLateProbe -or ($output.Contains('x64.AP: delayed IPI acknowledged after timeout') -and $output.Contains('x64.AP: delayed IPI target remains in managed wait')))
			if ($output.Contains('***Fatal***') -and (!$expectFatal -or !$faultComplete)) { throw "Unexpected fatal error: $output" }
$probesComplete = $output.Contains($startupMarker) -and $output.Contains($interruptMarker) -and $output.Contains($hardwareInterruptMarker) -and $output.Contains($portInputMarker) -and $output.Contains($apicMsrMarker) -and $output.Contains($directMappingMarker) -and ($output -match $apicMappingPattern) -and ($output -match $apicAliasPattern) -and ($output -match $mtrrPattern) -and ($output -match $effectivePattern) -and ($output -match $cpuPattern) -and (!$ApicRegisterProbe -or $output.Contains('MOSA X64 APIC REGISTER PROBE OK')) -and (!$smpRequested -or (($output -match $parkedPattern) -and $output.Contains($frameProtectionMarker))) -and (!$ApQuarantine -or ($output -match $quarantinePattern)) -and (!$ApManagedProbe -or ($output -match $managedPattern)) -and (!$ApParallelProbe -or ($output -match $apParallelPattern)) -and (!$ApInterruptProbe -or ($output -match $apInterruptPattern)) -and (!$ApMtrrProbe -or ($output -match $apMtrrPattern)) -and (!$ApApicRegisterProbe -or ($output -match $apApicRegisterPattern))
if ($ApParallelProbe) { $probesComplete = $probesComplete -and $output.Contains('x64.AP: parallel all-core visibility verified') }
if ($ApApicRegisterProbe) { $probesComplete = $probesComplete -and $output.Contains('x64.LocalAPIC: audited mapping protected from remaps and release') }
if ($DefaultSmpStartupProbe) { $probesComplete = $probesComplete -and $output.Contains('MOSA X64 AP STARTUP PROBE OK') -and ($output -match "(?m)^M1 I smp x64_scheduler\.processors_parked count=$($Processors - 1)\r?$") }
if ($ApTimerProbe) { $probesComplete = $probesComplete -and ([regex]::Matches($output, '(?m)^x64\.AP: one-shot timer verified for ID: \d+\r?$').Count -eq ($Processors - 1)) }
if ($SchedulerProbe) {
	$xsaveMarker = if ($DisableXsave) { 'MOSA X64 XSAVE DISABLED' } else { 'MOSA X64 XSAVE ENABLED' }
	$probesComplete = $probesComplete -and $output.Contains($xsaveMarker)
}
			if ($ApIdentityFailureProbe -or $ApTimeoutProbe -or $ApPrerequisiteProbe -or $ApExceptionProbe -or $ApManagedFailureProbe -or $ApMtrrFailureProbe -or $ApParallelFailureProbe -or $ApApicRegisterFailureProbe -or $ApIpiFailureProbe -or $ApIpiLateProbe -or $ApIpiPreflightFailureProbe -or $ApIpiCleanupFailureProbe -or $ApTlbFailureProbe) { $probesComplete = $output.Contains($framebufferMarker) -and $faultComplete }
			if (($ApExceptionProbe -or $ApManagedFailureProbe -or $ApMtrrFailureProbe -or $ApParallelFailureProbe -or $ApApicRegisterFailureProbe -or $ApIpiFailureProbe -or $ApIpiLateProbe -or $ApIpiPreflightFailureProbe -or $ApIpiCleanupFailureProbe -or $ApTlbFailureProbe) -and $output.Contains('x64.AP: releasing APIC ID: 2')) { throw "A later AP was released after the failure: $output" }
			if (!$smpRequested -and $output.Contains('MOSA X64 LIMINE PARKED CPUS:')) { throw "Unexpected Limine SMP inventory: $output" }
			if ($probesComplete -and (!$expectFatal -or $faultComplete)) { break }
		}
		Start-Sleep -Milliseconds 200
	}
	if (!$probesComplete -or ($expectFatal -and !$faultComplete)) { throw "Timed out waiting for kernel startup and interrupt probes. Serial output: $output" }
	if ($ApIpiProbe -and !$ApIpiFailureProbe -and !$ApIpiLateProbe -and !$ApIpiPreflightFailureProbe -and !$ApIpiCleanupFailureProbe -and !$ApTlbFailureProbe) {
		if ($output -notmatch $apIpiPattern) { throw "Missing AP IPI completion count: $output" }
		for ($id = 1; $id -lt $Processors; $id++) {
			if ($output -notmatch "(?m)^ipi\.roundtrip apic_id=$id slot=\d+ sent=2 received=2\r?$") {
				throw "Missing IPI round-trip counters for APIC ID ${id}: $output"
			}
		}
	}
	if ($ApTlbProbe -and !$ApTlbFailureProbe) {
		for ($id = 1; $id -lt $Processors; $id++) {
			$pattern = "(?m)^x64\.AP: TLB remap and IPI invalidation verified for ID: $id\r?$"
			if ([regex]::Matches($output, $pattern).Count -ne 1) { throw "Missing or duplicate TLB verification for APIC ID ${id}: $output" }
		}
	}
	if ($ApApicRegisterProbe -and !$ApApicRegisterFailureProbe -and !$ApIpiFailureProbe -and !$ApIpiLateProbe -and !$ApIpiPreflightFailureProbe -and !$ApIpiCleanupFailureProbe -and !$ApTlbFailureProbe) {
		for ($id = 1; $id -lt $Processors; $id++) {
			$pattern = "(?m)^x64\.AP: APIC routing snapshot for ID: $id\r?\n" +
				'x64\.AP: SVR: [0-9A-F]+\r?\n' + 'x64\.AP: TPR: [0-9A-F]+\r?\n' +
				'x64\.AP: PPR: [0-9A-F]+\r?\n' + 'x64\.AP: ICR: [0-9A-F]+\r?\n' +
				'x64\.AP: LVT timer: [0-9A-F]+\r?\n' + 'x64\.AP: LINT0: [0-9A-F]+\r?\n' +
				'x64\.AP: LINT1: [0-9A-F]+\r?$'
			$snapshots = [regex]::Matches($output, $pattern)
			if ($snapshots.Count -ne 1) { throw "Missing or duplicate APIC routing snapshot for APIC ID ${id}: $output" }
			Write-Host $snapshots[0].Value
		}
	}

	$client = [Net.Sockets.TcpClient]::new('127.0.0.1', $port)
	$stream = $client.GetStream()
	$command = [Text.Encoding]::ASCII.GetBytes("screendump screen.ppm`n")
	$stream.Write($command, 0, $command.Length)
	while (!(Test-Path -LiteralPath $screen) -and [DateTime]::UtcNow -lt $deadline) {
		if ($process.HasExited) { throw 'QEMU exited before taking a screenshot.' }
		Start-Sleep -Milliseconds 100
	}
	if (!(Test-Path -LiteralPath $screen)) { throw 'Timed out waiting for framebuffer screenshot.' }
	# QEMU writes the screenshot asynchronously; wait for its complete PPM payload.
	$header = $null
	$readError = $null
	do {
		try {
			$bytes = [IO.File]::ReadAllBytes($screen)
			$readError = $null
		} catch [IO.IOException] {
			$readError = $_
			Start-Sleep -Milliseconds 100
			continue
		}
		$prefix = [Text.Encoding]::ASCII.GetString($bytes, 0, [Math]::Min($bytes.Length, 100))
		$header = [regex]::Match($prefix, '^P6\s+(\d+)\s+(\d+)\s+255\n')
		if ($header.Success) {
			$width = [int]$header.Groups[1].Value
			$height = [int]$header.Groups[2].Value
			$size = [long]$header.Length + [long]$width * $height * 3
			if ($bytes.Length -eq $size) { break }
		}
		Start-Sleep -Milliseconds 100
	} while ([DateTime]::UtcNow -lt $deadline)
	if ($readError) { throw "Unable to read framebuffer screenshot: $readError" }
	if (!$header -or !$header.Success -or $bytes.Length -ne $size -or $width -lt 304 -or $height -lt 30) { throw 'Invalid or incomplete framebuffer screenshot.' }

	$rows = @(
		'#...# .###. .###. .###. ..... #...# ..##. ...#. ..... #...# .###. #...# .###. .###. ##### ####. ..... ####. .###. .###. ##### ..... .###. #...#',
		'##.## #...# #...# #...# ..... #...# .#... ..##. ..... ##.## #...# #...# #...# #...# #.... #...# ..... #...# #...# #...# ..#.. ..... #...# #..#.',
		'#.#.# #...# #.... #...# ..... .#.#. #.... .#.#. ..... #.#.# #...# #...# #...# #.... #.... #...# ..... #...# #...# #...# ..#.. ..... #...# #.#..',
		'#.#.# #...# .###. ##### ..... ..#.. ####. #..#. ..... #.#.# ##### ##..# ##### #.... ####. #...# ..... ####. #...# #...# ..#.. ..... #...# ##...',
		'#...# #...# ....# #...# ..... .#.#. #...# ##### ..... #...# #...# #.#.# #...# #.### #.... #...# ..... #...# #...# #...# ..#.. ..... #...# #.#..',
		'#...# #...# #...# #...# ..... #...# #...# ...#. ..... #...# #...# #..## #...# #...# #.... #...# ..... #...# #...# #...# ..#.. ..... #...# #..#.',
		'#...# .###. .###. #...# ..... #...# .###. ...#. ..... #...# #...# #...# #...# .###. ##### ####. ..... ####. .###. .###. ..#.. ..... .###. #...#'
	)
	for ($y = 0; $y -lt 7; $y++) {
		$glyphs = $rows[$y].Split(' ')
		if ($glyphs.Length -ne $framebufferMarker.Length) { throw 'Invalid expected glyph data.' }
		for ($c = 0; $c -lt $framebufferMarker.Length; $c++) {
			for ($x = 0; $x -lt 6; $x++) {
				$expected = if ($x -lt 5 -and $glyphs[$c][$x] -eq '#') { 255 } else { 0 }
				for ($dy = 0; $dy -lt 2; $dy++) {
					for ($dx = 0; $dx -lt 2; $dx++) {
						$offset = $header.Length + ((16 + $y * 2 + $dy) * $width + 16 + $c * 12 + $x * 2 + $dx) * 3
						if ($bytes[$offset] -ne $expected -or $bytes[$offset + 1] -ne $expected -or $bytes[$offset + 2] -ne $expected) {
							throw "Framebuffer mismatch at character $c, pixel ($x,$y), scale ($dx,$dy)."
						}
					}
				}
			}
		}
	}
	if ($output -match $apicMappingPattern) { Write-Host $Matches[0] }
	if ($output -match $apicAliasPattern) { Write-Host $Matches[0] }
	if ($output -match $mtrrPattern) { Write-Host $Matches[0] }
	if ($output -match $effectivePattern) { Write-Host $Matches[0] }
	if ($smpRequested -and $output -match $parkedPattern) { Write-Host $Matches[0] }
	if ($ApQuarantine -and $output -match $quarantinePattern) { Write-Host $Matches[0] }
	if ($ApManagedProbe -and $output -match $managedPattern) { Write-Host $Matches[0] }
	if ($ApParallelProbe -and $output -match $apParallelPattern) { Write-Host $Matches[0] }
	if ($ApInterruptProbe -and $output -match $apInterruptPattern) { Write-Host $Matches[0] }
	if ($ApMtrrProbe -and $output -match $apMtrrPattern) { Write-Host $Matches[0] }
	if ($ApApicRegisterProbe -and $output -match $apApicRegisterPattern) { Write-Host $Matches[0] }
	if ($ApIpiProbe -and $output -match $apIpiPattern) { Write-Host $Matches[0] }
	if ($ApTimerProbe) { [regex]::Matches($output, '(?m)^x64\.AP: one-shot timer verified for ID: \d+\r?$') | ForEach-Object { Write-Host $_.Value } }
	if ($ApIdentityFailureProbe -or $ApTimeoutProbe -or $ApPrerequisiteProbe -or $ApExceptionProbe -or $ApManagedFailureProbe -or $ApMtrrFailureProbe -or $ApParallelFailureProbe -or $ApApicRegisterFailureProbe -or $ApIpiFailureProbe -or $ApIpiLateProbe -or $ApIpiPreflightFailureProbe -or $ApIpiCleanupFailureProbe -or $ApTlbFailureProbe) {
		Write-Host "PASS: x64 AP failure probe produced the expected fatal diagnostic and framebuffer marker (-o$Optimization)."
	} elseif ($expectFatal) {
		Write-Host "PASS: x64 UEFI startup, IRQ probes, expected fatal diagnostic and framebuffer marker (-o$Optimization)."
	} else {
		Write-Host "PASS: x64 UEFI startup, software and hardware IRQ probes, and framebuffer marker (-o$Optimization)."
	}
}
finally {
	if ($client) { $client.Close() }
	if ($process -and !$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
	if ($SerialOutput -and (Test-Path -LiteralPath $serial)) {
		Copy-Item -LiteralPath $serial -Destination $SerialOutput -Force
	}
	foreach ($file in @($image, $binary, $serial, $screen)) {
		if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
	}
	Remove-Item -LiteralPath $work -Force
}
