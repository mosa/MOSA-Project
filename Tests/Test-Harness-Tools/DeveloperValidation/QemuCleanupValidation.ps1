# Windows integration check for the unit test runner's QEMU lifetime.
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'This validation requires Windows and Get-CimInstance.' }

$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
foreach ($name in @('Mosa.Utility.UnitTests', 'Mosa.UnitTests.BareMetal.x86', 'Mosa.Plug.Korlib.x86')) {
	$project = Join-Path $root "Source\$name\$name.csproj"
	& dotnet build $project --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $name" }
}

$runtime = Join-Path ([System.IO.Path]::GetTempPath()) ('mosa-qemu-cleanup-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runtime | Out-Null
$runner = $null
$vm = $null
$qemuProcess = $null
$supervisorProcess = $null
try {
	$assembly = Join-Path $root 'bin\Mosa.Utility.UnitTests.dll'
	$arguments = @("`"$assembly`"", '-x86', '-o0', '-check', '-s', "`"DefaultFolder=$runtime`"", '-s', "`"TemporaryFolder=$runtime`"", '-s', "`"Image.Folder=$runtime`"")
	$runner = Start-Process -FilePath (Get-Command dotnet).Source -ArgumentList $arguments -PassThru -RedirectStandardOutput (Join-Path $runtime 'runner.log') -RedirectStandardError (Join-Path $runtime 'error.log')

	$deadline = [DateTime]::UtcNow.AddMinutes(2)
	while ([DateTime]::UtcNow -lt $deadline -and !$vm) {
		Start-Sleep -Milliseconds 100
		$runner.Refresh()
		$vm = Get-CimInstance Win32_Process -Filter "Name = 'qemu-system-i386.exe'" | Where-Object { $_.CommandLine -and $_.CommandLine.Contains($runtime) } | Select-Object -First 1
		if ($runner.HasExited -and !$vm) { throw 'Runner exited before QEMU launched.' }
	}
	if (!$vm) { throw 'QEMU did not launch.' }

	$qemuProcess = Get-Process -Id $vm.ProcessId
	$supervisor = Get-CimInstance Win32_Process -Filter "ProcessId = $($vm.ParentProcessId)"
	if (!$supervisor -or $supervisor.ParentProcessId -ne $runner.Id) { throw 'QEMU was not launched by the runner supervisor.' }
	$supervisorProcess = Get-Process -Id $supervisor.ProcessId

	Stop-Process -Id $runner.Id -Force
	if (!$qemuProcess.WaitForExit(15000)) { throw 'QEMU survived runner termination.' }
	if (!$supervisorProcess.WaitForExit(15000)) { throw 'The supervisor survived runner termination.' }
	Write-Host 'QEMU and its supervisor exited after forced runner termination.'
}
catch {
	Get-Content -LiteralPath (Join-Path $runtime 'runner.log'), (Join-Path $runtime 'error.log') -ErrorAction SilentlyContinue | Write-Host
	throw
}
finally {
	if ($runner) {
		$runner.Refresh()
		if (!$runner.HasExited) { Stop-Process -Id $runner.Id -Force; $runner.WaitForExit() }
	}
	if ($qemuProcess -and !$qemuProcess.HasExited) { Stop-Process -Id $qemuProcess.Id -Force; $qemuProcess.WaitForExit() }
	if ($supervisorProcess -and !$supervisorProcess.HasExited) { Stop-Process -Id $supervisorProcess.Id -Force; $supervisorProcess.WaitForExit() }
	Remove-Item -LiteralPath $runtime -Recurse -Force
}
