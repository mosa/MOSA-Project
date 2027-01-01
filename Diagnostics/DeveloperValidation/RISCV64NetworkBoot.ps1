param([string]$OutputRoot = "/tmp/mosa-riscv64-network-boot", [int[]]$Optimizations = @(0, 9))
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
	"Mosa.BareMetal.Nova.RISCV64.dll", "Mosa.BareMetal.Nova.dll", "System.Runtime.dll",
	"Mosa.Runtime.dll", "Mosa.Runtime.RISCV64.dll", "Mosa.DeviceSystem.dll",
	"Mosa.DeviceDriver.dll", "Mosa.FileSystem.dll", "Mosa.Kernel.BareMetal.dll",
	"Mosa.Kernel.BareMetal.Benchmark.dll", "Mosa.Kernel.BareMetal.RISCV64.dll",
	"Mosa.Network.dll", "Mosa.Network.API.dll", "Mosa.Windows.dll",
	"Mosa.Plug.Korlib.dll", "Mosa.Plug.Korlib.riscv64.dll"
) | ForEach-Object { Join-Path $inputDirectory $_ }
$compiler = Join-Path $inputDirectory "Mosa.Tool.Compiler.dll"
foreach ($optimization in $Optimizations) {
	$image = Join-Path $OutputRoot "network-o$optimization.elf"
	$log = Join-Path $OutputRoot "network-o$optimization.log"
	$map = Join-Path $OutputRoot "network-o$optimization.map"
	& dotnet $compiler @inputs -platform RISCV64 -scanner -base 2149580800 `
		-s Compiler.InitialStackAddress=2281701376 -s CompilerDebug.MapFile=$map `
		-s Launcher.PlugKernel=false -s Launcher.PlugKorlib=false `
		-bootoptions "ui=console virtio=mmio virtio-dma=coherent network-probe=1 serialdebug" "-o$optimization" -o $image
	if ($LASTEXITCODE -ne 0) { throw "RISC-V network link failed at -o$optimization" }
	Remove-Item -LiteralPath $log -Force -ErrorAction SilentlyContinue
	& python3 (Join-Path $PSScriptRoot "RISCV64NetworkBoot.py") $image $log
	if ($LASTEXITCODE -ne 0) { Get-Content $log | Select-Object -Last 120; throw "RISC-V network probe failed at -o$optimization" }
	Write-Host "QEMU -o$optimization RISC-V VirtIO-MMIO DHCP/ARP/ping/DNS/UDP passed"
}
