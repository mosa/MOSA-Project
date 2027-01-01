[CmdletBinding()]
param(
	[Parameter(Position = 0)]
	[string]$Installer,

	[Parameter(Position = 1)]
	[string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$staging = $null

try
{
	$bundledDirectory = Join-Path $PSScriptRoot 'qemu'
	if (-not $PSBoundParameters.ContainsKey('OutputDirectory'))
	{
		$OutputDirectory = $bundledDirectory
	}

	$sevenZip = Join-Path $PSScriptRoot '7zip\7z.exe'
	if (-not (Test-Path -LiteralPath $sevenZip -PathType Leaf))
	{
		throw "7-Zip was not found: $sevenZip"
	}

	$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
	if ($output -eq [IO.Path]::GetPathRoot($output))
	{
		throw 'The output directory must not be a filesystem root.'
	}
	$output = $output.TrimEnd([IO.Path]::DirectorySeparatorChar)
	$staging = "$output.staging"
	$backup = "$output.previous"
	if (Test-Path -LiteralPath $output)
	{
		if ($output -ne $bundledDirectory)
		{
			throw "Output already exists; only the bundled qemu directory can be replaced: $output"
		}
		$item = Get-Item -LiteralPath $output -Force
		if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint))
		{
			throw "The bundled qemu path must be a regular directory: $output"
		}
	}
	if (Test-Path -LiteralPath $staging)
	{
		throw "Staging directory already exists: $staging"
	}
	if (Test-Path -LiteralPath $backup)
	{
		throw "Backup directory already exists; inspect it before retrying: $backup"
	}

	if ([string]::IsNullOrWhiteSpace($Installer))
	{
		$downloadDirectory = Join-Path ([IO.Path]::GetTempPath()) 'MOSA'
		$null = [IO.Directory]::CreateDirectory($downloadDirectory)
		$Installer = Join-Path $downloadDirectory 'qemu-w64-setup-20261218.exe'
		& curl.exe --fail --location --retry 3 'https://qemu.weilnetz.de/w64/qemu-w64-setup-20261218.exe' --output $Installer
		if ($LASTEXITCODE -ne 0)
		{
			throw "QEMU installer download failed (exit code $LASTEXITCODE)."
		}
	}
	$Installer = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Installer)
	if (-not (Test-Path -LiteralPath $Installer -PathType Leaf))
	{
		throw "Installer was not found: $Installer"
	}

	$executables = @(
		'qemu-system-i386.exe'
		'qemu-system-x86_64.exe'
		'qemu-system-arm.exe'
		'qemu-system-aarch64.exe'
		'qemu-img.exe'
	)
	$include = $executables + @(
		'*.dll'
		'COPYING*'
		'README.rst'
		'VERSION'
		'share\bios*.bin'
		'share\vgabios*.bin'
		'share\efi-*.rom'
		'share\pxe-*.rom'
		'share\kvmvapic.bin'
		'share\linuxboot*.bin'
		'share\multiboot*.bin'
		'share\pvh.bin'
		'share\qboot.rom'
		'share\edk2-i386-code.fd'
		'share\edk2-i386-vars.fd'
		'share\edk2-x86_64-code.fd'
		'share\edk2-arm-code.fd'
		'share\edk2-arm-vars.fd'
		'share\edk2-aarch64-code.fd'
		'share\edk2-aarch64-vars.fd'
		'share\edk2-licenses.txt'
		'share\keymaps\*'
	)

	# GTK and its transitive DLLs are imported even in SDL/headless mode.
	# MOSA does not use these optional EGL/Vulkan renderer libraries.
	$exclude = @('libEGL*.dll', 'libGLES*.dll', 'libVk*.dll', 'libfeature_support.dll', 'libjsoncpp-*.dll')
	$extractArguments = @('x', $Installer, "-o$staging", '-y')
	$extractArguments += $include | ForEach-Object { "-i!$_" }
	$extractArguments += $exclude | ForEach-Object { "-x!$_" }
	& $sevenZip @extractArguments
	if ($LASTEXITCODE -ne 0)
	{
		throw "7-Zip extraction failed (exit code $LASTEXITCODE)."
	}

	$required = $executables + @(
		'COPYING', 'COPYING.LIB', 'VERSION'
		'share\bios.bin', 'share\bios-256k.bin'
		'share\vgabios-stdvga.bin', 'share\vgabios-cirrus.bin'
		'share\vgabios-vmware.bin', 'share\vgabios-virtio.bin'
		'share\edk2-x86_64-code.fd', 'share\edk2-aarch64-code.fd'
		'share\edk2-licenses.txt'
	)
	foreach ($file in $required)
	{
		if (-not (Test-Path -LiteralPath (Join-Path $staging $file) -PathType Leaf))
		{
			throw "Installer is missing a required MOSA file: $file"
		}
	}

	$armFirmware = @('edk2-arm-code.fd', 'edk2-arm-vars.fd')
	$missingArmFirmware = @($armFirmware | Where-Object {
		-not (Test-Path -LiteralPath (Join-Path $staging "share\$_") -PathType Leaf)
	})
	if ($missingArmFirmware.Count -gt 0)
	{
		$downloadDirectory = Join-Path ([IO.Path]::GetTempPath()) 'MOSA'
		$null = [IO.Directory]::CreateDirectory($downloadDirectory)
		$legacyInstaller = Join-Path $downloadDirectory 'qemu-w64-setup-20260811.exe'
		& curl.exe --fail --location --retry 3 'https://qemu.weilnetz.de/w64/2026/qemu-w64-setup-20260811.exe' --output $legacyInstaller
		if ($LASTEXITCODE -ne 0)
		{
			throw "ARM32 firmware installer download failed (exit code $LASTEXITCODE)."
		}

		# Keep the legacy firmware's license separate from the current EDK2 license.
		$legacyDirectory = Join-Path $staging 'arm32-firmware'
		& $sevenZip e $legacyInstaller "-o$legacyDirectory" -y '-i!share\edk2-arm-code.fd' '-i!share\edk2-arm-vars.fd' '-i!share\edk2-licenses.txt'
		if ($LASTEXITCODE -ne 0)
		{
			throw "ARM32 firmware extraction failed (exit code $LASTEXITCODE)."
		}
		foreach ($file in ($armFirmware + 'edk2-licenses.txt'))
		{
			$path = Join-Path $legacyDirectory $file
			if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-Item -LiteralPath $path).Length -eq 0)
			{
				throw "August 11 installer is missing a required ARM32 firmware file: $file"
			}
		}
		foreach ($file in $armFirmware)
		{
			Move-Item -LiteralPath (Join-Path $legacyDirectory $file) -Destination (Join-Path $staging "share\$file") -Force
		}
		Move-Item -LiteralPath (Join-Path $legacyDirectory 'edk2-licenses.txt') -Destination (Join-Path $staging 'share\edk2-arm-20260811-licenses.txt')
		Remove-Item -LiteralPath $legacyDirectory
		Write-Host 'Retained ARM32 UEFI firmware and variable template from August 11, 2026.'
	}

	if (-not (Test-Path -LiteralPath (Join-Path $staging 'share\edk2-i386-code.fd') -PathType Leaf))
	{
		Write-Warning 'Installer does not include edk2-i386-code.fd. MOSA x86 UEFI mode is unavailable in this package; its emulator is still included.'
	}

	foreach ($name in $executables)
	{
		$process = New-Object Diagnostics.Process
		$process.StartInfo.FileName = Join-Path $staging $name
		$process.StartInfo.Arguments = '--version'
		$process.StartInfo.WorkingDirectory = $staging
		$process.StartInfo.UseShellExecute = $false
		$process.StartInfo.CreateNoWindow = $true
		$process.StartInfo.RedirectStandardOutput = $true
		$process.StartInfo.RedirectStandardError = $true
		$started = $false
		try
		{
			$started = $process.Start()
			$stdout = $process.StandardOutput.ReadToEndAsync()
			$stderr = $process.StandardError.ReadToEndAsync()
			if (-not $process.WaitForExit(10000))
			{
				throw "$name startup timed out."
			}
			if ($process.ExitCode -ne 0)
			{
				throw "$name exited with code $($process.ExitCode): $($stderr.Result)"
			}
			$version = $stdout.Result
			if ($version -notmatch 'version')
			{
				throw "$name returned no version. $($stderr.Result)"
			}
			Write-Host $version.Trim()
		}
		finally
		{
			if ($started -and -not $process.HasExited)
			{
				$process.Kill()
				$process.WaitForExit()
			}
			$process.Dispose()
		}
	}

	$replacing = Test-Path -LiteralPath $output
	if ($replacing)
	{
		[IO.Directory]::Move($output, $backup)
	}
	try
	{
		[IO.Directory]::Move($staging, $output)
	}
	catch
	{
		if ($replacing)
		{
			[IO.Directory]::Move($backup, $output)
		}
		throw
	}
	if ($replacing)
	{
		Remove-Item -LiteralPath $backup -Recurse -Force
	}
	Write-Host "Reduced QEMU package is ready: $output"
	exit 0
}
catch
{
	[Console]::Error.WriteLine("ERROR: QEMU repackaging failed: $($_.Exception.Message)")
	if ($staging -and (Test-Path -LiteralPath $staging))
	{
		[Console]::Error.WriteLine("Inspect the staging files in: $staging")
	}
	exit 1
}
