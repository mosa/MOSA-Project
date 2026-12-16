$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$launcher = Join-Path $repositoryRoot 'bin\Mosa.Tool.Launcher.Console.dll'
$outputDirectory = Join-Path ([IO.Path]::GetTempPath()) ("MOSA-ElfEntryProbe-" + [Guid]::NewGuid().ToString('N'))

if (-not (Test-Path -LiteralPath $launcher))
{
	throw "Build Mosa.Tool.Launcher.Console before running this probe: $launcher"
}

$null = New-Item -ItemType Directory -Path $outputDirectory

try
{
	foreach ($testCase in @(
		@{ Platform = 'x86'; Format = 'elf32'; Base = '4194304'; Class = 1; Machine = 3 },
		@{ Platform = 'x64'; Format = 'elf32'; Base = '4194304'; Class = 1; Machine = 3 },
		@{ Platform = 'x64'; Format = 'elf64'; Base = '18446744071562067968'; Class = 2; Machine = 62 }
	))
	{
		$source = Join-Path $repositoryRoot ("bin\Mosa.BareMetal.TestWorld.{0}.dll" -f $testCase.Platform)
		$output = Join-Path $outputDirectory ("{0}.bin" -f $testCase.Platform)
		$image = Join-Path $outputDirectory ("{0}.img" -f $testCase.Platform)
		if (-not (Test-Path -LiteralPath $source))
		{
			throw "Build the $($testCase.Platform) TestWorld project before running this probe: $source"
		}

		& dotnet $launcher $source "-$($testCase.Platform)" '-o0' '-check' '-autolaunch-off' '-s' "Linker.Format=$($testCase.Format)" '-base' $testCase.Base '-o' $output '-image' $image
		if ($LASTEXITCODE -ne 0)
		{
			throw "MOSA compilation failed for $($testCase.Platform)."
		}

		$elf = [IO.File]::ReadAllBytes($output)
		if ($elf.Length -lt 120 -or $elf[0] -ne 0x7f -or $elf[1] -ne 0x45 -or $elf[2] -ne 0x4c -or $elf[3] -ne 0x46 -or $elf[4] -ne $testCase.Class)
		{
			throw "Invalid ELF header for $($testCase.Platform)."
		}
		if ([BitConverter]::ToUInt16($elf, 18) -ne $testCase.Machine)
		{
			throw "Unexpected ELF machine type for $($testCase.Platform)."
		}

		if ($testCase.Class -eq 1)
		{
			$entry = [BitConverter]::ToUInt32($elf, 24)
			$programHeaderOffset = [BitConverter]::ToUInt32($elf, 28)
			$programHeaderSize = [BitConverter]::ToUInt16($elf, 42)
			$programHeaderCount = [BitConverter]::ToUInt16($elf, 44)
			$segmentAddress = [BitConverter]::ToUInt32($elf, $programHeaderOffset + 8)
			$segmentSize = [BitConverter]::ToUInt32($elf, $programHeaderOffset + 20)
		}
		else
		{
			$entry = [BitConverter]::ToUInt64($elf, 24)
			$programHeaderOffset = [BitConverter]::ToUInt64($elf, 32)
			$programHeaderSize = [BitConverter]::ToUInt16($elf, 54)
			$programHeaderCount = [BitConverter]::ToUInt16($elf, 56)
			$segmentAddress = [BitConverter]::ToUInt64($elf, [int]$programHeaderOffset + 16)
			$segmentSize = [BitConverter]::ToUInt64($elf, [int]$programHeaderOffset + 40)
		}

		if ($segmentAddress -ne [UInt64]::Parse($testCase.Base) -or $entry -lt $segmentAddress -or ($entry - $segmentAddress) -ge $segmentSize)
		{
			throw ("The {0} entry 0x{1:x} is not within the expected text segment at 0x{2:x} (size 0x{3:x})." -f $testCase.Platform, $entry, $segmentAddress, $segmentSize)
		}

		$bssFound = $false
		for ($index = 0; $index -lt $programHeaderCount; $index++)
		{
			$offset = [int]$programHeaderOffset + $index * $programHeaderSize
			if ($testCase.Class -eq 1)
			{
				$fileSize = [BitConverter]::ToUInt32($elf, $offset + 16)
				$memorySize = [BitConverter]::ToUInt32($elf, $offset + 20)
			}
			else
			{
				$fileSize = [BitConverter]::ToUInt64($elf, $offset + 32)
				$memorySize = [BitConverter]::ToUInt64($elf, $offset + 40)
			}
			if ($fileSize -eq 0 -and $memorySize -gt 0)
			{
				$bssFound = $true
			}
		}
		if (-not $bssFound)
		{
			throw "Expected a zero-filled BSS load segment in $($testCase.Platform) $($testCase.Format)."
		}

		if ($testCase.Class -eq 2)
		{
			$value = 'Boot::Main()'
			$needle = [BitConverter]::ToString([Text.Encoding]::Unicode.GetBytes($value)).Replace('-', '')
			$hex = [BitConverter]::ToString($elf).Replace('-', '')
			$position = 0
			$stringFound = $false
			while (($position = $hex.IndexOf($needle, $position, [StringComparison]::Ordinal)) -ge 0)
			{
				if ($position -ge 32 -and ($position % 2) -eq 0)
				{
					$stringOffset = [int]($position / 2)
					if ([BitConverter]::ToUInt64($elf, $stringOffset - 8) -eq $value.Length)
					{
						$stringFound = $true
						$stringType = [BitConverter]::ToUInt64($elf, $stringOffset - 16)
						if ($stringType -lt $segmentAddress)
						{
							throw ("The managed string type pointer was truncated: 0x{0:x16}." -f $stringType)
						}
					}
				}
				$position += $needle.Length
			}
			if (-not $stringFound)
			{
				throw 'The expected managed string was not found in the ELF64 image.'
			}
		}

		Write-Host ("PASS {0}: entry 0x{1:x} lies in the text segment" -f $testCase.Format, $entry)
	}
}
finally
{
	foreach ($name in @('x86.bin', 'x86.img', 'x64.bin', 'x64.img'))
	{
		$file = Join-Path $outputDirectory $name
		if (Test-Path -LiteralPath $file)
		{
			Remove-Item -LiteralPath $file
		}
	}
	Remove-Item -LiteralPath $outputDirectory
}
