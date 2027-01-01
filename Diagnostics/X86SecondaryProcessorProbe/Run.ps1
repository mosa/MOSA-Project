param(
	[string]$OutputRoot = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
$nasm = Join-Path $root 'Tools\nasm\nasm.exe'
$qemu = Join-Path $root 'Tools\qemu\qemu-system-i386.exe'
if (!(Test-Path -LiteralPath $nasm) -or !(Test-Path -LiteralPath $qemu)) {
	throw 'The repository NASM and QEMU executables are required.'
}

if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
	$OutputRoot = Join-Path ([System.IO.Path]::GetTempPath()) 'MOSA\X86SecondaryProcessorProbe'
}
$directory = Join-Path ([System.IO.Path]::GetFullPath($OutputRoot)) ([guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $directory -Force | Out-Null
$boot = Join-Path $directory 'boot.bin'
$secondary = Join-Path $directory 'secondary.bin'
$modifiedTrampoline = Join-Path $directory 'ApTrampoline.asm'
$setup = Join-Path $directory 'setup.bin'
$image = Join-Path $directory 'probe.img'
$log = Join-Path $directory 'debug.log'
$process = $null
try {
	$cases = @(
		@{ Name = 'prototype, two CPUs'; Cores = 2; Kernel = $false; BadId = $false; Expected = 'PASS' },
		@{ Name = 'prototype, one CPU'; Cores = 1; Kernel = $false; BadId = $false; Expected = 'FAIL' },
		@{ Name = 'kernel trampoline, two CPUs'; Cores = 2; Kernel = $true; BadId = $false; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, PAT present'; Cores = 2; Kernel = $true; Cpu = 'qemu32,+pat'; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, PAT absent'; Cores = 2; Kernel = $true; Cpu = 'qemu32,-pat'; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, MSR unsupported'; Cores = 2; Kernel = $true; Cpu = 'qemu32,-msr'; NoMsr = $true; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, APIC feature missing (injected)'; Cores = 2; Kernel = $true; Mutation = 'NoApic'; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, non-UC PAT (injected)'; Cores = 2; Kernel = $true; Cpu = 'qemu32,+pat'; Mutation = 'BadPat'; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, x2APIC mode (injected)'; Cores = 2; Kernel = $true; Mutation = 'X2Apic'; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, PAE mode (injected)'; Cores = 2; Kernel = $true; Mutation = 'Pae'; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, one CPU'; Cores = 1; Kernel = $true; BadId = $false; Expected = 'FAIL' },
		@{ Name = 'kernel trampoline, wrong APIC ID'; Cores = 2; Kernel = $true; BadId = $true; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, invalid version'; Cores = 2; Kernel = $true; BadVersion = $true; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, invalid stack'; Cores = 2; Kernel = $true; BadStack = $true; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, short stack'; Cores = 2; Kernel = $true; SmallStack = $true; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, unaligned stack'; Cores = 2; Kernel = $true; UnalignedStack = $true; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, null stack base'; Cores = 2; Kernel = $true; NullStack = $true; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, null page directory'; Cores = 2; Kernel = $true; NullCr3 = $true; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, unaligned page directory'; Cores = 2; Kernel = $true; UnalignedCr3 = $true; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, mismatched APIC base'; Cores = 2; Kernel = $true; BadApicBase = $true; Expected = 'PASS' },
		@{ Name = 'kernel trampoline, page fault'; Cores = 2; Kernel = $true; FaultApic = $true; Expected = 'PASS' }
	)
	foreach ($case in $cases) {
		$defines = @()
		if ($case.Kernel) { $defines += '-DKERNEL_TRAMPOLINE' }
		if ($case.BadId -or $case.BadVersion -or $case.BadStack -or $case.SmallStack -or $case.UnalignedStack -or $case.NullStack -or $case.NullCr3 -or $case.UnalignedCr3 -or $case.BadApicBase -or $case.FaultApic -or $case.NoMsr -or $case.Mutation) { $defines += '-DEXPECT_REJECT' }
		if ($case.SmallStack) { $defines += '-DSMALL_STACK' }
		if ($case.UnalignedStack) { $defines += '-DUNALIGNED_STACK' }
		if ($case.BadApicBase) { $defines += '-DBAD_APIC_BASE' }
		if ($case.FaultApic) { $defines += '-DFAULT_APIC' }
		if ($case.BadId) { $defines += '-DBAD_ID' }
		if ($case.BadVersion) { $defines += '-DBAD_VERSION' }
		if ($case.BadStack) { $defines += '-DBAD_STACK' }
		if ($case.NullStack) { $defines += '-DNULL_STACK' }
		if ($case.NullCr3) { $defines += '-DNULL_CR3' }
		if ($case.UnalignedCr3) { $defines += '-DUNALIGNED_CR3' }
		& $nasm -f bin @defines (Join-Path $PSScriptRoot 'Boot.asm') -o $boot
		if ($LASTEXITCODE -ne 0) { throw 'Boot sector assembly failed.' }
		if ($case.Kernel) {
			if ($case.Mutation) {
				$source = Get-Content -Raw (Join-Path $root 'Source\Mosa.Kernel.BareMetal.x86\ApTrampoline.asm')
				switch ($case.Mutation) {
					'NoApic' { $pattern = 'mov eax, edx\s+and eax, \(1 << 5\) \| \(1 << 9\)'; $replacement = "mov eax, edx`n`tand eax, ~(1 << 9)`n`tand eax, (1 << 5) | (1 << 9)" }
					'BadPat' { $pattern = 'mov ecx, 0x277\s+rdmsr'; $replacement = "mov ecx, 0x277`n`trdmsr`n`tor eax, 0x01000000" }
					'X2Apic' { $pattern = 'mov ecx, 0x1B\s+rdmsr'; $replacement = "mov ecx, 0x1B`n`trdmsr`n`tor eax, 0x400" }
					'Pae' { $pattern = 'mov eax, cr4\s+test eax, 1 << 5'; $replacement = "mov eax, cr4`n`tor eax, 1 << 5`n`ttest eax, 1 << 5" }
					default { throw 'Unknown test-only trampoline mutation.' }
				}
				if ([regex]::Matches($source, $pattern).Count -ne 1) { throw 'Test-only trampoline mutation did not match uniquely.' }
				[IO.File]::WriteAllText($modifiedTrampoline, [regex]::Replace($source, $pattern, $replacement))
				& $nasm -f bin $modifiedTrampoline -o $secondary
				if ($LASTEXITCODE -ne 0) { throw 'Test-only trampoline assembly failed.' }
				$secondaryBytes = [IO.File]::ReadAllBytes($secondary)
			} else {
				$secondaryBytes = [IO.File]::ReadAllBytes((Join-Path $root 'Source\Mosa.Kernel.BareMetal.x86\ApTrampoline.bin'))
			}
			if ($secondaryBytes.Length -ne 512 -or $secondaryBytes[83] -ne 0xBE -or $secondaryBytes[84] -ne 0x34 -or $secondaryBytes[85] -ne 0x12 -or $secondaryBytes[86] -ne 0xCD -or $secondaryBytes[87] -ne 0xAB) {
				throw 'Invalid kernel trampoline handoff patch instruction.'
			}
			& $nasm -f bin @defines (Join-Path $PSScriptRoot 'KernelSetup.asm') -o $setup
			if ($LASTEXITCODE -ne 0) { throw 'Kernel trampoline setup assembly failed.' }
			$setupBytes = [IO.File]::ReadAllBytes($setup)
			if ($setupBytes.Length -ne 512) { throw 'Invalid kernel trampoline setup sector.' }
		} else {
			& $nasm -f bin (Join-Path $PSScriptRoot 'Secondary.asm') -o $secondary
			if ($LASTEXITCODE -ne 0) { throw 'Secondary processor assembly failed.' }
			$secondaryBytes = [IO.File]::ReadAllBytes($secondary)
		}
		$bootBytes = [IO.File]::ReadAllBytes($boot)
		if ($bootBytes.Length -ne 512 -or $secondaryBytes.Length -ne 512 -or $bootBytes[510] -ne 0x55 -or $bootBytes[511] -ne 0xAA) {
			throw 'Invalid probe sectors.'
		}
		$disk = New-Object byte[] 1474560
		[Array]::Copy($bootBytes, 0, $disk, 0, 512)
		[Array]::Copy($secondaryBytes, 0, $disk, 512, 512)
		if ($case.Kernel) { [Array]::Copy($setupBytes, 0, $disk, 1024, 512) }
		[IO.File]::WriteAllBytes($image, $disk)
		if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log -Force }
		$cpu = if ($case.Cpu) { $case.Cpu } else { 'qemu32' }
		$arguments = @('-machine', 'pc,accel=tcg', '-cpu', $cpu, '-smp', $case.Cores.ToString(), '-m', '16M', '-drive', "file=$image,format=raw,if=floppy", '-boot', 'a', '-display', 'none', '-serial', 'none', '-monitor', 'none', '-no-reboot', '-no-shutdown', '-global', 'isa-debugcon.iobase=0xe9', '-debugcon', "file:$log")
		$argumentLine = ($arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
		$process = Start-Process -FilePath $qemu -ArgumentList $argumentLine -PassThru -WindowStyle Hidden
		$deadline = (Get-Date).AddSeconds(30)
		$result = ''
		do {
			Start-Sleep -Milliseconds 100
			if (Test-Path -LiteralPath $log) { $result = Get-Content -LiteralPath $log -Raw }
			if ($result -match 'PASS|FAIL|D' -or $process.HasExited) { break }
		} while ((Get-Date) -lt $deadline)
		if ($result -ne $case.Expected) { throw "Probe $($case.Name) expected '$($case.Expected)', got '$result'." }
		Stop-Process -Id $process.Id -Force
		$process.WaitForExit()
		$process = $null
		Write-Host "Probe $($case.Name): $result"
	}
}
finally {
	if ($process -and !$process.HasExited) {
		Stop-Process -Id $process.Id -Force
		$process.WaitForExit()
	}
	foreach ($file in @($boot, $secondary, $modifiedTrampoline, $setup, $image, $log)) {
		if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
	}
	Remove-Item -LiteralPath $directory -Force
}
