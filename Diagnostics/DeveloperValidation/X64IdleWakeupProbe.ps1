# Measures unpinned create-to-running latency on an idle x64 AP in QEMU UEFI.
param(
	[ValidateRange(0, 9)][int]$Optimization = 2,
	[switch]$AllowSlowEmulation,
	[switch]$Soak,
	[string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$output = if ($OutputRoot) { [IO.Path]::GetFullPath($OutputRoot) } else { Join-Path ([IO.Path]::GetTempPath()) ('mosa-wakeup-' + [guid]::NewGuid().ToString('N')) }
$bin = Join-Path $output 'bin'
$obj = Join-Path $output 'obj'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
Write-Host "Isolated test output: $output"
foreach ($project in @('Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj', 'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj', 'Source\Mosa.Plug.Korlib.x64\Mosa.Plug.Korlib.x64.csproj', 'Source\Mosa.BareMetal.TestWorld.x64\Mosa.BareMetal.TestWorld.x64.csproj')) {
	& dotnet build (Join-Path $root $project) --nologo -v quiet "-p:OutputPath=$bin" "-p:MosaIntermediateRoot=$obj"
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}
$launcher = Join-Path $bin 'Mosa.Tool.Launcher.Console.dll'
$app = Join-Path $bin 'Mosa.BareMetal.TestWorld.x64.dll'
$qemu = Join-Path $root 'Tools\qemu\qemu-system-x86_64.exe'
$firmware = Join-Path $root 'Tools\qemu\share\edk2-x86_64-code.fd'
$image = Join-Path $output 'wakeup.img'
$bootOptions = if ($Soak) { 'x64-wakeup-test=1,x64-wakeup-soak=1' } else { 'x64-wakeup-test=1' }
$rounds = if ($Soak) { 32768 } else { 32 }
$processorCounts = if ($Soak) { @(4) } else { @(2, 4, 8) }
$result = & dotnet $launcher $app -x64 -uefi -img "-o$Optimization" -scanner -check -cores 4 -memory 512 -bootoptions $bootOptions -s 'Launcher.Launch=false' -s "Image.ImageFile=$image" -s "DefaultFolder=$output" -s "TemporaryFolder=$output" -s "Image.Folder=$output" 2>&1 | Out-String
if ($LASTEXITCODE -ne 0 -or !(Test-Path $image)) { Write-Host $result; throw 'Image build failed.' }
foreach ($cores in $processorCounts) {
	$serial = Join-Path $output "wakeup-$cores.serial.log"
	$arguments = @('-machine q35', '-cpu Haswell-v1', '-m 512', "-smp $cores", '-no-reboot', '-display none', '-monitor none', "-serial file:`"$serial`"", "-drive if=pflash,format=raw,readonly=on,file=`"$firmware`"", "-drive format=raw,file=`"$image`"") -join ' '
	$elapsedBoot = [Diagnostics.Stopwatch]::StartNew()
	$process = Start-Process -FilePath $qemu -ArgumentList $arguments -PassThru -NoNewWindow
	try {
		$timeoutSeconds = if ($Soak) { 300 } else { 90 }
		$deadline = [DateTime]::UtcNow.AddSeconds($timeoutSeconds)
		$log = ''
		while ([DateTime]::UtcNow -lt $deadline -and !$process.HasExited) {
			if (Test-Path $serial) {
				$stream = [IO.File]::Open($serial, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
				try { $reader = New-Object IO.StreamReader($stream); $log = $reader.ReadToEnd() } finally { $stream.Dispose() }
				if ($log.Contains('##PASS##') -or $log.Contains('##KILL##')) { break }
			}
			Start-Sleep -Milliseconds 250
		}
		if (!$log.Contains('##PASS##') -or $log -notmatch 'wakeup\.busy=0' -or $log -notmatch 'wakeup\.halted_tlb=1') {
			throw "Wakeup probe failed with $cores cores. Serial output:`n$log"
		}
		for ($slot = 1; $slot -lt $cores; $slot++) {
			if ($log -notmatch "wakeup\.slot_verified=$slot\b") { throw "Wakeup was not verified for slot $slot with $cores cores." }
			$counts = [regex]::Match($log, "(?m)^wakeup\.slot slot=$slot rounds=$rounds ipi_rounds=(\d+) no_ipi_rounds=(\d+) sent=(\d+) received=(\d+) busy=0\r?$")
			if (!$counts.Success -or [int]$counts.Groups[1].Value -lt 1 -or
				([int]$counts.Groups[1].Value + [int]$counts.Groups[2].Value) -ne $rounds -or
				[int]$counts.Groups[3].Value -lt [int]$counts.Groups[1].Value -or
				[int]$counts.Groups[3].Value -ne [int]$counts.Groups[4].Value) {
				throw "Missing or inconsistent wakeup IPI counts for slot $slot with $cores cores. Serial output:`n$log"
			}
		}
		Write-Host "Wakeup run completed $rounds rounds per AP in $($elapsedBoot.Elapsed.TotalSeconds) seconds including boot."
		$elapsedMatch = [regex]::Match($log, 'wakeup\.elapsed_ticks=(\d+)')
		$allocationMatch = [regex]::Match($log, 'wakeup\.stack_allocation_ticks=(\d+)')
		$frequencyMatch = [regex]::Match($log, 'wakeup\.frequency=(\d+)')
		if (!$elapsedMatch.Success -or !$allocationMatch.Success -or !$frequencyMatch.Success) { throw "Missing timing for $cores cores." }
		$elapsed = [uint64]$elapsedMatch.Groups[1].Value
		$allocation = [uint64]$allocationMatch.Groups[1].Value
		$frequency = [uint64]$frequencyMatch.Groups[1].Value
		if ($frequency -eq 0) { throw 'Invalid counter frequency.' }
		$milliseconds = 1000.0 * $elapsed / $frequency
		$allocationMilliseconds = 1000.0 * $allocation / $frequency
		Write-Host "Wakeup functionality passed with $cores cores; create-to-running latency: $milliseconds ms."
		Write-Host "Separate eight-page stack allocation comparison: $allocationMilliseconds ms."
		if ($elapsed * 1000 -ge $frequency) {
			if (!$AllowSlowEmulation) { throw "Create-to-running latency exceeded 1 ms with $cores cores." }
			Write-Warning 'The original 1 ms target was not met; slow-emulation reporting was explicitly enabled.'
		}
		Write-Host (($log -split "`n") | Where-Object { $_ -match 'wakeup\.' } | Out-String)
	} finally {
		if (!$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
	}
}
