param(
	[string]$OutputRoot = "/tmp/mosa-riscv64-managed-boot"
)

$ErrorActionPreference = "Stop"
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $PSScriptRoot "RISCV64ManagedBoot/RISCV64ManagedBoot.csproj"
$inputDirectory = Join-Path $repository "Diagnostics/bin"
New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null

dotnet build $project --nologo -v:quiet
if ($LASTEXITCODE -ne 0) { throw "RISC-V managed boot build failed" }
dotnet build (Join-Path $repository "Source/Mosa.Tool.Compiler/Mosa.Tool.Compiler.csproj") --nologo -v:quiet
if ($LASTEXITCODE -ne 0) { throw "MOSA compiler build failed" }

$inputs = @(
	(Join-Path $inputDirectory "Mosa.Runtime.RISCV64.dll"),
	(Join-Path $inputDirectory "Mosa.Plug.Korlib.dll"),
	(Join-Path $inputDirectory "Mosa.Plug.Korlib.riscv64.dll"),
	(Join-Path $inputDirectory "RISCV64ManagedBoot.dll")
)
$compiler = Join-Path $repository "bin/Mosa.Tool.Compiler.dll"
foreach ($optimization in @("0", "9")) {
	$image = Join-Path $OutputRoot "boot-o$optimization.elf"
	$log = Join-Path $OutputRoot "qemu-o$optimization.log"
	$map = Join-Path $OutputRoot "boot-o$optimization.map"
	& dotnet $compiler @inputs -platform RISCV64 -scanner -base 2149580800 `
		-s Compiler.InitialStackAddress=2281701376 -s CompilerDebug.MapFile=$map `
		-s Launcher.PlugKernel=false -s Launcher.PlugKorlib=false "-o$optimization" -o $image
	if ($LASTEXITCODE -ne 0) { throw "RISC-V managed link failed at -o$optimization" }

	Remove-Item -LiteralPath $log, "$log.err" -Force -ErrorAction SilentlyContinue
	$process = Start-Process qemu-system-riscv64 -ArgumentList @('-M','virt','-m','128M','-smp','1','-display','none','-serial','stdio','-no-reboot','-kernel',$image) -RedirectStandardOutput $log -RedirectStandardError "$log.err" -PassThru
	$exited = $process.WaitForExit(15000)
	if (-not $exited) {
		$process.Kill()
		$process.WaitForExit()
		throw "RISC-V managed boot timed out at -o$optimization"
	}

	$content = Get-Content -Raw $log
	$messages = ([regex]::Matches($content, '(?m)^MOSA-RV64-MANAGED\r?$')).Count
	Write-Host "QEMU -o$optimization exit: $($process.ExitCode); managed messages: $messages"
	if ($process.ExitCode -ne 0 -or $messages -ne 1) {
		Get-Content $log | Select-Object -Last 40
		throw "RISC-V managed boot failed at -o$optimization"
	}
}
