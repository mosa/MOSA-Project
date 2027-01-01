param([string]$OutputRoot = "/tmp/mosa-riscv64-block-boot", [string]$DiskImage = "", [int[]]$Optimizations = @(0, 9))
$ErrorActionPreference = "Stop"
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $PSScriptRoot "RISCV64BlockBoot/RISCV64BlockBoot.csproj"
$inputDirectory = Join-Path $repository "Diagnostics/bin"
New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null
if ([string]::IsNullOrWhiteSpace($DiskImage)) { $DiskImage = Join-Path $OutputRoot "block.img" }
if (-not (Test-Path $DiskImage)) {
	& python3 (Join-Path $PSScriptRoot "RISCV64CreateBlockImage.py") $DiskImage
	if ($LASTEXITCODE -ne 0) { throw "RISC-V block fixture generation failed" }
}

dotnet build $project --nologo -v:quiet
if ($LASTEXITCODE -ne 0) { throw "RISC-V block probe build failed" }
dotnet build (Join-Path $repository "Source/Mosa.Tool.Compiler/Mosa.Tool.Compiler.csproj") --nologo -v:quiet
if ($LASTEXITCODE -ne 0) { throw "MOSA compiler build failed" }
Copy-Item (Join-Path $repository "bin/Mosa.Plug.Korlib.dll") (Join-Path $inputDirectory "Mosa.Plug.Korlib.dll") -Force
Copy-Item (Join-Path $repository "bin/Mosa.Plug.Korlib.riscv64.dll") (Join-Path $inputDirectory "Mosa.Plug.Korlib.riscv64.dll") -Force

$inputs = @(
	(Join-Path $inputDirectory "RISCV64BlockBoot.dll"),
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
	$log = Join-Path $OutputRoot "qemu-o$optimization.log"
	$map = Join-Path $OutputRoot "boot-o$optimization.map"
	& dotnet $compiler @inputs -platform RISCV64 -scanner -base 2149580800 `
		-s Compiler.InitialStackAddress=2281701376 -s CompilerDebug.MapFile=$map `
		-s Launcher.PlugKernel=false -s Launcher.PlugKorlib=false `
		-bootoptions "virtio=mmio virtio-dma=coherent serialdebug" "-o$optimization" -o $image
	if ($LASTEXITCODE -ne 0) { throw "RISC-V block link failed at -o$optimization" }
	Remove-Item -LiteralPath $log -Force -ErrorAction SilentlyContinue
	& python3 (Join-Path $PSScriptRoot "RISCV64BlockBoot.py") $image $DiskImage $log
	if ($LASTEXITCODE -ne 0) { Get-Content $log | Select-Object -Last 100; throw "RISC-V block probe failed at -o$optimization" }
	Write-Host "QEMU -o$optimization read-only VirtIO block, partition, and FAT validation passed"
}
