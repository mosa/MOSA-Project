param([string]$OutputRoot = "/tmp/mosa-riscv64-ramfb-validation", [int]$CompilerThreads = 0)
$ErrorActionPreference = "Stop"
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $repository "Source/Mosa.BareMetal.Nova.RISCV64/Mosa.BareMetal.Nova.RISCV64.csproj"
$compilerProject = Join-Path $repository "Source/Mosa.Tool.Compiler/Mosa.Tool.Compiler.csproj"
$inputDirectory = Join-Path $repository "bin"
New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null

dotnet build $project --nologo -v:quiet
if ($LASTEXITCODE -ne 0) { throw "RISC-V Nova build failed" }
dotnet build $compilerProject --nologo -v:quiet
if ($LASTEXITCODE -ne 0) { throw "MOSA compiler build failed" }

$inputs = @(
	"Mosa.BareMetal.Nova.RISCV64.dll",
	"Mosa.BareMetal.Nova.dll",
	"System.Runtime.dll",
	"Mosa.Runtime.dll",
	"Mosa.Runtime.RISCV64.dll",
	"Mosa.DeviceSystem.dll",
	"Mosa.DeviceDriver.dll",
	"Mosa.FileSystem.dll",
	"Mosa.Kernel.BareMetal.dll",
	"Mosa.Kernel.BareMetal.Benchmark.dll",
	"Mosa.Kernel.BareMetal.RISCV64.dll",
	"Mosa.Network.dll",
	"Mosa.Network.API.dll",
	"Mosa.Windows.dll",
	"Mosa.Plug.Korlib.dll",
	"Mosa.Plug.Korlib.riscv64.dll"
) | ForEach-Object { Join-Path $inputDirectory $_ }
$compiler = Join-Path $inputDirectory "Mosa.Tool.Compiler.dll"
$threadArguments = @()
if ($CompilerThreads -gt 0) { $threadArguments = @("-threads", "$CompilerThreads") }
foreach ($optimization in @("0", "9")) {
	$image = Join-Path $OutputRoot "desktop-o$optimization.elf"
	$result = Join-Path $OutputRoot "desktop-o$optimization"
	& dotnet $compiler @inputs @threadArguments -platform RISCV64 -scanner -memory 256 -graphics ramfb `
		-bootoptions "ui=gui windowsdisplay=ramfb wallpaper=gradient serialdebug" "-o$optimization" -o $image
	if ($LASTEXITCODE -ne 0) { throw "RISC-V ramfb desktop link failed at -o$optimization" }
	& python3 (Join-Path $PSScriptRoot "RISCV64RamfbBoot.py") $image $result 256
	if ($LASTEXITCODE -ne 0) { Get-Content (Join-Path $result "serial.log") | Select-Object -Last 80; throw "RISC-V ramfb desktop probe failed at -o$optimization" }
	Write-Host "QEMU -o$optimization RISC-V ramfb desktop and screenshot probe passed"
}
