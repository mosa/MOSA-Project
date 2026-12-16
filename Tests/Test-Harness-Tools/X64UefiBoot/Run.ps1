param(
	[ValidateRange(0, 9)]
	[int] $Optimization = 0,
	[ValidateRange(10, 300)]
	[int] $TimeoutSeconds = 60
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$qemu = Join-Path $root 'Tools\qemu\qemu-system-x86_64.exe'
$firmware = Join-Path $root 'Tools\qemu\share\edk2-x86_64-code.fd'
$launcher = Join-Path $root 'bin\Mosa.Tool.Launcher.Console.dll'
$kernel = Join-Path $root 'bin\Mosa.BareMetal.TestWorld.x64.dll'
$work = Join-Path ([System.IO.Path]::GetTempPath()) ("mosa-x64-uefi-" + [Guid]::NewGuid().ToString('N'))
$image = Join-Path $work 'disk.img'
$binary = Join-Path $work 'kernel.bin'
$serial = Join-Path $work 'serial.txt'
$screen = Join-Path $work 'screen.ppm'
$process = $null
$client = $null

foreach ($file in @($qemu, $firmware, $launcher, $kernel)) {
	if (!(Test-Path -LiteralPath $file)) { throw "Required file not found: $file" }
}
New-Item -ItemType Directory -Path $work | Out-Null
try {
	& dotnet $launcher $kernel '-x64' "-o$Optimization" '-check' '-uefi' '-autolaunch-off' '-o' $binary '-image' $image
	if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $image)) { throw 'Image compilation failed.' }

	$elf = [IO.File]::ReadAllBytes($binary)
	if ($elf.Length -lt 64 -or [BitConverter]::ToUInt32($elf, 0) -ne 0x464c457f -or $elf[4] -ne 2 -or [BitConverter]::ToUInt16($elf, 18) -ne 62) {
		throw 'Kernel is not an x86-64 ELF64 image.'
	}
	$entry = [BitConverter]::ToUInt64($elf, 24)
	$phoff = [BitConverter]::ToUInt64($elf, 32)
	$phsize = [BitConverter]::ToUInt16($elf, 54)
	$phcount = [BitConverter]::ToUInt16($elf, 56)
	if ($phsize -lt 56 -or $phoff + $phsize * $phcount -gt $elf.Length) { throw 'Invalid ELF program headers.' }
	$magic = @('c7b1dd30df4c8b88', '0a82e883a194f07b', '9d5827dcd881dd75', 'a3148604f6fab11b', '0', '0',
		'c7b1dd30df4c8b88', '0a82e883a194f07b', '67cf3d9d378a806f', 'e304acdfc50c3c62', '0', '0')
	$found = 0
	$entryOffset = -1
	$requestAddress = [UInt64]0
	for ($i = 0; $i -lt $phcount; $i++) {
		$p = [int]$phoff + $i * $phsize
		if ([BitConverter]::ToUInt32($elf, $p) -ne 1) { continue }
		$flags = [BitConverter]::ToUInt32($elf, $p + 4)
		$fileOffset = [BitConverter]::ToUInt64($elf, $p + 8)
		$address = [BitConverter]::ToUInt64($elf, $p + 16)
		$fileSize = [BitConverter]::ToUInt64($elf, $p + 32)
		if ($fileOffset + $fileSize -gt $elf.Length) { throw 'ELF segment extends beyond the file.' }
		if (($flags -band 1) -and $entry -ge $address -and $entry - $address -lt $fileSize) {
			$entryOffset = [int]($fileOffset + ($entry - $address))
		}
		if (($flags -band 2) -eq 0) { continue }
		for ($j = [UInt64]0; $j + 96 -le $fileSize; $j++) {
			if ((($address + $j) -band 7) -ne 0) { continue }
			$at = [int]($fileOffset + $j)
			if ([BitConverter]::ToUInt64($elf, $at) -ne [Convert]::ToUInt64($magic[0], 16)) { continue }
			$matches = $true
			for ($k = 1; $k -lt $magic.Length; $k++) {
				if ([BitConverter]::ToUInt64($elf, $at + 8 * $k) -ne [Convert]::ToUInt64($magic[$k], 16)) { $matches = $false; break }
			}
			if ($matches) { $found++; $requestAddress = $address + $j }
		}
	}
	if ($found -ne 1 -or $entryOffset -lt 0 -or $entryOffset + 11 -gt $elf.Length) { throw 'Limine requests or executable entry missing from ELF load segments.' }
	if ($elf[$entryOffset] -ne 0x48 -or $elf[$entryOffset + 1] -ne 0xb8 -or
		[BitConverter]::ToUInt64($elf, $entryOffset + 2) -ne $requestAddress -or $elf[$entryOffset + 10] -ne 0x50) {
		throw 'The entry trampoline does not pass the full-width request address.'
	}

	$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
	$listener.Start()
	$port = $listener.LocalEndpoint.Port
	$listener.Stop()
	$arguments = "-machine q35 -m 256 -display none -no-reboot -monitor tcp:127.0.0.1:$port,server,nowait -serial file:serial.txt -drive if=pflash,format=raw,readonly=on,file=`"$firmware`" -drive format=raw,file=disk.img"
	$process = Start-Process -FilePath $qemu -WorkingDirectory $work -ArgumentList $arguments -PassThru
	$deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
	$marker = 'MOSA X64 MANAGED BOOT OK'
	$output = ''
	while ([DateTime]::UtcNow -lt $deadline) {
		if ($process.HasExited) { throw "QEMU exited early with code $($process.ExitCode). Serial output: $output" }
		if (Test-Path -LiteralPath $serial) {
			$stream = [IO.File]::Open($serial, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
			try {
				$reader = [IO.StreamReader]::new($stream)
				try { $output = $reader.ReadToEnd() } finally { $reader.Dispose() }
			} finally { $stream.Dispose() }
			if ($output -match 'MOSA X64 MANAGED BOOT OK\r?\n') { break }
			if ($output -match 'MOSA X64 ERROR:') { throw "Managed boot failed: $output" }
		}
		Start-Sleep -Milliseconds 200
	}
	if ($output -notmatch 'MOSA X64 MANAGED BOOT OK\r?\n') { throw "Timed out waiting for managed boot. Serial output: $output" }

	$client = [Net.Sockets.TcpClient]::new('127.0.0.1', $port)
	$stream = $client.GetStream()
	$command = [Text.Encoding]::ASCII.GetBytes("screendump screen.ppm`n")
	$stream.Write($command, 0, $command.Length)
	while (!(Test-Path -LiteralPath $screen) -and [DateTime]::UtcNow -lt $deadline) {
		if ($process.HasExited) { throw 'QEMU exited before taking a screenshot.' }
		Start-Sleep -Milliseconds 100
	}
	if (!(Test-Path -LiteralPath $screen)) { throw 'Timed out waiting for framebuffer screenshot.' }
	# QEMU writes the screenshot asynchronously; wait for its complete PPM payload.
	do {
		$bytes = [IO.File]::ReadAllBytes($screen)
		$prefix = [Text.Encoding]::ASCII.GetString($bytes, 0, [Math]::Min($bytes.Length, 100))
		$header = [regex]::Match($prefix, '^P6\s+(\d+)\s+(\d+)\s+255\n')
		if ($header.Success) {
			$width = [int]$header.Groups[1].Value
			$height = [int]$header.Groups[2].Value
			$size = [long]$header.Length + [long]$width * $height * 3
			if ($bytes.Length -eq $size) { break }
		}
		Start-Sleep -Milliseconds 100
	} while ([DateTime]::UtcNow -lt $deadline)
	if (!$header.Success -or $bytes.Length -ne $size -or $width -lt 304 -or $height -lt 30) { throw 'Invalid or incomplete framebuffer screenshot.' }

	$rows = @(
		'#...# .###. .###. .###. ..... #...# ..##. ...#. ..... #...# .###. #...# .###. .###. ##### ####. ..... ####. .###. .###. ##### ..... .###. #...#',
		'##.## #...# #...# #...# ..... #...# .#... ..##. ..... ##.## #...# #...# #...# #...# #.... #...# ..... #...# #...# #...# ..#.. ..... #...# #..#.',
		'#.#.# #...# #.... #...# ..... .#.#. #.... .#.#. ..... #.#.# #...# #...# #...# #.... #.... #...# ..... #...# #...# #...# ..#.. ..... #...# #.#..',
		'#.#.# #...# .###. ##### ..... ..#.. ####. #..#. ..... #.#.# ##### ##..# ##### #.... ####. #...# ..... ####. #...# #...# ..#.. ..... #...# ##...',
		'#...# #...# ....# #...# ..... .#.#. #...# ##### ..... #...# #...# #.#.# #...# #.### #.... #...# ..... #...# #...# #...# ..#.. ..... #...# #.#..',
		'#...# #...# #...# #...# ..... #...# #...# ...#. ..... #...# #...# #..## #...# #...# #.... #...# ..... #...# #...# #...# ..#.. ..... #...# #..#.',
		'#...# .###. .###. #...# ..... #...# .###. ...#. ..... #...# #...# #...# #...# .###. ##### ####. ..... ####. .###. .###. ..#.. ..... .###. #...#'
	)
	for ($y = 0; $y -lt 7; $y++) {
		$glyphs = $rows[$y].Split(' ')
		if ($glyphs.Length -ne $marker.Length) { throw 'Invalid expected glyph data.' }
		for ($c = 0; $c -lt $marker.Length; $c++) {
			for ($x = 0; $x -lt 6; $x++) {
				$expected = if ($x -lt 5 -and $glyphs[$c][$x] -eq '#') { 255 } else { 0 }
				for ($dy = 0; $dy -lt 2; $dy++) {
					for ($dx = 0; $dx -lt 2; $dx++) {
						$offset = $header.Length + ((16 + $y * 2 + $dy) * $width + 16 + $c * 12 + $x * 2 + $dx) * 3
						if ($bytes[$offset] -ne $expected -or $bytes[$offset + 1] -ne $expected -or $bytes[$offset + 2] -ne $expected) {
							throw "Framebuffer mismatch at character $c, pixel ($x,$y), scale ($dx,$dy)."
						}
					}
				}
			}
		}
	}
	Write-Host "PASS: x64 UEFI Limine managed serial and framebuffer marker (-o$Optimization)."
}
finally {
	if ($client) { $client.Close() }
	if ($process -and !$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
	foreach ($file in @($image, $binary, $serial, $screen)) {
		if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
	}
	Remove-Item -LiteralPath $work -Force
}
