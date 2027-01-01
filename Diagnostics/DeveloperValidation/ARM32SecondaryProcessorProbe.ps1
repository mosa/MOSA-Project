param(
	[ValidateRange(0, 9)][int]$Optimization = 0,
	[Parameter(Mandatory = $true)][string]$OutputRoot,
	[ValidateRange(30, 600)][int]$Timeout = 120
)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'This validation requires Windows and the bundled QEMU.' }
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$output = [IO.Path]::GetFullPath($OutputRoot)
$bin = Join-Path $output 'bin'
$obj = Join-Path $output 'obj'
$runtime = Join-Path $output 'runtime'
New-Item -ItemType Directory -Force $bin, $runtime | Out-Null
$env:TEMP = $runtime
$env:TMP = $runtime
$projects = @(
	'Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj',
	'Source\Mosa.BareMetal.Nova.ARM32\Mosa.BareMetal.Nova.ARM32.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.ARM32\Mosa.Plug.Korlib.ARM32.csproj'
)
foreach ($project in $projects) {
	& dotnet build $project --nologo -v quiet -m:2 "-p:MosaOutputPath=$bin" "-p:MosaIntermediateRoot=$obj"
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$qemu = Join-Path $root 'Tools\qemu\qemu-system-arm.exe'
$launcher = Join-Path $bin 'Mosa.Tool.Launcher.Console.dll'
$app = Join-Path $bin 'Mosa.BareMetal.Nova.ARM32.dll'
foreach ($enabled in @(0, 1)) {
	$id = [Guid]::NewGuid().ToString('N')
	$kernel = Join-Path $runtime "arm32-smp-$id.bin"
	$serial = Join-Path $runtime "arm32-smp-$id.log"
	$options = "serialdebug,ui=gui,experimental-arm32-desktop=1,secondary-processors=$enabled"
	& dotnet $launcher $app -path $bin -arm32 "-o$Optimization" -check -autolaunch-off -bin `
		-bootoptions $options -o $kernel -s "DefaultFolder=$runtime" -s "TemporaryFolder=$runtime" -s "Image.Folder=$runtime"
	if ($LASTEXITCODE -ne 0 -or !(Test-Path $kernel)) { throw "ARM32 probe compilation failed: secondary-processors=$enabled." }

	$arguments = @('-M', 'raspi2b', '-cpu', 'cortex-a7', '-kernel', "`"$kernel`"", '-display', 'none', '-serial', "`"file:$serial`"")
	$process = Start-Process -FilePath $qemu -ArgumentList $arguments -PassThru
	try {
		$deadline = [DateTime]::UtcNow.AddSeconds($Timeout)
		$expected = if ($enabled) { 'M1 I smp processors\.online arch=arm32 count=4' } else { 'M1 I smp startup\.disabled arch=arm32' }
		$text = ''
		while ([DateTime]::UtcNow -lt $deadline) {
			$process.Refresh()
			if ($process.HasExited) { throw "QEMU exited during ARM32 secondary processor probe: $text" }
			if (Test-Path $serial) { $text = Get-Content -LiteralPath $serial -Raw }
			if ($text -match '##KILL##|\*\*\*Fatal\*\*\*|\*\*\* HAL Abort \*\*\*|M1 E smp') { throw "ARM32 secondary processor probe failed: $text" }
			if ($text -match 'M1 D boot entrypoint\.complete') { break }
			Start-Sleep -Milliseconds 200
		}
		if ($text -notmatch 'M1 D boot entrypoint\.complete' -or $text -notmatch $expected) { throw "ARM32 secondary processor probe did not reach the expected boot state (secondary-processors=$enabled): $text" }
		if (!$enabled -and $text -match 'M1 I smp processors\.online arch=arm32') { throw 'Disabled ARM32 secondary processors unexpectedly started.' }
		Write-Host "ARM32 secondary processor probe passed: secondary-processors=$enabled."
	} finally {
		$process.Refresh()
		if (!$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
	}
}
