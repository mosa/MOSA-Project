param(
	[Parameter(Mandatory = $true)][string]$Image,
	[Parameter(Mandatory = $true)][string]$Map
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$reference = [IO.File]::ReadAllBytes((Join-Path $root 'Source\Mosa.Kernel.BareMetal.x86\ApTrampoline.bin'))
$bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Image).Path)
$lines = Get-Content -LiteralPath $Map

$symbols = @($lines | Where-Object { $_ -match '^([0-9a-fA-F]+)\s+[0-9a-fA-F]+\s+([0-9a-fA-F]+)\s+ROData\s+\$X86ApTrampoline\$$' })
if ($symbols.Count -ne 1 -or $symbols[0] -notmatch '^([0-9a-fA-F]+)\s+[0-9a-fA-F]+\s+([0-9a-fA-F]+)')
{
	throw 'Expected exactly one x86 trampoline ROData symbol in the map.'
}
$address = [Convert]::ToUInt32($Matches[1], 16)
$length = [Convert]::ToUInt32($Matches[2], 16)
if ($length -ne 512 -or $reference.Length -ne $length)
{
	throw 'The trampoline symbol must be exactly 512 bytes.'
}

if ($bytes.Length -lt 52 -or $bytes[0] -ne 0x7F -or $bytes[1] -ne 0x45 -or $bytes[2] -ne 0x4C -or $bytes[3] -ne 0x46 -or $bytes[4] -ne 1 -or $bytes[5] -ne 1)
{
	throw 'The OS image must be a little-endian ELF32 file.'
}
$programOffset = [BitConverter]::ToUInt32($bytes, 28)
$entrySize = [BitConverter]::ToUInt16($bytes, 42)
$entryCount = [BitConverter]::ToUInt16($bytes, 44)
if ($entrySize -lt 32 -or ([uint64]$programOffset + [uint64]$entrySize * $entryCount) -gt $bytes.Length)
{
	throw 'Invalid ELF program header table.'
}

$offsets = @()
for ($index = 0; $index -lt $entryCount; $index++)
{
	$entry = [int]($programOffset + $index * $entrySize)
	$type = [BitConverter]::ToUInt32($bytes, $entry)
	$fileOffset = [BitConverter]::ToUInt32($bytes, $entry + 4)
	$virtualAddress = [BitConverter]::ToUInt32($bytes, $entry + 8)
	$fileSize = [BitConverter]::ToUInt32($bytes, $entry + 16)
	if ($type -eq 1 -and $address -ge $virtualAddress -and ([uint64]$address + $length) -le ([uint64]$virtualAddress + $fileSize))
	{
		$offsets += [uint64]$fileOffset + $address - $virtualAddress
	}
}
if ($offsets.Count -ne 1 -or $offsets[0] + $length -gt $bytes.Length)
{
	throw 'The trampoline symbol must be fully contained in one ELF load segment.'
}
for ($index = 0; $index -lt $length; $index++)
{
	if ($bytes[[int]($offsets[0] + $index)] -ne $reference[$index])
	{
		throw "Linked trampoline differs from the preassembled image at offset $index."
	}
}
Write-Output ('Linked trampoline matches all 512 bytes at virtual address 0x{0:X8}.' -f $address)
