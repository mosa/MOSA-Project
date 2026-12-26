param(
	[ValidateRange(0, 9)][int[]]$Optimization = @(0, 9),
	[ValidateRange(1, 100)][int]$Boots = 3,
	[string]$OutputRoot = '',
	[string]$QemuPath = '',
	[ValidateRange(1024, 65535)][int]$SerialPort = 11986
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
if ($Optimization.Count -eq 0 -or @($Optimization | Select-Object -Unique).Count -ne $Optimization.Count) {
	throw 'Select one or more distinct optimization levels.'
}
if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
	$OutputRoot = Join-Path $root 'artifacts\benchmarks'
}
$output = [System.IO.Path]::GetFullPath($OutputRoot)
$bin = Join-Path $output 'bin'
$intermediate = Join-Path $output 'obj'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$buildProperties = @("-p:MosaOutputPath=$bin", "-p:MosaIntermediateRoot=$intermediate")

foreach ($project in @('Mosa.BareMetal.TestWorld.x86', 'Mosa.Tool.Launcher.Console', 'Mosa.Plug.Korlib', 'Mosa.Plug.Korlib.x86')) {
	$path = Join-Path (Join-Path (Join-Path $root 'Source') $project) "$project.csproj"
	& dotnet build $path @buildProperties --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$names = @('fib(27)', 'sieve(500000)', 'matmul(64)', 'mandel(128,96,64)', 'crc32(65536,4)')
$records = [System.Collections.Generic.List[object]]::new()
foreach ($level in $Optimization) {
	for ($boot = 0; $boot -lt $Boots; $boot++) {
		$run = Join-Path $output "o$level-boot$boot"
		New-Item -ItemType Directory -Force -Path $run | Out-Null
		$log = Join-Path $run 'serial.log'
		$settings = @('-s', "TemporaryFolder=$run", '-s', "Image.Folder=$run", '-s', 'Emulator.Cores=1', '-s', "Emulator.Serial.Port=$SerialPort")
		if (![string]::IsNullOrWhiteSpace($QemuPath)) {
			$settings += @('-s', "AppLocation.QemuX86=$([System.IO.Path]::GetFullPath($QemuPath))")
		}
		& dotnet (Join-Path $bin 'Mosa.Tool.Launcher.Console.dll') (Join-Path $bin 'Mosa.BareMetal.TestWorld.x86.dll') "-o$level" -check -test -serial-output-all @settings | Tee-Object -FilePath $log | Out-Host
		if ($LASTEXITCODE -ne 0) { throw "Benchmark boot failed: o$level boot $boot (see $log)" }

		$frequency = 0.0
		$passed = $false
		$runRecords = @()
		foreach ($line in Get-Content $log) {
			if ($line -match 'M1 I bench clock hz=(\d+) mask=\d+$' -or $line -match 'BENCHMARKS,CLOCK,frequency=(\d+),') { $frequency = [double]$Matches[1] }
			if ($line -match '(M1 I bench completed result=pass|BENCHMARKS,PASS)$') { $passed = $true }
			if ($line -match 'M1 I bench sample name="([^"]+)" sample=(\d+) ops=(\d+) ticks=(\d+) checksum=(\d+)$' -or $line -match 'SAMPLE,"([^"]+)",(\d+),(\d+),(\d+),(\d+)$') {
				if ($frequency -le 0) { throw "Missing valid clock header in $log" }
				$operations = [int]$Matches[3]
				$ticks = [uint32]$Matches[4]
				if ($operations -le 0 -or $ticks -eq 0) { throw "Invalid sample in $log" }
				$runRecords += [pscustomobject]@{
					Optimization = $level; Boot = $boot; Benchmark = $Matches[1]; Sample = [int]$Matches[2]
					Operations = $operations; Ticks = $ticks; Checksum = [uint32]$Matches[5]; Frequency = $frequency
					MillisecondsPerOperation = $ticks * 1000.0 / ($frequency * $operations)
				}
			}
		}
		if (!$passed -or $runRecords.Count -ne 25) { throw "Incomplete benchmark output in $log" }
		foreach ($name in $names) {
			$selected = @($runRecords | Where-Object { $_.Benchmark -eq $name })
			if ($selected.Count -ne 5 -or (($selected.Sample | Sort-Object) -join ',') -ne '0,1,2,3,4') {
				throw "Incomplete samples for $name in $log"
			}
		}
		foreach ($record in $runRecords) { $records.Add($record) }
		$records | Export-Csv (Join-Path $output 'samples.csv') -NoTypeInformation
	}
}

$summary = foreach ($level in $Optimization) {
	foreach ($name in $names) {
		$baseline = $records | Where-Object { $_.Optimization -eq $Optimization[0] -and $_.Benchmark -eq $name } | Measure-Object MillisecondsPerOperation -Average
		$measure = $records | Where-Object { $_.Optimization -eq $level -and $_.Benchmark -eq $name } | Measure-Object MillisecondsPerOperation -Average -Minimum -Maximum
		[pscustomobject]@{
			Optimization = $level; Benchmark = $name; MeanMillisecondsPerOperation = $measure.Average
			MinimumMillisecondsPerOperation = $measure.Minimum; MaximumMillisecondsPerOperation = $measure.Maximum
			BaselineOptimization = $Optimization[0]; Speedup = $baseline.Average / $measure.Average
		}
	}
}
$summary | Export-Csv (Join-Path $output 'summary.csv') -NoTypeInformation
$summary | Format-Table -AutoSize
Write-Host "Validated benchmark results: $output"
