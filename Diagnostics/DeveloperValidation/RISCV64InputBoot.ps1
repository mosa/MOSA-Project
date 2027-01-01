param([string]$OutputRoot = "/tmp/mosa-riscv64-input-boot", [int[]]$Optimizations = @(0, 9))
$ErrorActionPreference = "Stop"
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $PSScriptRoot "RISCV64InputBoot/RISCV64InputBoot.csproj"
$inputDirectory = Join-Path $repository "Diagnostics/bin"
New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null

dotnet build $project --nologo -v:quiet
if ($LASTEXITCODE -ne 0) { throw "RISC-V input probe build failed" }
dotnet build (Join-Path $repository "Source/Mosa.Tool.Compiler/Mosa.Tool.Compiler.csproj") --nologo -v:quiet
if ($LASTEXITCODE -ne 0) { throw "MOSA compiler build failed" }
Copy-Item (Join-Path $repository "bin/Mosa.Plug.Korlib.dll") (Join-Path $inputDirectory "Mosa.Plug.Korlib.dll") -Force
Copy-Item (Join-Path $repository "bin/Mosa.Plug.Korlib.riscv64.dll") (Join-Path $inputDirectory "Mosa.Plug.Korlib.riscv64.dll") -Force

$inputs = @(
	(Join-Path $inputDirectory "RISCV64InputBoot.dll"),
	(Join-Path $inputDirectory "System.Runtime.dll"),
	(Join-Path $inputDirectory "Mosa.Runtime.dll"),
	(Join-Path $inputDirectory "Mosa.Runtime.RISCV64.dll"),
	(Join-Path $inputDirectory "Mosa.DeviceSystem.dll"),
	(Join-Path $inputDirectory "Mosa.DeviceDriver.dll"),
	(Join-Path $inputDirectory "Mosa.FileSystem.dll"),
	(Join-Path $inputDirectory "Mosa.Kernel.BareMetal.dll"),
	(Join-Path $inputDirectory "Mosa.Kernel.BareMetal.Benchmark.dll"),
	(Join-Path $inputDirectory "Mosa.Kernel.BareMetal.RISCV64.dll"),
	(Join-Path $inputDirectory "Mosa.Plug.Korlib.dll"),
	(Join-Path $inputDirectory "Mosa.Plug.Korlib.riscv64.dll")
)
$compiler = Join-Path $repository "bin/Mosa.Tool.Compiler.dll"
foreach ($optimization in $Optimizations) {
	$image = Join-Path $OutputRoot "boot-o$optimization.elf"
	$result = Join-Path $OutputRoot "o$optimization"
	$map = Join-Path $OutputRoot "boot-o$optimization.map"
	& dotnet $compiler @inputs -platform RISCV64 -scanner -base 2149580800 `
		-s Compiler.InitialStackAddress=2281701376 -s CompilerDebug.MapFile=$map `
		-s Launcher.PlugKernel=false -s Launcher.PlugKorlib=false `
		-bootoptions "virtio=mmio virtio-dma=coherent serialdebug" "-o$optimization" -o $image
	if ($LASTEXITCODE -ne 0) { throw "RISC-V input link failed at -o$optimization" }
	& python3 (Join-Path $PSScriptRoot "RISCV64InputBoot.py") $image $result
	if ($LASTEXITCODE -ne 0) { Get-Content (Join-Path $result "serial.log") | Select-Object -Last 100; throw "RISC-V input probe failed at -o$optimization" }
	Write-Host "QEMU -o$optimization VirtIO keyboard and mouse input passed"
}
