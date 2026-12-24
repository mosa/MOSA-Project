# Repackaging QEMU on Windows

The `reduce-qemu.bat` launcher runs the PowerShell repackager and keeps the
results visible until a key is pressed. With no arguments it downloads
`https://qemu.weilnetz.de/w64/qemu-w64-setup-20261218.exe` into `%TEMP%\MOSA`.
It does not search machine-specific installer directories. The launcher works
from any working directory and uses Windows PowerShell 5.1 or later without
changing the saved execution policy.

To specify a local installer and output path (without pausing):

```bat
Tools\reduce-qemu.bat "C:\Downloads\qemu-w64-setup-20261218.exe" "C:\Temp\mosa-qemu"
```

PowerShell can also run the implementation directly, using positional or named
parameters. Direct invocation never pauses and returns a nonzero exit code on
failure:

```powershell
.\Tools\reduce-qemu.ps1 -Installer "C:\Downloads\qemu-w64-setup-20261218.exe" -OutputDirectory "C:\Temp\mosa-qemu"
```

The default output is `Tools\qemu`. The script builds and validates the reduced
package in `Tools\qemu.staging` before replacing the bundled directory completely,
so obsolete files are removed rather than mixed with the new version. It briefly
renames the old directory to `Tools\qemu.previous`, restores it if publication
fails, and deletes that backup after successful replacement. Close running QEMU
instances before updating. Existing `.staging` or `.previous` paths block the
operation so failed runs can be inspected safely. Download or validation failures
leave the current installation untouched. Custom output directories must not
already exist; only the bundled `Tools\qemu` directory can be replaced.

The package keeps only the i386, x86_64, ARM32, and AArch64 system emulators,
`qemu-img` (used for VMDK/VDI conversion), runtime DLLs, BIOS/UEFI firmware for
these targets, VGA/network boot ROMs, keyboard maps, and redistribution notices.
Other architectures, console-less `*w.exe` variants, guest agents, storage utilities,
documentation, installer files, and optional EGL/Vulkan renderer DLLs are not
included. GTK and its transitive DLLs must remain: the emulator executables
import them even when MOSA selects SDL or a headless display. This reduced bundle
is intended for MOSA's SDL/headless modes, not EGL/Vulkan rendering.

Required BIOS, x64/AArch64 UEFI firmware, and license files are checked, and each
executable must pass `--version` within ten seconds before the staging directory
is published. Failures return a nonzero exit code and leave staging files
available for inspection.

The December 18 installer supplies QEMU 11.2.0. Upstream EDK2 dropped 32-bit
firmware builds, so current QEMU packages no longer ship `edk2-i386-code.fd` or
`edk2-arm-code.fd`.

When ARM32 firmware is missing, the script downloads
`https://qemu.weilnetz.de/w64/2026/qemu-w64-setup-20260811.exe` into `%TEMP%\MOSA`
and adds its matched `edk2-arm-code.fd` and `edk2-arm-vars.fd` to the reduced
package. Its notices are retained separately as
`share\edk2-arm-20260811-licenses.txt`, without overwriting the current EDK2
license. This legacy ARM32 firmware is no longer maintained upstream. A failed
download or missing legacy firmware prevents publication. Installers already
containing both ARM32 images retain their own images without this download.

The retained firmware was verified to reach the UEFI shell on the December 11
ARM emulator using `-machine virt -cpu cortex-a15`. Use a writable per-VM copy
of the variable template for the second pflash drive; keep the code image
read-only and preserve the original variable template.

All four emulators remain included. Missing i386 UEFI firmware still produces
an explicit warning; the ARM32 fallback does not restore x86 UEFI support.
