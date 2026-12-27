# Dell OptiPlex 780: hardware and device specifications

Specifications describe this machine's observed configuration, not every
OptiPlex 780 configuration.

## Hardware and firmware

| Item | Observed value |
| --- | --- |
| Manufacturer / product | Dell Inc. / OptiPlex 780 |
| Motherboard manufacturer / model / version | Dell Inc. / 0DFRFW / A01 |
| BIOS vendor / version | Dell Inc. / A15 |
| BIOS release date | 08/06/2013 |
| SMBIOS system version | Unavailable |
| Processor | Intel; SMBIOS model unavailable; family code 191 (0xBF) |
| Processor socket | CPU |
| Firmware-reported processor speed | Current 2933 MHz; maximum 5200 MHz |
| CPU topology | 2 physical cores, 2 logical processors, 1 thread per core |
| Processor availability | Firmware reported 2 enabled processors among 8 entries; x86 boot had 1 online, x64 boot had 2 online |
| Per-core cache | L1 data 32 KiB, L1 instruction 32 KiB; L2 unavailable |
| ACPI PM timer | 3,579,545 Hz, 24-bit counter, I/O port 2056 |
| Display modes | See observed display mode results and x64 BIOS mode list below |

### Observed display mode results

| Boot architecture | Requested mode | Selected mode | Result |
| --- | --- | --- | --- |
| x86 (32-bit), BIOS | 1024 x 768 | 1024 x 768 | Booted; desktop frame presented |
| x64 (64-bit), BIOS | Automatic | 1024 x 768 | Booted; desktop frame presented |
| Unrecorded | 1280 x 1024 | 1280 x 1024 | Firmware accepted request |
| Unrecorded | 1680 x 1050 | 1024 x 768 | Fell back with the observed display connection |

The x86 boot did not report a firmware mode list. The x64 BIOS boot reported 14
mode entries across seven resolutions. These are firmware modes exposed and
filtered by the bootloader, not a verified list of monitor-supported timings.

| Resolution | Bits per pixel |
| --- | --- |
| 640 x 480 | 16, 32 |
| 800 x 600 | 16, 32 |
| 848 x 480 | 16, 32 |
| 1024 x 768 | 16, 32 |
| 1280 x 1024 | 16, 32 |
| 1600 x 1200 | 16, 32 |
| 1920 x 1440 | 16, 32 |

The SMBIOS processor model and CPU package identity were unavailable. Processor
speeds are firmware-reported values, not measurements. Chassis variant and disk
configuration have not been established.

### Firmware-reported memory devices

| Locator | Capacity | Type | Form factor | Rated speed | Part number |
| --- | ---: | --- | --- | ---: | --- |
| DIMM_1 | 2 GiB | DDR3 | DIMM | 1066 MT/s | NT2GC64B8HC0NF-CG |
| DIMM_2 | 2 GiB | DDR3 | DIMM | 1066 MT/s | HMT125U6BFR8C-H9 |

### Observed x64 processor topology

The x64 boot brought both processors online. APIC IDs and cache sizes are from
that boot; package and core-type information were unavailable.

| Scheduling slot | APIC ID | Core | Threads per core | L1 data | L1 instruction | L2 |
| ---: | ---: | ---: | ---: | ---: | ---: | --- |
| 0 | 0 | 0 | 1 | 32 KiB | 32 KiB | Unavailable |
| 1 | 1 | 1 | 1 | 32 KiB | 32 KiB | Unavailable |

For matching PCI vendor and device IDs, the provided device inventory identifies
an Intel Q45 host bridge (8086:2E10), GMA 4500 integrated graphics (8086:2E12),
and an Intel 82567LM-3 Gigabit Ethernet controller (8086:10DE). These descriptions
identify the device IDs, not an independently verified board or machine variant.

## PCI inventory

20 devices. BDF, IDs, class/subclass/programming interface, revision and subsystem
IDs are hexadecimal; IRQ is decimal. Descriptions identify PCI classes.

| BDF | Vendor:device | Class/subclass/prog-if | Revision | Subsystem vendor:device | IRQ | Class description |
| --- | --- | --- | --- | --- | ---: | --- |
| 00:00.0 | 8086:2E10 | 06/00/00 | 03 | 1028:0420 | 0 | Host bridge |
| 00:01.0 | 8086:2E11 | 06/04/00 | 03 | 0000:0000 | 11 | PCI-to-PCI bridge |
| 00:02.0 | 8086:2E12 | 03/00/00 | 03 | 1028:0420 | 11 | VGA-compatible display |
| 00:02.1 | 8086:2E13 | 03/80/00 | 03 | 1028:0420 | 0 | Other display controller |
| 00:19.0 | 8086:10DE | 02/00/00 | 02 | 1028:0276 | 10 | Ethernet controller |
| 00:1A.0 | 8086:3A67 | 0C/03/00 | 02 | 1028:0420 | 11 | USB UHCI controller |
| 00:1A.1 | 8086:3A68 | 0C/03/00 | 02 | 1028:0420 | 9 | USB UHCI controller |
| 00:1A.2 | 8086:3A69 | 0C/03/00 | 02 | 1028:0420 | 3 | USB UHCI controller |
| 00:1A.7 | 8086:3A6C | 0C/03/20 | 02 | 1028:0420 | 3 | USB EHCI controller |
| 00:1B.0 | 8086:3A6E | 04/03/00 | 02 | 1028:0420 | 11 | Audio device |
| 00:1C.0 | 8086:3A70 | 06/04/00 | 02 | 0000:0000 | 11 | PCI-to-PCI bridge |
| 00:1C.1 | 8086:3A72 | 06/04/00 | 02 | 0000:0000 | 9 | PCI-to-PCI bridge |
| 00:1D.0 | 8086:3A64 | 0C/03/00 | 02 | 1028:0420 | 10 | USB UHCI controller |
| 00:1D.1 | 8086:3A65 | 0C/03/00 | 02 | 1028:0420 | 9 | USB UHCI controller |
| 00:1D.2 | 8086:3A66 | 0C/03/00 | 02 | 1028:0420 | 10 | USB UHCI controller |
| 00:1D.7 | 8086:3A6A | 0C/03/20 | 02 | 1028:0420 | 10 | USB EHCI controller |
| 00:1E.0 | 8086:244E | 06/04/01 | A2 | 0000:0000 | 0 | Subtractive PCI-to-PCI bridge |
| 00:1F.0 | 8086:3A14 | 06/01/00 | 02 | 1028:0420 | 0 | ISA bridge |
| 00:1F.2 | 8086:2822 | 01/04/00 | 02 | 1028:0420 | 10 | RAID controller |
| 00:1F.3 | 8086:3A60 | 0C/05/00 | 02 | 1028:0420 | 10 | SMBus controller |

Vendor 8086 is Intel; subsystem vendor 1028 is Dell. Disk-controller programming
mode is RAID in this capture, unlike the previous 790's AHCI class. No disk I/O
validation is implied.

## Storage controller configurations

Distinct observed controller presentations are retained when BIOS storage settings
change. PCI interface mode does not establish disk access or the BIOS option label.

| BDF | Vendor:device | Class/subclass/prog-if | Interface mode |
| --- | --- | --- | --- |
| 00:1F.2 | 8086:2822 | 01/04/00 | RAID |
