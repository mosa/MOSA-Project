# Verifies Limine framebuffer and boot-memory selection, AP claims, SMP startup, and inactive scheduler SVCs over PL011.
# This is not the host-driven unit-test suite, full kernel initialization, or managed scheduling on APs.
# NegativeFramebuffer checks that a missing framebuffer still runs independent memory, SMP, arithmetic, and SVC checks.
param(
	[ValidateRange(0, 9)][int]$Optimization = 0,
	[string]$OutputRoot,
	[switch]$NegativeFramebuffer
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$output = if ($OutputRoot) { [IO.Path]::GetFullPath($OutputRoot) } else { Join-Path $root 'artifacts\arm64-boot-probe' }
New-Item -ItemType Directory -Force $output | Out-Null
$env:TEMP = $output
$env:TMP = $output
$buildOutput = Join-Path $output 'bin'
$intermediate = Join-Path $output 'obj'

$projects = @(
	'Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj',
	'Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj',
	'Source\Mosa.Plug.Korlib.ARM64\Mosa.Plug.Korlib.ARM64.csproj',
	'Diagnostics\DeveloperValidation\ARM64BootProbe\ARM64BootProbe.csproj'
)
foreach ($project in $projects) {
	& dotnet build $project --nologo -v quiet "-p:OutputPath=$buildOutput" "-p:MosaIntermediateRoot=$intermediate"
	if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

$app = Join-Path $buildOutput 'ARM64BootProbe.dll'
$launcher = Join-Path $buildOutput 'Mosa.Tool.Launcher.Console.dll'
$graphics = if ($NegativeFramebuffer) { 'none' } else { 'ramfb' }
& dotnet $launcher $app -arm64 -uefi -img "-o$Optimization" -scanner -check -test -serial-output-all -network none -timeout 30 -cores 4 `
	-s "Emulator.Graphics=$graphics" -s "DefaultFolder=$output" -s "TemporaryFolder=$output" -s "Image.Folder=$output" | Tee-Object -Variable launcherOutput
$exitCode = $LASTEXITCODE
$outputText = $launcherOutput -join "`n"
if ($launcherOutput -match 'Missing Code Transformation:') { throw 'ARM64 boot probe compiled with missing transformations.' }
if ($NegativeFramebuffer) {
	if ($exitCode -eq 0 -or $outputText -notmatch '(?s)FB RESPONSE NULL.*FB FAIL.*MEMORY SELECTION OK.*BOOT MAP OK.*ALLOC OK.*AP CLAIMS OK.*PHYSICAL MEMORY OK.*BACKED PAGES OK.*SMP 4.*ARITHMETIC OK.*SVC 0.*SVC 1.*SVC 2.*SVC 3.*SVC 4.*HIGH PAGE OK.*##FAIL##') {
		throw 'ARM64 framebuffer negative control did not report failure and complete independent checks.'
	}
	Write-Host 'ARM64 framebuffer negative control passed.'
} else {
	if ($exitCode -ne 0) { throw 'ARM64 boot probe failed.' }
	if ($outputText -notmatch '(?s)FB OK.*MEMORY SELECTION OK.*BOOT MAP OK.*ALLOC OK.*AP CLAIMS OK.*PHYSICAL MEMORY OK.*BACKED PAGES OK.*SMP 4.*ARITHMETIC OK.*SVC 0.*SVC 1.*SVC 2.*SVC 3.*SVC 4.*HIGH PAGE OK.*##PASS##') {
		throw 'ARM64 boot probe did not validate the framebuffer, memory, AP claims, arithmetic, four processors, and all scheduler SVCs.'
	}
}
