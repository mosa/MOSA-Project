# Windows integration checks for parallel x86 unit-test workers.
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'This validation requires Windows and Get-CimInstance.' }
if ([Environment]::ProcessorCount -lt 2) { throw 'This validation requires at least two available processors.' }

$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
foreach ($project in @('Source\Mosa.Utility.UnitTests\Mosa.Utility.UnitTests.csproj', 'Source\Mosa.UnitTests.BareMetal.x86\Mosa.UnitTests.BareMetal.x86.csproj', 'Source\Mosa.Plug.Korlib.x86\Mosa.Plug.Korlib.x86.csproj', 'Tests\Test-Harness-Tools\DeveloperValidation\DirectIRValidation\DirectIRValidation.csproj')) {
	& dotnet build (Join-Path $root $project) --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$runtime = Join-Path ([System.IO.Path]::GetTempPath()) ('mosa-parallel-validation-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runtime | Out-Null
$runner = Join-Path $root 'bin\Mosa.Utility.UnitTests.dll'
$stage = Join-Path $PSScriptRoot 'DirectIRValidation\bin\Debug\net10.0\DirectIRValidation.dll'
$settings = @('-s', "DefaultFolder=$runtime", '-s', "TemporaryFolder=$runtime", '-s', "Image.Folder=$runtime")
$process = $null
$watched = @()
try {
	$counts = @()
	foreach ($workers in 1, 2) {
		$output = & dotnet $runner -x86 -o0 -check -filter ComparisonTests -test-workers $workers @settings 2>&1 | Out-String
		if ($LASTEXITCODE -ne 0 -or $output -notmatch 'Passed:\s+(\d+)' -or $output -notmatch 'Failures:\s+0' -or $output -notmatch 'Incomplete:\s+0') { Write-Host $output; throw "Run with $workers workers failed." }
		$passed = [int]([regex]::Match($output, 'Passed:\s+(\d+)').Groups[1].Value)
		$counts += $passed
		if ($workers -eq 2) {
			foreach ($worker in 1, 2) {
				$match = [regex]::Match($output, "\[Worker $worker\] Completed:\s+(\d+)")
				if (!$match.Success -or [int]$match.Groups[1].Value -eq 0) { Write-Host $output; throw "Worker $worker completed no tests." }
				foreach ($message in @('Virtual machine launched', 'Engine connected!', 'Engine ready!')) {
					if ($output -notmatch "\[Worker $worker\] $([regex]::Escape($message))") { Write-Host $output; throw "Worker $worker did not report '$message' with its label." }
				}
			}
		}
		Write-Host "$workers worker(s): $passed tests passed."
	}
	if ($counts[0] -ne $counts[1]) { throw 'Worker counts produced different test totals.' }

	$output = & dotnet $runner -x86 -o0 -check -filter CallOrderTests.CallOrderI4I4_2 -test-workers 2 -fail-fast -ir-stage $stage Mosa.Tests.DirectIRValidation.ReplaceAddWithSubtract @settings 2>&1 | Out-String
	if ($LASTEXITCODE -eq 0 -or $output -notmatch 'FAILED: CallOrderTests::CallOrderI4I4_2' -or $output -notmatch 'Failures:\s+1') { Write-Host $output; throw 'Parallel fail-fast validation failed.' }
	Write-Host 'Parallel fail-fast detected the injected mismatch.'

	$output = & dotnet $runner -x86 -o0 -check -filter CallOrderTests.CallOrderI4I4_2 -test-workers 2 -maxerrors 1 -ir-stage $stage Mosa.Tests.DirectIRValidation.ReplaceAddWithSubtract @settings 2>&1 | Out-String
	if ($LASTEXITCODE -eq 0 -or $output -notmatch 'Failures:\s+1' -or $output -notmatch 'unit tests aborted') { Write-Host $output; throw 'Parallel error-limit validation failed.' }
	Write-Host 'The global error limit stopped the parallel run.'

	$log = Join-Path $runtime 'recovery.log'
	$errors = Join-Path $runtime 'recovery-error.log'
	$arguments = @("`"$runner`"", '-x86', '-o0', '-check', '-filter', 'ComparisonTests', '-test-workers', '2', '-diag', '-s', "`"DefaultFolder=$runtime`"", '-s', "`"TemporaryFolder=$runtime`"", '-s', "`"Image.Folder=$runtime`"")
	$process = Start-Process -FilePath (Get-Command dotnet).Source -ArgumentList $arguments -PassThru -RedirectStandardOutput $log -RedirectStandardError $errors
	$processHandle = $process.Handle
	$deadline = [DateTime]::UtcNow.AddMinutes(2)
	$qemus = @()
	while ([DateTime]::UtcNow -lt $deadline) {
		Start-Sleep -Milliseconds 50
		$process.Refresh()
		$text = Get-Content -LiteralPath $log -Raw -ErrorAction SilentlyContinue
		if ($process.HasExited) { throw 'Recovery run exited before fault injection.' }
		if ($text -and ([regex]::Matches($text, 'Engine ready!').Count -ge 2) -and $text.Contains('[Unit Tests] Count:')) {
			$supervisors = @(Get-CimInstance Win32_Process -Filter "ParentProcessId = $($process.Id)" | Where-Object { $_.CommandLine -like '*--qemu-supervisor*' })
			$qemus = @(foreach ($supervisor in $supervisors) { Get-CimInstance Win32_Process -Filter "ParentProcessId = $($supervisor.ProcessId)" | Where-Object { $_.Name -eq 'qemu-system-i386.exe' } })
			if ($qemus.Count -eq 2) { break }
		}
	}
	if ($qemus.Count -ne 2) { throw 'Could not identify two running QEMU workers.' }
	if (@($qemus | Where-Object { $_.CommandLine -notmatch ' -snapshot(?:\s|$)' }).Count -ne 0) { throw 'Workers did not use snapshot disks.' }
	Stop-Process -Id $qemus[0].ProcessId -Force
	if (!$process.WaitForExit(180000)) { throw 'Recovery run did not finish in time.' }
	$text = Get-Content -LiteralPath $log -Raw
	if ($process.ExitCode -ne 0 -or $text -notmatch 'Re-starting engine' -or $text -notmatch 'Failures:\s+0' -or $text -notmatch 'Incomplete:\s+0' -or $text -notmatch "Passed:\s+$($counts[0])\b") { Write-Host $text; throw 'Worker crash recovery failed.' }
	Write-Host 'A crashed worker restarted and all tests completed.'

	$process = Start-Process -FilePath (Get-Command dotnet).Source -ArgumentList $arguments -PassThru -RedirectStandardOutput (Join-Path $runtime 'cleanup.log') -RedirectStandardError (Join-Path $runtime 'cleanup-error.log')
	$deadline = [DateTime]::UtcNow.AddMinutes(2)
	$qemus = @()
	while ([DateTime]::UtcNow -lt $deadline) {
		Start-Sleep -Milliseconds 100
		$process.Refresh()
		if ($process.HasExited) { throw 'Cleanup run exited before QEMU workers were found.' }
		$supervisors = @(Get-CimInstance Win32_Process -Filter "ParentProcessId = $($process.Id)" | Where-Object { $_.CommandLine -like '*--qemu-supervisor*' })
		$qemus = @(foreach ($supervisor in $supervisors) { Get-CimInstance Win32_Process -Filter "ParentProcessId = $($supervisor.ProcessId)" | Where-Object { $_.Name -eq 'qemu-system-i386.exe' } })
		if ($supervisors.Count -eq 2 -and $qemus.Count -eq 2) { break }
	}
	if ($qemus.Count -ne 2) { throw 'Could not identify workers for cleanup validation.' }
	$watched = @(foreach ($child in @($supervisors) + @($qemus)) { $p = Get-Process -Id $child.ProcessId; $h = $p.Handle; $p })
	Stop-Process -Id $process.Id -Force
	foreach ($child in $watched) {
		if (!$child.WaitForExit(15000)) { throw "Child process $($child.Id) survived runner termination." }
	}
	Write-Host 'All QEMU workers and supervisors exited after runner termination.'
}
finally {
	if ($process) {
		$process.Refresh()
		if (!$process.HasExited) { Stop-Process -Id $process.Id -Force; $process.WaitForExit() }
	}
	foreach ($child in $watched) {
		if (!$child.HasExited) { Stop-Process -Id $child.Id -Force; $child.WaitForExit() }
	}
	Remove-Item -LiteralPath $runtime -Recurse -Force
}
