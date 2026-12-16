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
$stage = Join-Path $directory 'stage.bin'
$timer = Join-Path $directory 'timer.bin'
$image = Join-Path $directory 'probe.img'
$log = Join-Path $directory 'debug.log'
$process = $null
try {
	& $nasm -f bin (Join-Path $PSScriptRoot 'MultiBoot.asm') -o $boot
	if ($LASTEXITCODE -ne 0) { throw 'Multi-processor boot sector assembly failed.' }
	$bootBytes = [IO.File]::ReadAllBytes($boot)
	$trampolineBytes = [IO.File]::ReadAllBytes((Join-Path $root 'Source\Mosa.Kernel.BareMetal.x86\ApTrampoline.bin'))
	if ($bootBytes.Length -ne 512 -or $trampolineBytes.Length -ne 512 -or
		$bootBytes[510] -ne 0x55 -or $bootBytes[511] -ne 0xAA -or
		$trampolineBytes[83] -ne 0xBE -or $trampolineBytes[84] -ne 0x34 -or $trampolineBytes[85] -ne 0x12 -or $trampolineBytes[86] -ne 0xCD -or $trampolineBytes[87] -ne 0xAB) {
		throw 'Invalid multi-processor probe sectors or trampoline patch instruction.'
	}
	$cases = @(
		@{ Cores = 4; Deferred = $false; Expected = 'PASS' },
		@{ Cores = 3; Deferred = $false; Expected = 'MISSING' },
		@{ Cores = 1; Deferred = $false; Expected = 'FAIL' },
		@{ Cores = 4; Deferred = $true; Expected = 'PASS' },
		@{ Cores = 3; Deferred = $true; Expected = 'MISSING' },
		@{ Cores = 4; LateFirst = $true; Expected = 'PASS' },
		@{ Cores = 3; LateFirst = $true; Expected = 'MISSING' },
		@{ Cores = 1; LateFirst = $true; Expected = 'FAIL' },
		@{ Cores = 4; TestNmi = $true; Expected = 'PASS' },
		@{ Cores = 4; PicTimer = $true; Expected = 'PASS' },
		@{ Cores = 3; PicTimer = $true; Expected = 'MISSING' },
		@{ Cores = 4; PicTimer = $true; MaskTimer = $true; Expected = 'IRQ' },
		@{ Cores = 4; PicTimer = $true; MaskDuringStart = $true; Expected = 'IRQ' }
	)
	foreach ($case in $cases) {
		$defines = @()
		if ($case.Deferred) { $defines += '-DDEFER_ACK' }
		if ($case.LateFirst) { $defines += '-DLATE_FIRST' }
		if ($case.TestNmi) { $defines += '-DTEST_NMI' }
		if ($case.PicTimer) { $defines += '-DPIC_TIMER' }
		if ($case.MaskTimer) { $defines += '-DMASK_TIMER' }
		if ($case.MaskDuringStart) { $defines += '-DMASK_DURING_START' }
		& $nasm -f bin @defines (Join-Path $PSScriptRoot 'MultiStage.asm') -o $stage
		if ($LASTEXITCODE -ne 0) { throw 'Multi-processor stage assembly failed.' }
		$stageBytes = [IO.File]::ReadAllBytes($stage)
		if ($stageBytes.Length -ne 1024) { throw 'Invalid multi-processor stage size.' }
		& $nasm -f bin @defines (Join-Path $PSScriptRoot 'PicTimer.asm') -o $timer
		if ($LASTEXITCODE -ne 0) { throw 'PIC timer probe assembly failed.' }
		$timerBytes = [IO.File]::ReadAllBytes($timer)
		if ($timerBytes.Length -ne 512) { throw 'Invalid PIC timer probe size.' }
		$disk = New-Object byte[] 1474560
		[Array]::Copy($bootBytes, 0, $disk, 0, 512)
		[Array]::Copy($stageBytes, 0, $disk, 512, 1024)
		[Array]::Copy($trampolineBytes, 0, $disk, 1536, 512)
		[Array]::Copy($timerBytes, 0, $disk, 2048, 512)
		[IO.File]::WriteAllBytes($image, $disk)
		if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log -Force }
		$arguments = @('-machine', 'pc,accel=tcg', '-cpu', 'qemu32', '-smp', $case.Cores.ToString(), '-m', '16M', '-drive', "file=$image,format=raw,if=floppy", '-boot', 'a', '-display', 'none', '-serial', 'none', '-monitor', 'none', '-no-reboot', '-no-shutdown', '-global', 'isa-debugcon.iobase=0xe9', '-debugcon', "file:$log")
		$argumentLine = ($arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
		$process = Start-Process -FilePath $qemu -ArgumentList $argumentLine -PassThru -WindowStyle Hidden
		$deadline = (Get-Date).AddSeconds(30)
		$result = ''
		do {
			Start-Sleep -Milliseconds 100
			if (Test-Path -LiteralPath $log) { $result = Get-Content -LiteralPath $log -Raw }
			if ($result -match 'PASS|FAIL|MISSING|IRQ|D' -or $process.HasExited) { break }
		} while ((Get-Date) -lt $deadline)
		if ($result -ne $case.Expected) { throw "Probe with $($case.Cores) CPUs, deferred $($case.Deferred), late $($case.LateFirst), PIC $($case.PicTimer), masked $($case.MaskTimer), masked during start $($case.MaskDuringStart) expected '$($case.Expected)', got '$result'." }
		Stop-Process -Id $process.Id -Force
		$process.WaitForExit()
		$process = $null
		Write-Host "Multi-processor probe: CPUs=$($case.Cores), deferred=$($case.Deferred), late=$($case.LateFirst), NMI=$($case.TestNmi), PIC=$($case.PicTimer), masked=$($case.MaskTimer), masked during start=$($case.MaskDuringStart): $result"
	}
}
finally {
	if ($process -and !$process.HasExited) {
		Stop-Process -Id $process.Id -Force
		$process.WaitForExit()
	}
	foreach ($file in @($boot, $stage, $timer, $image, $log)) {
		if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
	}
	Remove-Item -LiteralPath $directory -Force
}
