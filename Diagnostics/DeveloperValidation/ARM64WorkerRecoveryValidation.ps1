param(
	[string]$OutputRoot = ''
)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'This validation requires Windows and Get-CimInstance.' }
if ([Environment]::ProcessorCount -lt 2) { throw 'This validation requires at least two available processors.' }
if ([string]::IsNullOrWhiteSpace($OutputRoot)) { throw 'Specify -OutputRoot for isolated build and runtime files.' }

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$output = [System.IO.Path]::GetFullPath($OutputRoot)
$bin = Join-Path $output 'bin'
$intermediate = Join-Path $output 'obj'
$runtime = Join-Path $output 'runtime'
New-Item -ItemType Directory -Force -Path $runtime | Out-Null
$properties = @("-p:MosaOutputPath=$bin", "-p:MosaIntermediateRoot=$intermediate", "-p:OutDir=$bin\")
$projects = @(
	'Source\Mosa.UnitTests.BareMetal.ARM64\Mosa.UnitTests.BareMetal.ARM64.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.ARM64\Mosa.Plug.Korlib.ARM64.csproj',
	'Source\Mosa.Utility.UnitTests\Mosa.Utility.UnitTests.csproj'
)

foreach ($project in $projects) {
	& dotnet build (Join-Path $root $project) @properties -m:2 --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$runner = Join-Path $bin 'Mosa.Utility.UnitTests.dll'
$settings = @('-s', "DefaultFolder=$runtime", '-s', "TemporaryFolder=$runtime", '-s', "Image.Folder=$runtime")
$baseline = & dotnet $runner -arm64 -oMax -check -threads 4 -test-workers 2 @settings 2>&1 | Out-String
if ($LASTEXITCODE -ne 0 -or $baseline -notmatch 'Passed:\s+(\d+)' -or $baseline -notmatch 'Failures:\s+0\b' -or $baseline -notmatch 'Incomplete:\s+0\b') {
	Write-Host $baseline
	throw 'ARM64 baseline run failed.'
}

$passed = [int]([regex]::Match($baseline, 'Passed:\s+(\d+)').Groups[1].Value)
if ($passed -lt 10000) { throw "Baseline ran unexpectedly few tests: $passed" }
Write-Host "Baseline: $passed tests passed."

$log = Join-Path $runtime 'arm64-recovery.log'
$errors = Join-Path $runtime 'arm64-recovery-error.log'
$arguments = @("`"$runner`"", '-arm64', '-oMax', '-check', '-threads', '4', '-test-workers', '2', '-diag', '-s', "`"DefaultFolder=$runtime`"", '-s', "`"TemporaryFolder=$runtime`"", '-s', "`"Image.Folder=$runtime`"")
$process = Start-Process -FilePath (Get-Command dotnet).Source -ArgumentList $arguments -PassThru -RedirectStandardOutput $log -RedirectStandardError $errors
$processHandle = $process.Handle
try {
	$deadline = [DateTime]::UtcNow.AddMinutes(3)
	$injected = $false
	while ([DateTime]::UtcNow -lt $deadline) {
		Start-Sleep -Milliseconds 100
		$process.Refresh()
		if ($process.HasExited) { throw 'Recovery run exited before fault injection.' }

		$text = Get-Content -LiteralPath $log -Raw
		if ([string]::IsNullOrEmpty($text)) { continue }
		$progress = [regex]::Matches($text, '\[Unit Tests\] Count: (\d+)')
		$count = if ($progress.Count -gt 0) { [int]$progress[$progress.Count - 1].Groups[1].Value } else { 0 }
		if ($count -lt 2000) { continue }

		$supervisors = @(Get-CimInstance Win32_Process -Filter "ParentProcessId = $($process.Id)" | Where-Object { $_.CommandLine -like '*--qemu-supervisor*' })
		$qemus = @(foreach ($supervisor in $supervisors) { Get-CimInstance Win32_Process -Filter "ParentProcessId = $($supervisor.ProcessId)" | Where-Object { $_.Name -eq 'qemu-system-aarch64.exe' } })
		if ($qemus.Count -ne 2) { continue }
		if (@($qemus | Where-Object { $_.CommandLine -notmatch ' -snapshot(?:\s|$)' }).Count -ne 0) { throw 'Workers did not use snapshot disks.' }

		Stop-Process -Id $qemus[0].ProcessId -Force
		$injected = $true
		break
	}

	if (!$injected) { throw 'Could not identify two active ARM64 QEMU workers before the deadline.' }
	if (!$process.WaitForExit(180000)) { throw 'ARM64 recovery run did not finish in time.' }
	$text = Get-Content -LiteralPath $log -Raw
	if ($process.ExitCode -ne 0 -or $text -notmatch 'Re-starting engine' -or $text -notmatch "Passed:\s+$passed\b" -or $text -notmatch 'Failures:\s+0\b' -or $text -notmatch 'Incomplete:\s+0\b') {
		Write-Host $text
		throw 'ARM64 worker crash recovery failed.'
	}

	Write-Host "A terminated ARM64 worker restarted and all $passed tests completed."
}
finally {
	$process.Refresh()
	if (!$process.HasExited) { Stop-Process -Id $process.Id -Force; $process.WaitForExit() }
}
