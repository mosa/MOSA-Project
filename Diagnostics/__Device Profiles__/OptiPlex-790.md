# Dell OptiPlex 790: hardware and device specifications

Specifications describe this machine's observed configuration, not every
OptiPlex 790 configuration.

## Hardware and firmware

| Item | Observed value |
| --- | --- |
| Manufacturer / product | Dell Inc. / OptiPlex 790 |
| SMBIOS system version | 01 |
| BIOS vendor / version | Dell Inc. / A22 |
| BIOS release date | 07/03/2018 |
| Motherboard manufacturer / model / version | Dell Inc. / 0NKW6Y / A01 |
| Chassis manufacturer / SMBIOS type | Dell Inc. / 16 (0x10) |
| Processor | Intel Core i3-2120; firmware-reported current speed 3300 MHz, maximum 4000 MHz |
| Processor socket / SMBIOS family | CPU 1 / 206 (0xCE) |
| CPUID vendor / signature | GenuineIntel / 0x000206A7 |
| CPUID family / model / stepping | 6 / 42 (0x2A) / 7 |
| CPUID features | SSE4.1 and POPCNT supported; BMI1 and BMI2 not reported |
| CPU topology | 2 physical cores, 2 threads per core, 4 logical processors |
| Firmware processor record | 2 cores, 2 enabled cores, 4 threads |
| Processor availability | Firmware reported 4 enabled processors among 16 entries; x64 boot had 4 online, x86 boot had 1 online |
| Per-core cache | L1 data 32 KiB, L1 instruction 32 KiB, L2 256 KiB |
| ACPI PM timer | 3,579,545 Hz, 24-bit counter, I/O port 1032 |
| Display modes | See BIOS framebuffer modes below |

Firmware reported two Kingston 2 GiB DDR3 DIMMs, rated at 1333 MT/s:

| Locator | Manufacturer | Capacity | Type | Form factor | Rated speed | Part number |
| --- | --- | ---: | --- | --- | ---: | --- |
| ChannelA-DIMM0 | Kingston | 2 GiB | DDR3 | DIMM | 1333 MT/s | K1N7HK-ELC |
| ChannelB-DIMM0 | Kingston | 2 GiB | DDR3 | DIMM | 1333 MT/s | K1N7HK-ELC |

Reported processor speeds are firmware values, not measurements. The chassis
version was unavailable; its physical variant and disk configuration have not
been established. The CPU lacks BMI2 support.

### BIOS framebuffer modes

Observed selected modes are recorded separately by boot architecture; bits per
pixel describe color depth, not the boot architecture.

| Boot architecture | Selected resolution | Bits per pixel | Available mode list |
| --- | --- | --- | --- |
| x86 (32-bit) | 1680 x 1050 | 32 | Not reported |
| x64 (64-bit) | 1680 x 1050 | 32 | See below |

A BIOS x64 (64-bit) boot reported the following linear RGB framebuffer modes.
This list reflects modes exposed by the firmware and filtered by the bootloader,
not a verified list of monitor-supported timings or refresh rates. A mode
appearing here does not establish that the connected display can use it, or that
it is available on an x86 boot.

| Resolution | Bits per pixel |
| --- | --- |
| 640 x 480 | 16, 32 |
| 800 x 600 | 16, 32 |
| 848 x 480 | 16, 32 |
| 1024 x 768 | 16, 32 |
| 1280 x 1024 | 16, 32 |
| 1440 x 900 | 32 |
| 1600 x 900 | 32 |
| 1600 x 1200 | 16, 32 |
| 1680 x 1050 | 16, 32 |
| 1920 x 1080 | 32 |
| 1920 x 1440 | 16, 32 |

The firmware list contained 21 entries, including duplicate 32-bit entries for
1280 x 1024 and 1680 x 1050. Other display configurations or firmware settings
may yield different lists.

### Observed processor topology

One BIOS boot reported 4 enabled processors among 16 firmware processor entries.
The four online logical processors were reported as follows; APIC IDs and slot
assignments are observations and may differ with firmware settings.

| Scheduling slot | APIC ID | Package | Core | Sibling |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 0 | 0 | 0 | 0 |
| 1 | 2 | 0 | 1 | 0 |
| 2 | 1 | 0 | 0 | 1 |
| 3 | 3 | 0 | 1 | 1 |

## Boot memory map

The following 32 entries were reported by a BIOS x64 boot. Addresses are physical,
lengths are in bytes, and ranges are half-open: start through start + length, exclusive.
The map reflects boot-time reservations and kernel allocations, not just the raw
firmware map. Kernel entries may overlap reserved entries. It does not establish
installed RAM capacity, and it may differ between boots or configurations.

| Slot | Start address | Length (bytes) | Type |
| ---: | --- | ---: | --- |
| 0 | 0x00001000 | 233472 | Reserved |
| 1 | 0x0003A000 | 327680 | Available |
| 2 | 0x0008A000 | 90112 | Reserved |
| 3 | 0x000E0000 | 131072 | Reserved |
| 4 | 0x00100000 | 535822336 | Available |
| 5 | 0x20000000 | 2097152 | Reserved |
| 6 | 0x20200000 | 534773760 | Available |
| 7 | 0x40000000 | 2097152 | Reserved |
| 8 | 0x40200000 | 2237206528 | Available |
| 9 | 0xC5791000 | 13090816 | Reserved |
| 10 | 0xC640D000 | 13099008 | Reserved |
| 11 | 0xC708B000 | 13090816 | Reserved |
| 12 | 0xC7D07000 | 7057408 | Available |
| 13 | 0xC83C2000 | 35651584 | Reserved |
| 14 | 0xCA5C2000 | 4411392 | Available |
| 15 | 0xCA9F7000 | 278528 | Reserved |
| 16 | 0xCAA3B000 | 2650112 | Available |
| 17 | 0xCACC2000 | 12288 | Reserved |
| 18 | 0xCACC5000 | 98304 | Available |
| 19 | 0xCACDD000 | 32768 | Reserved |
| 20 | 0xCACE5000 | 20480 | Available |
| 21 | 0xCACEA000 | 839680 | Reserved |
| 22 | 0xCADB7000 | 196608 | Reserved |
| 23 | 0xCADE7000 | 2097152 | Reserved |
| 24 | 0xCAFE7000 | 98304 | Reserved |
| 25 | 0xCAFFF000 | 4096 | Reserved |
| 26 | 0xD0000000 | 1228800 | Reserved |
| 27 | 0xFED1C000 | 16384 | Reserved |
| 28 | 0xFFC00000 | 131072 | Reserved |
| 29 | 0x0000000100000000 | 771751936 | Available |
| 30 | 0x01800000 | 16777216 | Kernel |
| 31 | 0x02800000 | 67108864 | Kernel |

## PCI inventory

13 devices. BDF, IDs, class/subclass/programming interface, revision and subsystem
IDs are hexadecimal; IRQ is decimal. Descriptions identify PCI classes.

| BDF | Vendor:device | Class/subclass/prog-if | Revision | Subsystem vendor:device | IRQ | Class description |
| --- | --- | --- | --- | --- | ---: | --- |
| 00:00.0 | 8086:0100 | 06/00/00 | 09 | 1028:04AD | 0 | Host bridge |
| 00:02.0 | 8086:0102 | 03/00/00 | 09 | 1028:04AD | 11 | VGA-compatible display |
| 00:16.0 | 8086:1C3A | 07/80/00 | 04 | 1028:04AD | 11 | Other communication controller |
| 00:19.0 | 8086:1502 | 02/00/00 | 04 | 1028:047E | 5 | Ethernet controller |
| 00:1A.0 | 8086:1C2D | 0C/03/20 | 04 | 1028:04AD | 11 | USB EHCI controller |
| 00:1B.0 | 8086:1C20 | 04/03/00 | 04 | 1028:04AD | 3 | Audio device |
| 00:1C.0 | 8086:1C10 | 06/04/00 | B4 | 0000:0000 | 11 | PCI-to-PCI bridge |
| 00:1C.2 | 8086:1C14 | 06/04/00 | B4 | 0000:0000 | 11 | PCI-to-PCI bridge |
| 00:1D.0 | 8086:1C26 | 0C/03/20 | 04 | 1028:04AD | 10 | USB EHCI controller |
| 00:1E.0 | 8086:244E | 06/04/01 | A4 | 0000:0000 | 255 | Subtractive PCI-to-PCI bridge |
| 00:1F.0 | 8086:1C4C | 06/01/00 | 04 | 1028:04AD | 0 | ISA bridge |
| 00:1F.2 | 8086:1C02 | 01/06/01 | 04 | 1028:04AD | 11 | SATA AHCI controller |
| 00:1F.3 | 8086:1C22 | 0C/05/00 | 04 | 1028:04AD | 11 | SMBus controller |

Vendor 8086 is Intel; subsystem vendor 1028 is Dell. IRQ 255 is preserved as
reported, not interpreted as a usable interrupt assignment. PCI identity does
not contain a MAC address or a device serial number.

### Observed PCI resources

Selected resources reported during a BIOS x64 boot are listed below. Addresses
are firmware assignments and may change between boots or configurations; sizes
are the reported probe results and do not establish device functionality.

| BDF | BAR | Kind | Address | Size | Prefetchable |
| --- | ---: | --- | --- | --- | --- |
| 00:02.0 | 0 | Memory | 0xE0C00000 | 0x400000 | No |
| 00:02.0 | 2 | Memory | 0xD0000000 | 0x10000000 | Yes |
| 00:02.0 | 4 | I/O | 0x3000 | 0x40 | No |
| 00:19.0 | 0 | Memory | 0xE1A00000 | 0x20000 | No |
| 00:19.0 | 1 | Memory | 0xE1A80000 | 0x1000 | No |
| 00:19.0 | 2 | I/O | 0x3080 | 0x20 | No |
| 00:1F.2 | 5 | Memory | 0xE1A40000 | 0x800 | No |

## Storage controller configurations

Distinct observed controller presentations are retained when BIOS storage settings
change. PCI interface mode does not establish disk access or the BIOS option label.
Command and status are raw firmware-initialized PCI register values.

| BDF | Vendor:device | Class/subclass/prog-if | Interface mode | Command | Status |
| --- | --- | --- | --- | --- | --- |
| 00:1F.2 | 8086:1C02 | 01/06/01 | AHCI | 0x0007 | 0x02B0 |
