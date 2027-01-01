param(
	[string]$OutputRoot = "/tmp/mosa-riscv64-boot-probe"
)

$ErrorActionPreference = "Stop"
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $PSScriptRoot "RISCV64BootProbe/RISCV64BootProbe.csproj"
$image = Join-Path $OutputRoot "boot.elf"
$log = Join-Path $OutputRoot "qemu.log"
New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null

dotnet run --project $project -- $image
if ($LASTEXITCODE -ne 0) { throw "RISC-V probe build failed" }

Remove-Item -LiteralPath $log, "$log.err" -Force -ErrorAction SilentlyContinue
$process = Start-Process qemu-system-riscv64 -ArgumentList @('-M','virt','-m','128M','-smp','1','-display','none','-serial','stdio','-no-reboot','-kernel',$image) -RedirectStandardOutput $log -RedirectStandardError "$log.err" -PassThru
$exited = $process.WaitForExit(15000)
if (-not $exited) {
	$process.Kill()
	$process.WaitForExit()
	throw "RISC-V boot probe timed out"
}
$exitCode = $process.ExitCode
$content = Get-Content -Raw $log
$messages = ([regex]::Matches($content, '(?m)^MOSA-RV64\r?$')).Count
Write-Host "QEMU exit: $exitCode; MOSA-RV64 messages: $messages"
if ($exitCode -ne 0 -or $messages -ne 1) {
	Get-Content $log | Select-Object -Last 40
	throw "RISC-V boot probe failed"
}
