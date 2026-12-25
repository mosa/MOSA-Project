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
| CPU topology | 2 physical cores, 2 threads per core, 4 logical processors |
| Per-core cache | L1 data 32 KiB, L1 instruction 32 KiB, L2 256 KiB |
| ACPI PM timer | 3,579,545 Hz, 24-bit counter, I/O port 1032 |
| Display modes | 1680 x 1050 and 1280 x 1024 |

The exact CPU model, installed RAM capacity, chassis variant and disk configuration
were not established by this capture. Do not infer them from the product name.
The CPU lacks BMI2 support.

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

## Storage controller configurations

Distinct observed controller presentations are retained when BIOS storage settings
change. PCI interface mode does not establish disk access or the BIOS option label.

| BDF | Vendor:device | Class/subclass/prog-if | Interface mode |
| --- | --- | --- | --- |
| 00:1F.2 | 8086:1C02 | 01/06/01 | AHCI |
