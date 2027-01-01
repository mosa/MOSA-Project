param(
	[ValidateRange(0, 9)][int]$Optimization = 0,
	[string]$OutputRoot = 'artifacts\arm32-quick-unit-tests'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$output = [System.IO.Path]::GetFullPath($OutputRoot)
New-Item -ItemType Directory -Force -Path $output | Out-Null

$projects = @(
	'Source\Mosa.UnitTests.BareMetal.ARM32\Mosa.UnitTests.BareMetal.ARM32.csproj',
	'Source\Mosa.Plug.Korlib.ARM32\Mosa.Plug.Korlib.ARM32.csproj',
	'Source\Mosa.Utility.UnitTests\Mosa.Utility.UnitTests.csproj'
)

foreach ($project in $projects) {
	& dotnet build (Join-Path $root $project) --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$filters = @(
	'ARM32RunnerTests',
	'ARM32WideCallTests',
	'ARM32FloatingCallTests',
	'ARM32IndirectCallTests',
	'FloatingRemainderRegressionTests',
	'Division64FastPathTests',
	'SpecificTests.ArithShiftRightI8',
	'SpecificTests.CompareSigned64',
	'WindowsGradientRegressionTests',
	'WindowsWallpaperTests.RenderARM32QuickSample'
)

$runner = Join-Path $root 'bin\Mosa.Utility.UnitTests.dll'
foreach ($filter in $filters) {
	$runOutput = Join-Path $output $filter
	New-Item -ItemType Directory -Force -Path $runOutput | Out-Null
	Write-Host "Checking $filter"
	$log = Join-Path $runOutput 'run.log'
	& dotnet $runner -arm32 -check "-o$Optimization" -fail-fast -filter $filter `
		-s 'UnitTest.Connection.MaxAttempts=1' `
		-s "DefaultFolder=$runOutput" -s "TemporaryFolder=$runOutput" -s "Image.Folder=$runOutput" 2>&1 |
		Tee-Object -FilePath $log
	$exitCode = $LASTEXITCODE
	if ($exitCode -ne 0 -or (Select-String -Path $log -Pattern 'Missing Code Transformation|ERROR:|Exception:|Failures:\s+[1-9]|Incomplete:\s+[1-9]' -Quiet) `
		-or -not (Select-String -Path $log -Pattern 'All unit tests passed successfully!' -SimpleMatch -Quiet)) {
		throw "ARM32 quick validation failed: $filter (exit code $exitCode). See $log"
	}
}

Write-Host 'ARM32 quick validation passed. This is not the full unit-test suite.'
