param([string]$OutputRoot = "/tmp/mosa-riscv64-nova-boot", [switch]$CaptureDeviceTree)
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
foreach ($optimization in @("0", "9")) {
	$image = Join-Path $OutputRoot "boot-o$optimization.elf"
	$log = Join-Path $OutputRoot "qemu-o$optimization.log"
	$map = Join-Path $OutputRoot "boot-o$optimization.map"
	& dotnet $compiler @inputs -platform RISCV64 -scanner `
		-s CompilerDebug.MapFile=$map -bootoptions ui=console "-o$optimization" -o $image
	if ($LASTEXITCODE -ne 0) { throw "RISC-V Nova link failed at -o$optimization" }
	if ($CaptureDeviceTree -and $optimization -eq "0") {
		$dtb = Join-Path $OutputRoot "opensbi-o0.dtb"
		& python3 (Join-Path $PSScriptRoot "RISCV64CaptureDeviceTree.py") $image $map $dtb
		if ($LASTEXITCODE -ne 0) { throw "RISC-V OpenSBI DTB capture failed" }
		Write-Host "Set MOSA_RISCV64_DTB=$dtb for the OpenSBI reservation host test"
	}
	Remove-Item -LiteralPath $log -Force -ErrorAction SilentlyContinue
	& python3 (Join-Path $PSScriptRoot "RISCV64NovaBoot.py") $image $log
	if ($LASTEXITCODE -ne 0) { Get-Content $log | Select-Object -Last 60; throw "RISC-V Nova probe failed at -o$optimization" }
	Write-Host "QEMU -o$optimization Nova shell and poweroff probe passed"
}
