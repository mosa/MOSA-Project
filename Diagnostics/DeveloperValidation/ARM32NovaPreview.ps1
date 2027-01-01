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

$kernel = Join-Path $runtime 'nova-arm32.bin'
$serial = Join-Path $runtime 'serial.log'
$screen = Join-Path $runtime 'screen.ppm'
$qemu = Join-Path $root 'Tools\qemu\qemu-system-arm.exe'
& dotnet (Join-Path $bin 'Mosa.Tool.Launcher.Console.dll') (Join-Path $bin 'Mosa.BareMetal.Nova.ARM32.dll') `
	-path $bin -arm32 "-o$Optimization" -check -autolaunch-off -bin `
	-bootoptions 'serialdebug,ui=gui,experimental-arm32-desktop=1,secondary-processors=0' -o $kernel `
	-s "DefaultFolder=$runtime" -s "TemporaryFolder=$runtime" -s "Image.Folder=$runtime"
if ($LASTEXITCODE -ne 0 -or !(Test-Path $kernel)) { throw 'ARM32 Nova compilation failed.' }

$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
$listener.Start()
$port = $listener.LocalEndpoint.Port
$listener.Stop()
if (Test-Path $serial) { Remove-Item -LiteralPath $serial }
if (Test-Path $screen) { Remove-Item -LiteralPath $screen }
$arguments = @('-M', 'raspi2b', '-cpu', 'cortex-a7', '-kernel', "`"$kernel`"", '-display', 'none',
	'-serial', "`"file:$serial`"", '-qmp', "tcp:127.0.0.1:$port,server=on,wait=off")
$process = Start-Process -FilePath $qemu -ArgumentList $arguments -PassThru
try {
	$deadline = [DateTime]::UtcNow.AddSeconds($Timeout)
	$text = ''
	while ([DateTime]::UtcNow -lt $deadline) {
		$process.Refresh()
		if ($process.HasExited) { throw 'QEMU exited before the desktop frame.' }
		if (Test-Path $serial) { $text = Get-Content -LiteralPath $serial -Raw }
		if ($text -match '##KILL##|\*\*\*Fatal\*\*\*|\*\*\* HAL Abort \*\*\*') { throw "Guest failed: $text" }
		if ($text -match 'M1 I nova desktop\.frame\.presented') { break }
		Start-Sleep -Milliseconds 200
	}
	if ($text -notmatch 'M1 I nova desktop\.frame\.presented' -or $text -notmatch 'M1 I framebuffer videocore\.ready arch=arm32') {
		throw "ARM32 Nova did not present a framebuffer: $text"
	}

	$client = [Net.Sockets.TcpClient]::new('127.0.0.1', $port)
	try {
		$client.ReceiveTimeout = 10000
		$stream = $client.GetStream()
		$reader = [IO.StreamReader]::new($stream)
		$writer = [IO.StreamWriter]::new($stream)
		$writer.AutoFlush = $true
		$hello = $reader.ReadLine() | ConvertFrom-Json
		if (!$hello.QMP) { throw 'Invalid QMP greeting.' }
		foreach ($request in @(@{ execute = 'qmp_capabilities' }, @{ execute = 'screendump'; arguments = @{ filename = $screen } })) {
			$writer.WriteLine(($request | ConvertTo-Json -Compress -Depth 4))
			do { $response = $reader.ReadLine() | ConvertFrom-Json } while ($response.event)
			if ($response.error) { throw "QMP error: $($response.error.desc)" }
		}
	} finally { $client.Close() }

	$bytes = [IO.File]::ReadAllBytes($screen)
	$header = [Text.Encoding]::ASCII.GetString($bytes, 0, [Math]::Min(128, $bytes.Length))
	$match = [regex]::Match($header, '^P6\s+(\d+)\s+(\d+)\s+255\s')
	if (!$match.Success) { throw 'Invalid framebuffer capture header.' }
	$width = [int]$match.Groups[1].Value
	$height = [int]$match.Groups[2].Value
	if ($width -ne 640 -or $height -ne 480 -or $bytes.Length -ne $match.Length + $width * $height * 3) {
		throw "Unexpected framebuffer dimensions or length: ${width}x${height}."
	}
	$colors = [Collections.Generic.HashSet[int]]::new()
	for ($pixel = 0; $pixel -lt $width * $height; $pixel += 31) {
		$offset = $match.Length + $pixel * 3
		[void]$colors.Add(($bytes[$offset] -shl 16) -bor ($bytes[$offset + 1] -shl 8) -bor $bytes[$offset + 2])
	}
	if ($colors.Count -lt 8) { throw "Framebuffer has too little color variation: $($colors.Count) colors." }
	Write-Host "ARM32 Nova preview passed: ${width}x${height}, $($colors.Count) sampled colors."
} finally {
	$process.Refresh()
	if (!$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
}
