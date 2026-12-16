param(
	[string]$OutputRoot = 'artifacts\arm32-unit-test-validation'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
Set-Location $root
$output = [System.IO.Path]::GetFullPath($OutputRoot)
New-Item -ItemType Directory -Force -Path $output | Out-Null

$projects = @(
	'Source\Mosa.UnitTests.BareMetal.ARM32\Mosa.UnitTests.BareMetal.ARM32.csproj',
	'Source\Mosa.Plug.Korlib.ARM32\Mosa.Plug.Korlib.ARM32.csproj',
	'Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj',
	'Source\Mosa.BareMetal.TestWorld.ARM32\Mosa.BareMetal.TestWorld.ARM32.csproj',
	'Tests\Test-Harness-Tools\DeveloperValidation\DirectIRValidation\DirectIRValidation.csproj'
)
foreach ($project in $projects) {
	& dotnet build (Join-Path $root $project) --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$runner = Join-Path $root 'bin\Mosa.Utility.UnitTests.dll'
$stage = Join-Path $PSScriptRoot 'DirectIRValidation\bin\Debug\net10.0\DirectIRValidation.dll'
$common = @('-arm32', '-check', '-s', 'UnitTest.Connection.MaxAttempts=1', '-s', "DefaultFolder=$output", '-s', "TemporaryFolder=$output", '-s', "Image.Folder=$output")

function Invoke-Check([string]$name, [string[]]$arguments, [bool]$success, [string]$expected, [int]$optimization = 0) {
	Write-Host "Checking $name"
	$result = & dotnet $runner @common "-o$optimization" @arguments 2>&1 | Out-String
	$exitCode = $LASTEXITCODE
	if (($exitCode -eq 0) -ne $success -or !$result.Contains($expected)) {
		Write-Host $result
		throw "Unexpected result for ${name}: exit code $exitCode; expected '$expected'."
	}
}

Write-Host 'Checking optimized TestWorld full-image compilation'
$launcher = Join-Path $root 'bin\Mosa.Tool.Launcher.Console.dll'
$testWorld = Join-Path $root 'bin\Mosa.BareMetal.TestWorld.ARM32.dll'
& dotnet $launcher $testWorld -arm32 -o8 -check -autolaunch-off -s "DefaultFolder=$output" -s "TemporaryFolder=$output" -s "Image.Folder=$output"
if ($LASTEXITCODE -ne 0) { throw 'Optimized TestWorld full-image compilation failed.' }

Invoke-Check 'word arguments and results' @('-filter', 'Arm32RunnerTests') $true 'Passed:     23'
Invoke-Check 'optimized word arguments and results' @('-filter', 'Arm32RunnerTests') $true 'Passed:     23' 1
Invoke-Check 'wide integer and void calls' @('-filter', 'Arm32WideCallTests') $true 'Passed:     6'
Invoke-Check 'optimized wide integer and void calls' @('-filter', 'Arm32WideCallTests') $true 'Passed:     6' 1
Invoke-Check 'floating-point calls' @('-filter', 'Arm32FloatingCallTests') $true 'Passed:     12'
Invoke-Check 'optimized floating-point calls' @('-filter', 'Arm32FloatingCallTests') $true 'Passed:     12' 1
Invoke-Check 'optimized indirect calls' @('-filter', 'Arm32IndirectCallTests') $true 'Passed:     2' 1
Invoke-Check 'multiple full batches' @('-filter', 'Int64Tests') $true 'All unit tests passed successfully!' 9
Invoke-Check 'guest mismatch' @('-filter', 'Arm32RunnerTests.FourArguments', '-ir-stage', $stage, 'Mosa.Tests.DirectIRValidation.ReplaceAddWithSubtract', '-fail-fast') $false 'FAILED: Arm32RunnerTests::FourArguments'
Invoke-Check 'batched fail-fast mismatch' @('-filter', 'Int32Tests.AddI4I4', '-ir-stage', $stage, 'Mosa.Tests.DirectIRValidation.ReplaceAddWithSubtract', '-fail-fast') $false 'Failures:   1'
Invoke-Check 'no matches' @('-filter', 'NoSuchArm32UnitTest') $false 'No unit tests matched'
Write-Host 'ARM32 unit-test validation passed.'
