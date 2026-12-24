param(
	[string]$OutputRoot = 'artifacts\parallel-platform-validation'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root

if ([Environment]::ProcessorCount -lt 2) { throw 'At least two available processors are required.' }

$output = [System.IO.Path]::GetFullPath($OutputRoot)
$bin = Join-Path $output 'bin'
$intermediate = Join-Path $output 'obj'
$properties = @("-p:MosaOutputPath=$bin", "-p:MosaIntermediateRoot=$intermediate")
$projects = @('Mosa.Utility.UnitTests', 'Mosa.UnitTests.BareMetal.x86', 'Mosa.UnitTests.BareMetal.x64', 'Mosa.UnitTests.BareMetal.ARM32', 'Mosa.Plug.Korlib', 'Mosa.Plug.Korlib.x86', 'Mosa.Plug.Korlib.x64', 'Mosa.Plug.Korlib.ARM32')

foreach ($project in $projects) {
	& dotnet build (Join-Path $root "Source\$project\$project.csproj") @properties --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$runner = Join-Path $bin 'Mosa.Utility.UnitTests.dll'
foreach ($platform in @('x86', 'x64', 'ARM32')) {
	$runtime = Join-Path $output $platform
	New-Item -ItemType Directory -Force -Path $runtime | Out-Null
	$settings = @('-s', "DefaultFolder=$runtime", '-s', "TemporaryFolder=$runtime", '-s', "Image.Folder=$runtime", '-s', 'UnitTest.Connection.MaxAttempts=1')
	Write-Host "Checking $platform parallel workers"
	$result = & dotnet $runner "-$($platform.ToLowerInvariant())" -o3 -check -filter ParameterPromotionTests -test-workers 2 -diag @settings 2>&1 | Out-String
	if ($LASTEXITCODE -ne 0 -or $result -notmatch 'Using 2 QEMU workers\.' -or $result -notmatch '\[Unit Tests\] Count:' -or $result -notmatch 'Failures:\s+0' -or $result -notmatch 'Incomplete:\s+0' -or $result -notmatch 'All unit tests passed successfully!') {
		Write-Host $result
		throw "Parallel validation failed: $platform"
	}
	Write-Host "$platform parallel workers and diagnostic progress passed."
}

Write-Host 'Parallel platform validation passed.'
