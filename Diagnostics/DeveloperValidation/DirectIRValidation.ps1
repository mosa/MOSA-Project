param(
	[ValidateRange(0, 9)][int]$Optimization = 0,
	[string]$OutputRoot = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root

$buildProperties = @()
$runtimeSettings = @()
$bin = Join-Path $root 'bin'
$assembly = Join-Path $PSScriptRoot 'DirectIRValidation\bin\Debug\net10.0\DirectIRValidation.dll'
if (![string]::IsNullOrWhiteSpace($OutputRoot)) {
	$output = [System.IO.Path]::GetFullPath($OutputRoot)
	$bin = Join-Path $output 'bin'
	$intermediate = Join-Path $output 'obj'
	$runtime = Join-Path $output 'runtime'
	New-Item -ItemType Directory -Force -Path $bin, $runtime | Out-Null
	$buildProperties = @("-p:MosaOutputPath=$bin", "-p:MosaIntermediateRoot=$intermediate", "-p:OutDir=$bin\")
	$runtimeSettings = @('-s', "DefaultFolder=$runtime", '-s', "TemporaryFolder=$runtime", '-s', "Image.Folder=$runtime")
	$assembly = Join-Path $bin 'DirectIRValidation.dll'
}

$projects = @(
	'Source\Mosa.UnitTests.BareMetal.x86\Mosa.UnitTests.BareMetal.x86.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.x86\Mosa.Plug.Korlib.x86.csproj',
	'Diagnostics\DeveloperValidation\DirectIRValidation\DirectIRValidation.csproj'
)
foreach ($project in $projects) {
	& dotnet build (Join-Path $root $project) @buildProperties --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$runner = Join-Path $bin 'Mosa.Utility.UnitTests.dll'
$filter = 'CallOrderTests.CallOrderI4I4_2'

function Invoke-Check([string]$name, [string[]]$arguments, [bool]$success, [string]$expected) {
	Write-Host "Checking $name"
	$output = & dotnet $runner @arguments @runtimeSettings 2>&1 | Out-String
	$exitCode = $LASTEXITCODE
	if (($exitCode -eq 0) -ne $success -or !$output.Contains($expected)) {
		Write-Host $output
		throw "Unexpected result for ${name}: exit code $exitCode; expected output containing '$expected'."
	}
}

Invoke-Check 'successful rewrite' @('-filter', $filter, '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.SwapAddOperands', "-o$Optimization", '-check') $true 'All unit tests passed successfully!'
Invoke-Check 'behavioral mismatch' @('-filter', $filter, '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.ReplaceAddWithSubtract', "-o$Optimization", '-check') $false 'FAILED: CallOrderTests::CallOrderI4I4_2'
Invoke-Check 'no replacements' @('-filter', $filter, '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.NoReplacements', "-o$Optimization", '-check') $false 'made no replacements'
Invoke-Check 'stage exception' @('-filter', $filter, '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.ThrowingStage', "-o$Optimization", '-check') $false 'Direct IR validation exception'
Invoke-Check 'missing transformation diagnostic' @('-filter', $filter, '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.MissingTransformation', '-o0', '-check') $false 'Missing Code Transformation:'
Invoke-Check 'missing transformation abort' @('-filter', $filter, '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.MissingTransformation', '-o0', '-check') $false 'ERROR: Compilation aborted!'
Invoke-Check 'invalid stage type' @('-filter', $filter, '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.NotAStage') $false 'IR stage must be a non-abstract DirectIRTestStage'
Invoke-Check 'ambiguous selection' @('-filter', 'CallOrderTests.CallOrderI4I4', '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.SwapAddOperands') $false 'requires a filter selecting exactly one test method'
Invoke-Check 'unmatched selection' @('-filter', 'NoSuchDirectIRValidationTest', '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.SwapAddOperands') $false 'No unit tests matched'
Invoke-Check 'unsupported platform' @('-platform', 'unsupported', '-filter', $filter) $false "platform 'unsupported' is not supported."
Invoke-Check 'promoted parameters' @('-filter', 'ParameterPromotionTests.BranchMerge', '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.VerifyPromotedParameters', '-o3', '-check') $true 'All unit tests passed successfully!'
Invoke-Check 'address-taken parameter' @('-filter', 'ParameterPromotionTests.AddressTaken', '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.VerifyAddressTakenParameter', '-o3', '-check') $true 'All unit tests passed successfully!'
Invoke-Check 'arithmetic flags' @('-filter', 'ArithmeticFlagReferenceTests.Flags', '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.ArithmeticFlags', "-o$Optimization", '-check') $true 'All unit tests passed successfully!'
Invoke-Check 'int32 to single bit copy' @('-filter', 'BitCopyRegressionTests.Int32BitsToSingle', '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.BitCopyOperations', "-o$Optimization", '-check') $true 'All unit tests passed successfully!'
Invoke-Check 'int64 to double bit copy' @('-filter', 'BitCopyRegressionTests.Int64BitsToDouble', '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.BitCopyOperations', "-o$Optimization", '-check') $true 'All unit tests passed successfully!'
Invoke-Check 'single bit-copy round trip' @('-filter', 'BitCopyRegressionTests.SingleRoundTrip', '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.BitCopyOperations', "-o$Optimization", '-check') $true 'All unit tests passed successfully!'
Invoke-Check 'double bit-copy round trip' @('-filter', 'BitCopyRegressionTests.DoubleRoundTrip', '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.BitCopyOperations', "-o$Optimization", '-check') $true 'All unit tests passed successfully!'

Write-Host 'Direct IR validation passed.'
