param(
	[string]$CompileFilter = 'CallOrderTests::CallOrderI4I4_2',
	[string]$TestFilter = 'CallOrderTests.CallOrderI4I4_2',
	[ValidateRange(0, 9)][int]$Optimization = 0,
	[ValidateSet('x86', 'x64', 'ARM32')][string[]]$Platforms = @('x86'),
	[string]$OutputRoot = '',
	[string]$IRStageAssembly = '',
	[string]$IRStageType = '',
	[switch]$CompileOnly
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
Set-Location $root

if ([string]::IsNullOrWhiteSpace($CompileFilter) -or (!$CompileOnly -and [string]::IsNullOrWhiteSpace($TestFilter))) {
	throw 'Filters must not be empty.'
}
if ($Platforms.Count -eq 0) {
	throw 'Select at least one compile platform.'
}

$hasStageAssembly = ![string]::IsNullOrWhiteSpace($IRStageAssembly)
$hasStageType = ![string]::IsNullOrWhiteSpace($IRStageType)
if ($hasStageAssembly -ne $hasStageType -or ($CompileOnly -and $hasStageAssembly)) {
	throw 'IRStageAssembly and IRStageType must be provided together, without CompileOnly.'
}

$buildProperties = @()
$bin = Join-Path $root 'bin'
$runtimeSettings = @()
if (![string]::IsNullOrWhiteSpace($OutputRoot)) {
	$output = [System.IO.Path]::GetFullPath($OutputRoot)
	$bin = Join-Path $output 'bin'
	$intermediate = Join-Path $output 'obj'
	$runtime = Join-Path $output 'runtime'
	New-Item -ItemType Directory -Force -Path $bin, $runtime | Out-Null
	$buildProperties = @("-p:MosaOutputPath=$bin", "-p:MosaIntermediateRoot=$intermediate")
	$runtimeSettings = @('-s', "DefaultFolder=$runtime", '-s', "TemporaryFolder=$runtime", '-s', "Image.Folder=$runtime")
}

$platformsToBuild = @($Platforms | ForEach-Object {
	switch ($_) {
		'x86' { 'x86' }
		'x64' { 'x64' }
		'ARM32' { 'ARM32' }
	}
} | Select-Object -Unique)
$projects = @('Mosa.Tool.Compiler', 'Mosa.Plug.Korlib')
foreach ($platform in $platformsToBuild) {
	$projects += "Mosa.BareMetal.TestWorld.$platform", "Mosa.Plug.Korlib.$platform"
}
if (!$CompileOnly) {
	$projects += 'Mosa.UnitTests.BareMetal.x86', 'Mosa.Utility.UnitTests'
	if ($platformsToBuild -notcontains 'x86') {
		$projects += 'Mosa.Plug.Korlib.x86'
	}
}

foreach ($project in $projects) {
	$path = Join-Path (Join-Path (Join-Path $root 'Source') $project) "$project.csproj"
	& dotnet build $path @buildProperties --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

foreach ($platform in $platformsToBuild) {
	$inputFile = Join-Path $bin "Mosa.BareMetal.TestWorld.$platform.dll"
	$compiler = Join-Path $bin 'Mosa.Tool.Compiler.dll'
	& dotnet $compiler $inputFile -platform $platform "-o$Optimization" -check -compile-filter $CompileFilter @runtimeSettings
	if ($LASTEXITCODE -ne 0) { throw "Compile check failed: $platform" }
}

if (!$CompileOnly) {
	$runner = Join-Path $bin 'Mosa.Utility.UnitTests.dll'
	$stageArguments = @()
	if ($hasStageAssembly) {
		$stageArguments = @('-ir-stage', [System.IO.Path]::GetFullPath($IRStageAssembly), $IRStageType)
	}
	& dotnet $runner -filter $TestFilter "-o$Optimization" -check @stageArguments @runtimeSettings
	if ($LASTEXITCODE -ne 0) { throw 'x86 execution tests failed.' }
}

Write-Host 'Quick validation passed.'
