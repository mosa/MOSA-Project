# Limine assets

`BOOTX64.EFI` is the unmodified x64 UEFI executable from the Limine
`v4.x-branch-binary` distribution at commit
`c93da495943c567340b7e128ae5f4fc5eaf17f43`. Its Git blob ID is
`92cab031c0645e86324fca125fffbb70de8f18d0`. The corresponding
distribution license is in `LICENSE`.

The launcher embeds this executable and places it at `EFI\BOOT\BOOTX64.EFI`
on the x64 UEFI image's EFI System Partition. That path uses Limine's
native protocol. The existing BIOS `limine.sys` and Multiboot2 deployment
code predate this UEFI asset and have not been replaced.
