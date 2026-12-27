# Limine assets

`BOOTX64.EFI` and `BOOTAA64.EFI` are the unmodified x64 and ARM64 UEFI
executables from the Limine `v4.x-branch-binary` distribution at commit
`c93da495943c567340b7e128ae5f4fc5eaf17f43`. Their Git blob IDs are
`92cab031c0645e86324fca125fffbb70de8f18d0` and
`0a0ce3999600707bb3691238b4e157ce128ccaa6`. The corresponding
distribution license is in `LICENSE`.

The launcher currently uses Limine v12.12.0 for x86 BIOS and x64 BIOS and
UEFI images. `limine-v12-bios.sys` and `BOOTX64-v12.EFI` are unmodified files
from the official v12.12.0 binary release. The BIOS installer payload
`limine-v12-bios-hdd.bin` was extracted byte-for-byte from that release's
`limine-bios-hdd.h`; its SHA-256 is
`66d52c3c200eeb849c110c52f4ced196d8265c86a493e99200e42fad33f4ea91`.
The associated notices are in `LICENSE-v12` and `3RDPARTY-v12.md`.

The launcher retains v4 for ARM64 UEFI pending further work. ARM64 requires
additional MMIO mappings for v12's base-revision 6. The experimental ARM64
boot probe reports completion over the QEMU virt PL011 UART; it is not a
host-driven unit-test guest.
