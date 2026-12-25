param(
	[string]$OutputRoot = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root

if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
	throw 'Specify -OutputRoot for isolated build and runtime files.'
}

$output = [System.IO.Path]::GetFullPath($OutputRoot)
$bin = Join-Path $output 'bin'
$intermediate = Join-Path $output 'obj'
$runtime = Join-Path $output 'runtime'
$properties = @("-p:MosaOutputPath=$bin", "-p:MosaIntermediateRoot=$intermediate", "-p:OutDir=$bin\")
$projects = @(
	'Source\Mosa.UnitTests.BareMetal.ARM64\Mosa.UnitTests.BareMetal.ARM64.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.ARM64\Mosa.Plug.Korlib.ARM64.csproj',
	'Diagnostics\DeveloperValidation\DirectIRValidation\DirectIRValidation.csproj'
)

foreach ($project in $projects) {
	& dotnet build (Join-Path $root $project) @properties -m:2 --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$runner = Join-Path $bin 'Mosa.Utility.UnitTests.dll'
$assembly = Join-Path $bin 'DirectIRValidation.dll'
$methods = @('SignedByte', 'SignedShort', 'SignedInt', 'UnsignedByte', 'UnsignedShort', 'UnsignedInt')
foreach ($optimization in @('0', 'Max')) {
	foreach ($method in $methods) {
		Write-Host "Checking $method at -o$optimization"
		$result = & dotnet $runner -arm64 "-o$optimization" -scanner -check -filter "ExtendedParameterLoadTests.$method" -ir-stage $assembly 'Mosa.Tests.DirectIRValidation.ExtendedParameterLoadStage' -threads 4 -test-workers 1 -s "DefaultFolder=$runtime" -s "TemporaryFolder=$runtime" -s "Image.Folder=$runtime" 2>&1 | Out-String
		if ($LASTEXITCODE -ne 0 -or $result -notmatch 'Passed:\s+4\b' -or $result -notmatch 'Failures:\s+0\b' -or $result -notmatch 'Incomplete:\s+0\b') {
			Write-Host $result
			throw "Extended parameter load check failed: $method at -o$optimization"
		}
	}

	Write-Host "Checking full-width negative control at -o$optimization"
	$result = & dotnet $runner -arm64 "-o$optimization" -scanner -check -filter 'ExtendedParameterLoadTests.SignedByte' -ir-stage $assembly 'Mosa.Tests.DirectIRValidation.FullWidthParameterLoadControl' -threads 4 -test-workers 1 -s "DefaultFolder=$runtime" -s "TemporaryFolder=$runtime" -s "Image.Folder=$runtime" 2>&1 | Out-String
	if ($LASTEXITCODE -eq 0 -or $result -notmatch 'FAILED: ExtendedParameterLoadTests::SignedByte' -or $result -notmatch 'Failures:\s+4\b' -or $result -notmatch 'Incomplete:\s+0\b') {
		Write-Host $result
		throw "Full-width negative control did not fail as expected at -o$optimization"
	}
}

Write-Host 'ARM64 extended parameter load validation passed.'
