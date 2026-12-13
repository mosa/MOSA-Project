param(
	[ValidateRange(0, 9)][int]$Optimization = 0
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
Set-Location $root

$projects = @(
	'Source\Mosa.UnitTests.BareMetal.x86\Mosa.UnitTests.BareMetal.x86.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.x86\Mosa.Plug.Korlib.x86.csproj',
	'Tests\Test-Harness-Tools\DeveloperValidation\DirectIRValidation\DirectIRValidation.csproj'
)
foreach ($project in $projects) {
	& dotnet build (Join-Path $root $project) --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$runner = Join-Path $root 'bin\Mosa.Utility.UnitTests.dll'
$assembly = Join-Path $PSScriptRoot 'DirectIRValidation\bin\Debug\net10.0\DirectIRValidation.dll'
$filter = 'CallOrderTests.CallOrderI4I4_2'

function Invoke-Check([string]$name, [string[]]$arguments, [bool]$success, [string]$expected) {
	Write-Host "Checking $name"
	$output = & dotnet $runner @arguments 2>&1 | Out-String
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
Invoke-Check 'invalid stage type' @('-filter', $filter, '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.NotAStage') $false 'IR stage must be a non-abstract DirectIRTestStage'
Invoke-Check 'ambiguous selection' @('-filter', 'CallOrderTests.CallOrderI4I4', '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.SwapAddOperands') $false 'requires a filter selecting exactly one test method'
Invoke-Check 'unmatched selection' @('-filter', 'NoSuchDirectIRValidationTest', '-ir-stage', $assembly, 'Mosa.Tests.DirectIRValidation.SwapAddOperands') $false 'No unit tests matched'
foreach ($platform in @('x64', 'ARM32', 'ARM64')) {
	Invoke-Check "unsupported $platform execution" @('-platform', $platform, '-filter', $filter) $false "Bare-metal unit-test execution is not available for $platform"
}

Write-Host 'Direct IR validation passed.'
