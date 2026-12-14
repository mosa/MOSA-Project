param(
	[ValidateRange(0, 9)][int]$Optimization = 2,
	[string]$OutputRoot = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
Set-Location $root
$buildProperties = @()
$runtimeSettings = @()
$bin = Join-Path $root 'bin'
if (![string]::IsNullOrWhiteSpace($OutputRoot)) {
	$output = [System.IO.Path]::GetFullPath($OutputRoot)
	$bin = Join-Path $output 'bin'
	$intermediate = Join-Path $output 'obj'
	$runtime = Join-Path $output 'runtime'
	New-Item -ItemType Directory -Force -Path $bin, $runtime | Out-Null
	$buildProperties = @("-p:MosaOutputPath=$bin", "-p:MosaIntermediateRoot=$intermediate")
	$runtimeSettings = @('-s', "DefaultFolder=$runtime", '-s', "TemporaryFolder=$runtime", '-s', "Image.Folder=$runtime")
}

$projects = @(
	'Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.x86\Mosa.Plug.Korlib.x86.csproj',
	'Tests\Test-Harness-Tools\DeveloperValidation\PitTimerProbe\PitTimerProbe.csproj'
)
foreach ($project in $projects) {
	& dotnet build (Join-Path $root $project) -m:1 @buildProperties --nologo -v quiet
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$launcher = Join-Path $bin 'Mosa.Tool.Launcher.Console.dll'
$image = Join-Path $bin 'PitTimerProbe.dll'
$output = & dotnet $launcher $image -cores 2 "-o$Optimization" -check -test -timeout 30 -bootoptions serialdebug @runtimeSettings 2>&1 | Out-String
$exitCode = $LASTEXITCODE
if ($exitCode -ne 0 -or !$output.Contains('PIT probe: checks passed') -or !$output.Contains('Test Result: PASSED')) {
	Write-Host $output
	throw "PIT timer validation failed with exit code $exitCode."
}
$output -split "`n" | Where-Object { $_ -match 'PIT probe:|Test Result:' } | Write-Host
