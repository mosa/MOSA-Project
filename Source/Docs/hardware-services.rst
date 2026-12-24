Hardware lab services
=====================

These experimental C# tools provide a read-only TFTP server, a target-specific
ProxyDHCP service, a serial-to-TCP bridge and local network control of a Shelly
switch. They are separate commands: no network service or power operation starts
automatically. They have not yet been verified against the physical hardware.
The reusable service implementations are in ``Mosa.Utility.HardwareServices``;
``Mosa.Tool.HardwareServices`` provides the command-line interface.

Build from the repository root with the .NET 10 SDK or a compatible later SDK::

	dotnet build Source\Mosa.Tool.HardwareServices\Mosa.Tool.HardwareServices.csproj
	dotnet bin\Mosa.Tool.HardwareServices.dll --help

Keep these services on an isolated, trusted lab network. TFTP and DHCP are not
authenticated or encrypted. A network boot program must be provided separately;
a raw MOSA disk image is not itself a PXE boot program. Network boot support
on the target and the boot program's ability to load MOSA remain to be tested.
The services do not write to physical disks.

Network boot
------------

Supply BIOS and x64 UEFI PXE boot programs yourself in a dedicated directory,
then replace the addresses and target MAC below with the lab values. Run these
commands in separate terminals::

    dotnet bin\Mosa.Tool.HardwareServices.dll tftp 192.0.2.1 69 C:\mosa-boot
    dotnet bin\Mosa.Tool.HardwareServices.dll proxydhcp 192.0.2.1 67 192.0.2.1 02:00:00:00:00:01 bios.bin uefi.bin
    dotnet bin\Mosa.Tool.HardwareServices.dll proxydhcp 192.0.2.1 4011 192.0.2.1 02:00:00:00:00:01 bios.bin uefi.bin

The existing DHCP server must still provide IP leases; ProxyDHCP only sends boot
information to the configured MAC address. The first ProxyDHCP address is its
advertised server address, not a bind filter: the service listens on **all**
interfaces to receive broadcasts. On Windows, replies use the interface owning
that address; on Linux, outgoing routing follows the operating system routing
configuration. Use an isolated network and configure the host routing and firewall
accordingly. It cannot share a port with another local service already listening
on that port. Ports 67, 69 and 4011 and TFTP's
per-transfer UDP ports may need firewall rules or elevated privileges.

UDP 69 is TFTP, UDP 67 provides ProxyDHCP, and UDP 4011 handles minimal PXE
boot-server (BINL) requests. The latter returns the configured boot file for a
matching client, and supports the generic PXE boot item at layer zero. It is not
a full Windows Deployment Services implementation. Actual firmware interoperability
has not yet been verified.

To chainload iPXE without a boot loop, add a final optional iPXE script filename
(e.g. ``boot.ipxe``) to both ``proxydhcp`` commands. The server sends this file
to clients identifying themselves as iPXE via DHCP option 175 or user class 77;
other clients receive the BIOS or UEFI boot file. Supply the script and all its
referenced files separately in the TFTP directory. Without this option, existing
boot-file selection is unchanged.

The TFTP directory is read-only and must not contain links or junctions. Only
Windows and Linux are currently supported. Octet-mode reads use 512-byte blocks,
including when a client requests a larger block size; no TFTP option is
negotiated. For ongoing transfers, the server logs acknowledged bytes, blocks,
and percentage after the first block and every 1,024 blocks, and totals on
completion. An estimated time remaining is based on the rate since the previous
progress update; it is unavailable at the first update and can vary as speed
changes. A byte percentage of 100% can precede the final acknowledgment.
ProxyDHCP supports BIOS and x64 UEFI PXE clients only; it does not provision boot
files or guarantee compatibility with a particular firmware. Stop each service
with Ctrl+C.

Shelly power
------------

Find the plug's IP address on the lab network and substitute it below. These
commands use the Shelly Gen2+ local HTTP RPC API over TCP, without a cloud
account. They control switch 0 and query its state after a change::

    dotnet bin\Mosa.Tool.HardwareServices.dll shelly http://192.0.2.10/ status
    dotnet bin\Mosa.Tool.HardwareServices.dll shelly http://192.0.2.10/ on
    dotnet bin\Mosa.Tool.HardwareServices.dll shelly http://192.0.2.10/ off

``off`` removes power immediately; it is not a graceful shutdown. Verify the
plug and connected equipment before using it. No automatic power cycle is
performed. If a command fails or times out, check the actual state before
retrying; a request may already have reached the device. Configure the PC's BIOS
to restore power after an outage if automatic boot is required.

The initial client does not support Shelly authentication. An HTTP 401 is
reported as an error; do not disable authentication on a shared or untrusted
network. Use an isolated lab network while testing.

Serial bridge
-------------

Connect the USB serial adapter and null modem to the target, and replace COM3
with the adapter's port name. The bridge opens it at 115200 baud, 8 data bits,
no parity, one stop bit and no flow control::

    dotnet bin\Mosa.Tool.HardwareServices.dll serial COM3 127.0.0.1 4000

Connect a raw TCP client to the specified address and port before starting the
target. The bridge supports one client and exits when it disconnects. Stop it
with Ctrl+C. Bind to loopback unless remote access is specifically needed; the
serial stream permits input and is neither authenticated nor encrypted. Actual
adapter and target behavior has not yet been tested.

For a proposed text format for future diagnostics, see :doc:`serial-diagnostics`.
The bridge does not impose that format on existing output.
