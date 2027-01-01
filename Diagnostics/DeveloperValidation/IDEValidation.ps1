param(
	[string]$QemuDirectory = '',
	[ValidateRange(1, 600)][int]$TimeoutSeconds = 120,
	[switch]$KeepOutput
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if ([string]::IsNullOrWhiteSpace($QemuDirectory)) {
	$QemuDirectory = Join-Path $root 'Tools\qemu'
}
$qemu = Join-Path $QemuDirectory 'qemu-system-i386.exe'
$qemuImg = Join-Path $QemuDirectory 'qemu-img.exe'
if (!(Test-Path -LiteralPath $qemu) -or !(Test-Path -LiteralPath $qemuImg)) {
	throw "QEMU and qemu-img are required in $QemuDirectory"
}

$work = Join-Path ([IO.Path]::GetTempPath()) ('MOSA-IDEValidation-' + [guid]::NewGuid().ToString('N'))
$bin = Join-Path $work 'bin'
$obj = Join-Path $work 'obj'
$runtime = Join-Path $work 'runtime'
$null = New-Item -ItemType Directory -Path $bin, $runtime
$success = $false
try {
	$projects = @(
		'Diagnostics\DeveloperValidation\IDEProbe\IDEProbe.csproj',
		'Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj',
		'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
		'Source\Mosa.Plug.Korlib.x86\Mosa.Plug.Korlib.x86.csproj'
	)
	foreach ($project in $projects) {
		& dotnet build (Join-Path $root $project) "-p:MosaOutputPath=$bin" "-p:MosaIntermediateRoot=$obj" --nologo -v quiet
		if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
	}

	$bootImage = Join-Path $runtime 'probe.img'
	& dotnet (Join-Path $bin 'Mosa.Tool.Launcher.Console.dll') (Join-Path $bin 'IDEProbe.dll') -x86 -o0 -check -autolaunch-off -o (Join-Path $runtime 'probe.bin') -image $bootImage
	if ($LASTEXITCODE -ne 0) { throw 'Failed to generate the IDE probe boot image.' }

	foreach ($index in 0..5) {
		$file = Join-Path $work "disk$index.raw"
		$stream = [IO.File]::Open($file, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
		try {
			$stream.SetLength(4194304)
			$identity = [byte[]](0x4D, 0x49, 0x44, $index)
			$stream.Write($identity, 0, $identity.Length)
		}
		finally { $stream.Dispose() }
	}

	$largeDisk = Join-Path $work 'large.qcow2'
	& $qemuImg create -f qcow2 -F raw -b (Join-Path $work 'disk0.raw') $largeDisk 2199027449856
	if ($LASTEXITCODE -ne 0) { throw 'Failed to create the sparse large disk.' }

	foreach ($phase in @('write and read verified', 'persistence verified')) {
		$log = Join-Path $work 'debug.txt'
		$errorLog = Join-Path $work 'qemu-error.txt'
		$arguments = @(
			'-machine', 'pc', '-cpu', 'max', '-m', '256', '-display', 'none', '-monitor', 'none', '-serial', 'none',
			'-debugcon', "`"file:$log`"", '-no-reboot', '-device', 'isa-debug-exit,iobase=0xf4,iosize=0x04',
			'-drive', "`"file=$bootImage,if=none,id=boot,format=raw`"", '-device', 'virtio-blk-pci,drive=boot,bootindex=1',
			'-drive', "`"file=$largeDisk,if=ide,index=0,format=qcow2`""
		)
		foreach ($index in 1..3) {
			$disk = Join-Path $work "disk$index.raw"
			$arguments += '-drive', "`"file=$disk,if=ide,index=$index,format=raw`""
		}
		$virtioDisk = Join-Path $work 'disk4.raw'
		$readOnlyDisk = Join-Path $work 'disk5.raw'
		$arguments += '-drive', "`"file=$virtioDisk,if=none,id=data,format=raw`"", '-device', 'virtio-blk-pci,drive=data,disable-legacy=on'
		$arguments += '-drive', "`"file=$readOnlyDisk,if=none,id=readonly,format=raw,readonly=on`"", '-device', 'virtio-blk-pci,drive=readonly,disable-legacy=on'
		$process = Start-Process -FilePath $qemu -ArgumentList $arguments -PassThru -RedirectStandardError $errorLog
		$null = $process.Handle
		if (!$process.WaitForExit($TimeoutSeconds * 1000)) {
			Stop-Process -Id $process.Id
			throw "QEMU timed out during $phase."
		}
		$output = if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Raw } else { '' }
		$errors = if (Test-Path -LiteralPath $errorLog) { Get-Content -LiteralPath $errorLog -Raw } else { '' }
		Write-Host $output
		if ($process.ExitCode -ne 33 -or ([regex]::Matches($output, [regex]::Escape($phase))).Count -ne 5 -or !$output.Contains('read-only verified') -or !$output.Contains('IDE probe: checks passed')) {
			throw "QEMU storage validation failed during $phase (exit $($process.ExitCode)). $errors"
		}
	}
	$success = $true
	Write-Host 'IDE QEMU validation passed.'
}
finally {
	if ($success -and !$KeepOutput) {
		Remove-Item -LiteralPath $work -Recurse -Force
	}
	else {
		Write-Host "IDE validation output retained at $work"
	}
}
