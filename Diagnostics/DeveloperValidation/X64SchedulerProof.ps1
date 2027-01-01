param(
	[ValidateRange(0, 9)][int]$Optimization = 2,
	[string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$output = if ($OutputRoot) { [IO.Path]::GetFullPath($OutputRoot) } else { Join-Path ([IO.Path]::GetTempPath()) ('mosa-x64-scheduler-proof-' + [guid]::NewGuid().ToString('N')) }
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

function Build-Image([string]$name, [string]$options) {
	$image = Join-Path $output "$name.img"
	$result = & dotnet $launcher $app -x64 -uefi -img "-o$Optimization" -scanner -check -cores 4 -memory 512 -bootoptions $options -s 'Launcher.Launch=false' -s "Image.ImageFile=$image" -s "DefaultFolder=$output" -s "TemporaryFolder=$output" -s "Image.Folder=$output" 2>&1 | Out-String
	if ($LASTEXITCODE -ne 0 -or !(Test-Path $image)) { Write-Host $result; throw "Image build failed: $name" }
	return $image
}

function Invoke-Probe([string]$name, [string]$image, [int]$cores) {
	$serial = Join-Path $output "$name.serial.log"
	if (Test-Path $serial) { Remove-Item -LiteralPath $serial }
	$arguments = @('-machine q35', '-cpu Haswell-v1', '-m 512', "-smp $cores", '-no-reboot', '-display none', '-monitor none', "-serial file:`"$serial`"", "-drive if=pflash,format=raw,readonly=on,file=`"$firmware`"", "-drive format=raw,file=`"$image`"", '-snapshot') -join ' '
	$process = Start-Process -FilePath $qemu -ArgumentList $arguments -PassThru -NoNewWindow
	try {
		$deadline = [DateTime]::UtcNow.AddSeconds(120)
		$log = ''
		while ([DateTime]::UtcNow -lt $deadline -and !$process.HasExited) {
			if (Test-Path $serial) {
				$stream = [IO.File]::Open($serial, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
				try { $reader = New-Object IO.StreamReader($stream); $log = $reader.ReadToEnd() } finally { $stream.Dispose() }
				if ($log.Contains('##PASS##') -or $log.Contains('##KILL##') -or $log.Contains('##FAIL##')) { break }
			}
			Start-Sleep -Milliseconds 250
		}
		if (!$log.Contains('##PASS##')) { throw "Probe failed: $name. Serial output:`n$log" }
		return $log
	} finally {
		if (!$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
	}
}

$lockImage = Build-Image 'lock' 'scheduler-lock-stress-test=1'
foreach ($cores in 2, 4, 8) {
	$log = Invoke-Probe "lock-$cores" $lockImage $cores
	$expected = $cores * 10000
	if (!$log.Contains("scheduler.lock_stress passed slots=$cores count=$expected overlaps=0")) { throw "Incorrect lock stress counts for $cores cores." }
	if (!$log.Contains('x64.alias_audit passed')) { throw "Missing x64 alias audit with $cores cores." }
	if (!$log.Contains('x64.alias_snapshot passed')) { throw "Missing x64 live alias snapshot with $cores cores." }
	if (!$log.Contains('page_frame.reservation_accounting passed')) { throw "Missing x64 frame reservation accounting with $cores cores." }
	if (!$log.Contains('gc.heap_growth passed')) { throw "Missing x64 managed heap growth with $cores cores." }
	for ($slot = 0; $slot -lt $cores; $slot++) {
		if (!$log.Contains("tlb.unmap_confirmed round=1 slot=$slot")) { throw "Missing x64 unmap confirmation for slot $slot with $cores cores." }
		if (!$log.Contains("tlb.protect_confirmed slot=$slot")) { throw "Missing x64 protection confirmation for slot $slot with $cores cores." }
	}
	Write-Host "x64 lock stress passed with $cores cores; see lock-$cores.serial.log."
}

$placementImage = Build-Image 'placement' 'scheduler-placement-test=1'
$log = Invoke-Probe 'placement-4' $placementImage 4
for ($slot = 0; $slot -lt 4; $slot++) {
	if ($log -notmatch "(?m)^scheduler\.placement\.slot slot=$slot core=\d+ baseline=\d+ workers=2\r?$" -or
		$log -notmatch "(?m)^scheduler\.placement\.progress thread=\d+ slot=$slot iterations=[1-9]\d*\r?$") {
		throw "Missing placement or execution evidence for slot $slot. Serial output:`n$log"
	}
}
Write-Host 'x64 four-core least-loaded placement and worker progress passed; see placement-4.serial.log.'
