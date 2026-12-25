# Limine assets

`BOOTX64.EFI` and `BOOTAA64.EFI` are the unmodified x64 and ARM64 UEFI
executables from the Limine `v4.x-branch-binary` distribution at commit
`c93da495943c567340b7e128ae5f4fc5eaf17f43`. Their Git blob IDs are
`92cab031c0645e86324fca125fffbb70de8f18d0` and
`0a0ce3999600707bb3691238b4e157ce128ccaa6`. The corresponding
distribution license is in `LICENSE`.

The launcher embeds the matching executable at `EFI\BOOT\BOOTX64.EFI` or
`EFI\BOOT\BOOTAA64.EFI` on x64 or ARM64 UEFI images. Both use Limine's native
protocol. ARM64 images request the same Limine framebuffer response used for
GOP-backed x64 displays, but currently require an application-provided
`LimineInitialize` entry because standard ARM64 boot and memory initialization
is not implemented. The experimental ARM64 boot probe reports completion over
the QEMU virt PL011 UART; it is not a host-driven unit-test guest. The existing
BIOS `limine.sys` and Multiboot2 deployment code predate these UEFI assets and
have not been replaced.
