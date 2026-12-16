# x64 UEFI managed boot

This is a minimal x64 boot milestone, not the normal MOSA kernel startup.
The managed Limine entry validates the memory-map and framebuffer responses,
displays `MOSA X64 MANAGED BOOT OK` on the framebuffer and COM1, and halts.
It retains Limine's mappings, stack, and bootloader memory; it does not start
the normal allocator, paging setup, interrupts, scheduler, drivers, or TestWorld
application. The UEFI path currently supports x64 only, uses Limine's native
protocol, and uses higher-half ELF64 at `0xffffffff80000000`. The BIOS path
remains Multiboot2; the x86 BIOS path is unchanged.

On Windows, build the solution with a .NET 10 SDK or newer, then run:

```powershell
dotnet build Source\Mosa.sln
.\Tests\Test-Harness-Tools\X64UefiBoot\Run.ps1
.\Tests\Test-Harness-Tools\X64UefiBoot\Run.ps1 -Optimization 1
```

The test uses the repository's QEMU and EDK2 firmware, builds a fresh GPT
disk image, checks the ELF entry and aligned writable Limine requests, and
runs QEMU with a bounded timeout. It requires the exact serial marker and
compares every scaled pixel of the framebuffer message independently. It
removes its temporary image and terminates only its own QEMU process.
Use `-TimeoutSeconds` to adjust the boot timeout.

To create and inspect an image manually from the repository root:

```powershell
dotnet bin\Mosa.Tool.Launcher.Console.dll bin\Mosa.BareMetal.TestWorld.x64.dll -x64 -o0 -check -uefi -autolaunch-off -o kernel.bin -image disk.img
Tools\qemu\qemu-system-x86_64.exe -machine q35 -m 256 -no-reboot -serial stdio -drive if=pflash,format=raw,readonly=on,file=Tools\qemu\share\edk2-x86_64-code.fd -drive format=raw,file=disk.img
```

The launcher creates a GPT image containing a FAT EFI System Partition,
`EFI\BOOT\BOOTX64.EFI`, Limine configuration, and the compiled kernel.
An unspecified UEFI disk size defaults to 64 MiB. The native Limine v4
loader and its exact provenance are documented in `Tools\limine\README.md`.
`-uefi` selects the higher-half ELF64 layout regardless of the configured
base and linker format. The existing `-test` launcher mode looks for the
normal TestWorld `##PASS##` marker and is not appropriate for this milestone.

Disable Secure Boot: the bundled loader is not signed for it. If the marker
does not appear, inspect COM1 output for a missing memory map or unsupported
framebuffer, and confirm the firmware and QEMU paths. A serial success marker
is emitted only after the framebuffer renderer completes. QEMU success does
not establish physical-hardware support; do not write an image to a physical
device without separately verifying the device and boot requirements.
