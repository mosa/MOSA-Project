param(
	[string]$OutputRoot = "/tmp/mosa-riscv64-managed-probe"
)

$ErrorActionPreference = "Stop"
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $PSScriptRoot "RISCV64ManagedProbe/RISCV64ManagedProbe.csproj"
$inputDirectory = Join-Path $repository "Diagnostics/bin"
$probe = Join-Path $inputDirectory "RISCV64ManagedProbe.dll"
$plugs = Join-Path $inputDirectory "Mosa.Plug.Korlib.dll"
$riscvPlugs = Join-Path $inputDirectory "Mosa.Plug.Korlib.riscv64.dll"
$compiler = Join-Path $repository "bin/Mosa.Tool.Compiler.dll"
New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null

dotnet build $project --nologo -v:quiet
if ($LASTEXITCODE -ne 0) { throw "RISC-V managed probe build failed" }
Copy-Item (Join-Path $repository "bin/Mosa.Plug.Korlib.dll") $plugs -Force
Copy-Item (Join-Path $repository "bin/Mosa.Plug.Korlib.riscv64.dll") $riscvPlugs -Force

dotnet build (Join-Path $repository "Source/Mosa.Tool.Compiler/Mosa.Tool.Compiler.csproj") --nologo -v:quiet
if ($LASTEXITCODE -ne 0) { throw "MOSA compiler build failed" }

foreach ($optimization in @("0", "9")) {
	foreach ($method in @("Smoke::Add", "Smoke::AtomicAdd32", "Smoke::AtomicAdd64", "Smoke::AtomicCompareExchange32", "Smoke::AtomicCompareExchange64", "Smoke::Throw", "Smoke::Finally", "Smoke::ReadMstatus", "Smoke::Stop")) {
		$log = Join-Path $OutputRoot "$($method.Replace(':', '_'))-o$optimization.log"
		& dotnet $compiler $probe $plugs $riscvPlugs -platform RISCV64 -compile-filter $method "-o$optimization" `
			-s Launcher.PlugKernel=false -s Launcher.PlugKorlib=false *> $log
		$exitCode = $LASTEXITCODE
		$content = Get-Content -Raw $log
		if ($exitCode -ne 0 -or $content -notmatch 'Compile-only mode: 1 method\(s\)' -or $content -match 'Exception:|Stopped') {
			Get-Content $log | Select-Object -Last 60
			throw "RISC-V managed compilation failed for $method at -o$optimization"
		}
		Write-Host "Passed $method at -o$optimization"
	}
}
