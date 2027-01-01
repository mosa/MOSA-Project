$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$nasm = Join-Path $repositoryRoot 'Tools\nasm\nasm.exe'
$qemu = Join-Path $repositoryRoot 'Tools\qemu\qemu-system-i386.exe'
$outputDirectory = Join-Path ([IO.Path]::GetTempPath()) 'MOSA\X86TrampolineProbe'

if (-not (Test-Path -LiteralPath $nasm))
{
	throw "NASM was not found: $nasm"
}

if (-not (Test-Path -LiteralPath $qemu))
{
	throw "QEMU was not found: $qemu"
}

$null = New-Item -ItemType Directory -Path $outputDirectory -Force

function Invoke-ProbeCase
{
	param(
		[string]$Name,
		[string]$LoadBase,
		[string]$ExpectedMarker,
		[string]$InvalidDefine
	)

	$bootPath = Join-Path $outputDirectory "$Name.boot.bin"
	$trampolinePath = Join-Path $outputDirectory "$Name.trampoline.bin"
	$imagePath = Join-Path $outputDirectory "$Name.img"
	$logPath = Join-Path $outputDirectory "$Name.log"
	$process = $null

	try
	{
		$bootArguments = @('-f', 'bin', "-DTRAMP_LOAD_BASE=$LoadBase")
		if ($InvalidDefine)
		{
			$bootArguments += "-D$InvalidDefine"
		}
		$bootArguments += @((Join-Path $PSScriptRoot 'Boot.asm'), '-o', $bootPath)
		& $nasm @bootArguments
		if ($LASTEXITCODE -ne 0)
		{
			throw "NASM failed to assemble the boot sector for $Name."
		}

		& $nasm -f bin (Join-Path $PSScriptRoot 'Trampoline.asm') -o $trampolinePath
		if ($LASTEXITCODE -ne 0)
		{
			throw "NASM failed to assemble the trampoline for $Name."
		}

		$boot = [IO.File]::ReadAllBytes($bootPath)
		$trampoline = [IO.File]::ReadAllBytes($trampolinePath)
		if ($boot.Length -ne 512 -or $boot[510] -ne 0x55 -or $boot[511] -ne 0xAA)
		{
			throw "The $Name boot sector is invalid."
		}
		if ($trampoline.Length -ne 512)
		{
			throw "The $Name trampoline must fit in one 512-byte test sector."
		}

		$disk = New-Object byte[] 1474560
		[Array]::Copy($boot, 0, $disk, 0, $boot.Length)
		[Array]::Copy($trampoline, 0, $disk, 512, $trampoline.Length)
		[IO.File]::WriteAllBytes($imagePath, $disk)
		if (Test-Path -LiteralPath $logPath)
		{
			Remove-Item -LiteralPath $logPath -Force
		}

		$qemuArguments = @(
			'-machine', 'pc,accel=tcg',
			'-cpu', 'qemu32',
			'-smp', '1',
			'-m', '16M',
			'-drive', "file=$imagePath,format=raw,if=floppy",
			'-boot', 'a',
			'-display', 'none',
			'-serial', 'none',
			'-monitor', 'none',
			'-no-reboot',
			'-no-shutdown',
			'-global', 'isa-debugcon.iobase=0xe9',
			'-debugcon', "file:$logPath"
		)
		$argumentLine = ($qemuArguments | ForEach-Object {
			if ($_ -match '\s') { '"' + $_ + '"' } else { $_ }
		}) -join ' '
		$process = Start-Process -FilePath $qemu -ArgumentList $argumentLine -PassThru -WindowStyle Hidden
		$deadline = (Get-Date).AddSeconds(15)
		$actualMarker = ''

		do
		{
			Start-Sleep -Milliseconds 100
			if (Test-Path -LiteralPath $logPath)
			{
				$actualMarker = Get-Content -LiteralPath $logPath -Raw
			}
			if ($actualMarker -match 'PASS|FAIL|B' -or $process.HasExited)
			{
				break
			}
		} while ((Get-Date) -lt $deadline)

		if ($actualMarker -ne $ExpectedMarker)
		{
			throw "Case $Name expected '$ExpectedMarker' but received '$actualMarker'."
		}

		Write-Output "$Name`: $actualMarker"
	}
	finally
	{
		if ($process -and -not $process.HasExited)
		{
			Stop-Process -Id $process.Id -Force
		}
		foreach ($path in @($bootPath, $trampolinePath, $imagePath, $logPath))
		{
			if (Test-Path -LiteralPath $path)
			{
				Remove-Item -LiteralPath $path -Force
			}
		}
	}
}

Invoke-ProbeCase -Name 'relocate-7000' -LoadBase '0x7000' -ExpectedMarker 'PASS'
Invoke-ProbeCase -Name 'relocate-9000' -LoadBase '0x9000' -ExpectedMarker 'PASS'
Invoke-ProbeCase -Name 'reject-version' -LoadBase '0x7000' -ExpectedMarker 'FAIL' -InvalidDefine 'INVALID_VERSION'
Invoke-ProbeCase -Name 'reject-stack' -LoadBase '0x7000' -ExpectedMarker 'FAIL' -InvalidDefine 'INVALID_STACK'
