# OptiPlex 790 PCI inventory

User-provided inventory of a future hardware-support target. These entries are
not a claim that MOSA supports or has tested the devices on this machine. A
separate [observed bench profile](../__Device%20Profiles__/OptiPlex-790.md) records
an actual configuration; do not assume the inventories describe the same unit.

| PCI function | Vendor:device | Description |
|---|---|---|
| 00:00.0 | 8086:0100 | Sandy Bridge host bridge / DRAM controller (Q65) |
| 00:02.0 | 8086:0102 | Intel HD Graphics 2000/3000 (Sandy Bridge IGP) |
| 00:16.0 | 8086:1C3A | Management Engine Interface (MEI) |
| 00:19.0 | 8086:1502 | 82579LM Gigabit Ethernet |
| 00:1A.0 | 8086:1C2D | USB2 EHCI controller #2 |
| 00:1B.0 | 8086:1C20 | HD Audio controller |
| 00:1C.0 | 8086:1C10 | PCIe root port 1 |
| 00:1C.2 | 8086:1C14 | PCIe root port 3 |
| 00:1D.0 | 8086:1C26 | USB2 EHCI controller #1 |
| 00:1E.0 | 8086:244E | PCI bridge (legacy PCI slots) |
| 00:1F.0 | 8086:1C4C | LPC interface (Q65) |
| 00:1F.2 | 8086:1C02 | SATA AHCI controller (6-port) |
| 00:1F.3 | 8086:1C22 | SMBus controller |

The 82579LM is a PCH-integrated controller. Do not bind it to the 82540EM
implementation solely on the basis of the PCI ID: PHY, NVM, firmware ownership,
reset and interrupt requirements need a controller-specific implementation and
validation on suitable hardware.
