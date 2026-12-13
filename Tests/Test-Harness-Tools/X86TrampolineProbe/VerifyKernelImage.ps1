$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$nasm = Join-Path $root 'Tools\nasm\nasm.exe'
$source = Join-Path $root 'Source\Mosa.Kernel.BareMetal.x86\ApTrampoline.asm'
$image = Join-Path $root 'Source\Mosa.Kernel.BareMetal.x86\ApTrampoline.bin'
$temporary = Join-Path ([IO.Path]::GetTempPath()) ("MosaApTrampoline-" + [Guid]::NewGuid().ToString('N') + '.bin')

try
{
	& $nasm -f bin $source -o $temporary
	if ($LASTEXITCODE -ne 0)
	{
		throw 'NASM failed to assemble the kernel AP trampoline.'
	}

	$expected = [IO.File]::ReadAllBytes($image)
	$actual = [IO.File]::ReadAllBytes($temporary)
	if ($actual.Length -ne 512 -or $expected.Length -ne 512)
	{
		throw 'The kernel AP trampoline must be exactly 512 bytes.'
	}

	for ($index = 0; $index -lt $actual.Length; $index++)
	{
		if ($actual[$index] -ne $expected[$index])
		{
			throw "The checked-in AP trampoline differs from NASM output at offset $index."
		}
	}

	if ($actual[83] -ne 0xBE -or $actual[84] -ne 0x34 -or $actual[85] -ne 0x12 -or $actual[86] -ne 0xCD -or $actual[87] -ne 0xAB)
	{
		throw 'The AP trampoline handoff patch instruction has changed.'
	}

	Write-Output 'Kernel AP trampoline matches the checked-in 512-byte image.'
}
finally
{
	if (Test-Path -LiteralPath $temporary)
	{
		Remove-Item -LiteralPath $temporary -Force
	}
}
