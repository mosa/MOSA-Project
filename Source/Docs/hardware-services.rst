Hardware lab services
=====================

These experimental C# tools provide a read-only TFTP server, a target-specific
ProxyDHCP service, a serial-to-TCP bridge and Wake-on-LAN. They are separate
commands: no network service or power operation starts automatically. A BIOS PXE
boot of Nova has been observed on one physical PC; other hardware and boot modes
may behave differently.
The reusable service implementations are in ``Mosa.Utility.HardwareDebugger``;
``Mosa.Tool.HardwareDebugger`` provides the command-line interface. For the
persistent lab controller that coordinates devices and runs, see :doc:`tool-lab`.

Build from the repository root with the .NET 10 SDK or a compatible later SDK::

	dotnet build Source\Mosa.Tool.HardwareDebugger\Mosa.Tool.HardwareDebugger.csproj
	dotnet bin\Mosa.Tool.HardwareDebugger.dll --help

Keep these services on an isolated, trusted lab network. TFTP and DHCP are not
authenticated or encrypted. A network boot program must be provided separately;
a raw MOSA disk image is not itself a PXE boot program. Confirm the boot program
and firmware are compatible with the intended MOSA image and target.
The services do not write to physical disks.

Network boot
------------

Supply BIOS and x64 UEFI PXE boot programs yourself in a dedicated directory,
then replace the addresses and target MAC below with the lab values. Run these
commands in separate terminals::

    dotnet bin\Mosa.Tool.HardwareDebugger.dll tftp 192.0.2.1 69 C:\mosa-boot
    dotnet bin\Mosa.Tool.HardwareDebugger.dll proxydhcp 192.0.2.1 67 192.0.2.1 02:00:00:00:00:01 bios.bin uefi.bin
    dotnet bin\Mosa.Tool.HardwareDebugger.dll proxydhcp 192.0.2.1 4011 192.0.2.1 02:00:00:00:00:01 bios.bin uefi.bin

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
a full Windows Deployment Services implementation. Firmware interoperability
varies by device and boot mode.

To chainload iPXE without a boot loop, add a final optional iPXE script filename
(e.g. ``boot.ipxe``) to both ``proxydhcp`` commands. The server sends this file
to clients identifying themselves as iPXE via DHCP option 175 or user class 77;
other clients receive the BIOS or UEFI boot file. Supply the script and all its
referenced files separately in the TFTP directory. Without this option, existing
boot-file selection is unchanged.

The TFTP directory is read-only and must not contain links or junctions. Only
Windows and Linux are currently supported. For octet-mode reads, the server
negotiates requested ``blksize``, ``windowsize`` and ``tsize`` options. It
accepts block sizes from 8 to 65,464 bytes, capped at 32,768 bytes, and window
sizes from 1 to 65,535 blocks, capped at 16. A read request's ``tsize`` must be
zero; the response reports the file size. Unsupported options are ignored.
Without negotiation, transfers use 512-byte blocks and one block per window.
Large blocks can cause IP fragmentation; large windows can overflow receiver or
network buffers. Use smaller values if transfers lose packets. These options
only take effect when the client requests them.

The server logs a compact transfer-start summary, including the file size and
negotiated block and window sizes. Ongoing transfers report acknowledged byte
percentage and elapsed time at most once every two seconds; short transfers need
only start and completion lines. Completion reports total bytes and elapsed time.
Retries and failures remain visible. A byte percentage of 100% can precede the
final acknowledgment.
The standard ``proxydhcp`` command supports x86 BIOS and x64 UEFI PXE clients; it
does not provision boot files or guarantee compatibility with a particular
firmware. The separate ``raspberry-pi`` command handles Pi architecture-0 DHCP
requests. Stop each standalone service with Ctrl+C.

Raspberry Pi 3 network boot
---------------------------

The ``raspberry-pi`` command runs one target-specific, SD-card-free network boot
session for a Raspberry Pi 3B+. A Raspberry Pi 3B can use the same path after its
one-time network-boot OTP fuse has been enabled. The Pi boot ROM requests a DHCP
lease from the existing DHCP server and identifies as ``PXEClient`` with DHCP
architecture 0. This command answers only for the configured target MAC, provides
``bootcode.bin`` from the TFTP server, then serves the rest of the bundle through
the existing read-only TFTP service. It does not use the U-Boot SD-card fallback
or support ARM64/Pi 4 boot.

Prepare a dedicated TFTP root containing these files at its top level:

* ``bootcode.bin``, ``start.elf`` and ``fixup.dat`` from the Raspberry Pi boot files.
* ``bcm2710-rpi-3-b-plus.dtb`` and ``bcm2710-rpi-3-b.dtb`` for the supported boards.
* ``config.txt`` with ``enable_uart=1`` and either a ``kernel=`` filename or a
  ``kernel7.img`` in the root. Any configured kernel must also be present in the
  root so TFTP can read it.

Run ``raspberry-pi`` from the repository root after replacing the server address,
target MAC and TFTP root. Supply the serial port positionally or with ``-serial``::

    dotnet bin\Mosa.Tool.HardwareDebugger.dll raspberry-pi 192.0.2.1 02:00:00:00:00:01 COM3 C:\mosa-pi-boot
    dotnet bin\Mosa.Tool.HardwareDebugger.dll raspberry-pi 192.0.2.1 02:00:00:00:00:01 C:\mosa-pi-boot -serial COM3

The command checks for the required files and settings before starting services;
it reports missing names and never edits ``config.txt``. ``--image <arm32-image>``
copies a built ARM32 MOSA image into the TFTP root as ``kernel7.img`` before the
check. This does not create or change ``config.txt``.

The session starts TFTP on UDP 69, target-specific ProxyDHCP on UDP 67, and the
serial monitor; after both network services are listening it requests an external
power cycle using the same ``HKCU\Software\Mosa\DebugHAPowerURL`` configuration as
``remote-debug``. Serial output is shown and captured in a timestamped log in the
current directory. The default session timeout is five minutes; set it with
``--timeout <seconds>``. Pass ``--log <new-file>`` to choose another log path.
The session ends when the serial monitor observes a MOSA startup banner or
``##PASS##`` marker, when the timeout expires, or when stopped with Ctrl+C. The
serial monitor also exposes the same **P** power cycle, **N/O** external power,
**W** wake and **A** ARP commands as ``remote-debug``.
The power webhook URL is read from the registry and must never be included in
command arguments or logs. Power behavior and network safety cautions above apply.

HardwareDebugger settings
-------------------------

Like other MOSA tools, HardwareDebugger accepts ``-settings <file>`` and
``-s <name>=<value>``. Put related values in one settings file, or pass only the
values needed for a session on the command line. Positional command arguments are
kept in order as ``HardwareDebugger.Arguments``; they do not each need a dedicated
setting. For example, one settings file can group shared serial and session
options::

    HardwareDebugger:
        SerialPort: COM3
        LogFile: C:\mosa-runs\pi.log
        Timeout: 600

Load that file while supplying target-specific values on the command line::

    dotnet bin\Mosa.Tool.HardwareDebugger.dll raspberry-pi 192.0.2.1 02:00:00:00:00:01 C:\mosa-pi-boot -settings C:\mosa-settings.txt

The Raspberry Pi ``--image`` and session ``--timeout``/``--log`` options can
also be stored as ``HardwareDebugger.ImageFile``, ``HardwareDebugger.Timeout``
and ``HardwareDebugger.LogFile``. The serial port is read from
``HardwareDebugger.SerialPort``; if that setting is blank, Windows uses
``DebugCOMPort`` under ``HKCU\Software\Mosa``. The shared ``-serial`` option
overrides the setting and registry fallback. For ``wake``, an explicit MAC
argument takes precedence over ``HardwareDebugger.TargetMac``, which in turn
falls back to ``DebugDeviceMAC`` under ``HKCU\Software\Mosa`` on Windows.

Wake-on-LAN
-----------

Wake-on-LAN is optional and is never sent automatically. Enable it in the target
PC's firmware and network adapter, and ensure the adapter has standby power.
Use the target's wired Ethernet MAC address::

    dotnet bin\Mosa.Tool.HardwareDebugger.dll wake

The target MAC defaults to the ``DebugDeviceMAC`` value under
``HKCU\Software\Mosa`` on Windows. Set ``HardwareDebugger.TargetMac`` in a
settings file or with ``-s`` to override that fallback; alternatively, pass the
MAC explicitly on the command line::

    dotnet bin\Mosa.Tool.HardwareDebugger.dll wake 02:00:00:00:00:01

Without an explicit destination, this sends a magic packet to the directed
broadcast address of each active IPv4 network with a default gateway, binding to
that network's local address. UDP port 9 is used. This avoids relying on the
limited broadcast address, which can be routed unpredictably on multihomed hosts.
For a specific network, supply a destination address, port and optional local
source address, in that order, after the optional MAC::

    dotnet bin\Mosa.Tool.HardwareDebugger.dll wake 02:00:00:00:00:01 192.0.2.255 9 192.0.2.1

Replace the addresses with those for your network. The command displays the
target MAC after sending. Routers and firewalls may block broadcasts, and
hardware support varies by sleep or shutdown state. Wake-on-LAN cannot power a
PC whose external power is disconnected. Sending a packet does not confirm the
PC received it or started. Magic packets are not authenticated; use a trusted
network.

ARP reachability probe
----------------------

On Windows, resolve a known target IPv4 address to its Ethernet MAC address::

    dotnet bin\Mosa.Tool.HardwareDebugger.dll arp 192.0.2.2 192.0.2.1

The local source address is optional. Use a target on the same local IPv4
network. Press **A** in ``remote-debug`` to probe addresses in the Windows ARP
cache matching the configured target MACs. If no address is known, use the
standalone command with the target's IP address. A changed or mismatched MAC is
not reported as evidence for the configured target. Cache entries may be stale.

ARP responses may be cached, proxied, or handled by the NIC while the PC sleeps.
A missing response also does not prove power-off. The output therefore leaves
power state and OS activity unconfirmed. Probing never sends Wake-on-LAN or
operates the power switch. **A** cancels
pending idle shutdown and restart recovery and does not arm either timer.
Native ARP calls run on a worker thread but may wait for the Windows network
timeout; the terminal resumes reading serial data after probing completes.

Serial monitor and bridge
-------------------------

Connect the USB serial adapter and null modem to the target, and replace COM3
with the adapter's port name. Both tools use 115200 baud, 8 data bits, no parity,
one stop bit and no flow control. To view serial output directly on the host,
specify the port positionally or with ``-serial``::

    dotnet bin\Mosa.Tool.HardwareDebugger.dll serial-monitor COM3
    dotnet bin\Mosa.Tool.HardwareDebugger.dll serial-monitor -serial COM3

The ``-serial`` option is shared by serial commands. It supplies a missing port
where the command syntax is unambiguous, or overrides a positional port. The port
can also be stored as ``HardwareDebugger.SerialPort`` in a settings file loaded
with ``-settings <file>``. The monitor displays received lines and a compact status
summary only when it changes, for example
``00.19 | [STATUS] COM3: waiting for serial data``.
Unreported fields are omitted; reported memory availability, memory-map counts,
PCI counts and test markers appear when known. Full CPU and PCI details remain
in the serial output. Press **?** in the host console to redisplay the commands
available in the current session; this does not change any power or recovery timer.
Console lines use the ``00.00 |`` elapsed-seconds prefix with ``[TFTP]``,
``[PXE]``, ``[PROXYDHCP]`` or ``[SERIAL]`` source labels.
Boot-console ANSI color codes are removed from serial lines; other unexpected
bytes remain escaped for diagnostics.
PCI inventory uses ``M1 I pci device.discovered`` and ``bar.discovered`` records
when guest ``serialdebug`` is enabled. Numeric PCI fields use hexadecimal with a
``0x`` prefix. The monitor also counts older decimal records and ``PCI:`` records.
On x64 BIOS boots, ``firmware`` records include the hardware clock date
and time, SMBIOS BIOS vendor/version/release date, system and motherboard models,
chassis manufacturer/version and SMBIOS type code, processor socket, manufacturer,
model, SMBIOS family, reported core/thread counts and speeds, and memory-module
location, manufacturer, part number, capacity, type, form factor and rated speed
when readable. SMBIOS chassis type and processor family values are numeric codes;
processor core/thread counts of zero mean unknown, not zero physical resources.
Zero processor/memory inventory counts mean
no corresponding SMBIOS structures were available; unknown capacity is explicitly
marked and empty slots report zero. Speeds are firmware-reported, not measurements.
To include firmware-provided system, motherboard, processor and memory-device serial
numbers (including a system service tag when supplied), add ``firmware-serials=1``
to the boot options alongside ``serialdebug``. These identifiers are written to the
serial log; treat it as private. Missing identifiers are reported as unavailable.
Asset tags and UUIDs are not emitted.
Storage controllers also emit ``pci storage.configuration`` with the presented
IDE/RAID/AHCI/SATA/NVMe mode and PCI command/status values before driver activation.
This describes the PCI interface, not disk contents or proven driver support.
Unavailable firmware data is reported explicitly.

Fatal kernel reports include the failure message, CPU slot, memory-page counts
and available current-thread state. Unhandled x64 managed exceptions also report
the exception address, unwind depth, control registers, exception type and message.
The bounded stack trace is emitted last so earlier context remains available if
stack inspection faults. Control registers describe the reporting point, not a
saved register frame from the original throw.

Press **R** in the host console to send a reboot request. Current x86 and x64 Nova
images with ``serialdebug`` handle this command in either graphical or console
mode and acknowledge it before resetting. Prefer **R** after publishing a new
image. If no acknowledgement or target startup arrives within two seconds,
``remote-debug`` requests one power cycle. Older images without command support
therefore recover automatically. Press **P** only for an immediate power cycle.
Press **N** in ``remote-debug`` to turn external power on, or **O** to cut it
immediately using the configured power webhook. Both cancel idle shutdown and
restart recovery without arming new timers. **O** is not graceful shutdown and
prevents Wake-on-LAN until external power is restored; use **S** for guest
soft-off instead. With multiple target MACs, **N/O** still operate the configured
shared switch, not a selected PC. HTTP acceptance does not confirm power state.
Press **I** to arm or refresh a ten-minute debug-session idle shutdown; **R** and
**P** also refresh it while armed. Press **C** to cancel both idle shutdown and
pending restart recovery. Press **S** to send ``MOSA.SHUTDOWN`` for guest ACPI
soft-off; it cancels both timers and never cuts external power or power-cycles.
The host reports missing acknowledgement after three seconds without attempting
recovery. Guest acceptance does not confirm actual shutdown.
The x64 path supports checksum-validated legacy ACPI PM1 I/O controls and an
explicit root ``\\_S5_`` constant package in the DSDT; other AML forms and
hardware-reduced ACPI are reported unsupported. It stops registered watchdogs
before requesting S5. This is not a complete filesystem-flushing shutdown service.
Wake-on-LAN requires standby power, firmware wake settings and suitable NIC wake
configuration; S5 support alone does not prove wake capability.
Ordinary inactivity does not arm either timer; restart recovery starts only after
**R**, and idle shutdown only after **I**. Serial output does not refresh this
timer. When it expires, the app sends one guest shutdown request, waiting until
PXE/TFTP has been quiet for two seconds. Idle shutdown is opt-in.
After acknowledgement, serial traffic, target PXE requests, and acknowledged
TFTP progress reset the startup-recovery watchdog. After 10 seconds without
activity, a countdown appears every 5 seconds (20, 15, 10, then 5 seconds
remaining). If startup stalls for 30 seconds without any activity, the host
requests one recovery power cycle through the configured Windows
``DebugHAPowerURL`` webhook. Set this string value under
``HKCU\Software\Mosa`` to the power-control webhook URL. The host sends separate
HTTP POST requests with JSON bodies containing ``action`` (``off``, then ``on``)
and ``device`` set exactly to ``MOSA Device Power Switch``, using
``application/json``. It waits 3 seconds after a successful off response before
sending on. No separate device registry setting is required.
A failed off request stops the sequence. The host does not use the webhook's
``cycle`` action, which instead waits 5 seconds. The automation silently ignores
invalid actions or device names despite returning HTTP success; in single mode,
requests arriving during an active cycle are dropped. The secret endpoint is
never printed, and no authentication header is sent.
Ordinary serial silence does not trigger power control. The serial-quiet warning
is suppressed while PXE or TFTP activity has occurred within the last 30 seconds.
A successful webhook response is not confirmation of power state or successful
boot; ``serial-monitor`` alone reports the timeout without controlling power.

For a combined x86 PXE and serial session, use ``remote-debug``. It starts TFTP on
UDP 69, ProxyDHCP on UDP 67 and 4011, and the COM monitor in one console.
Both ``proxydhcp`` and ``remote-debug`` accept a comma-separated target MAC list,
for example ``02:00:00:00:00:01,02:00:00:00:00:02``. Each address must be a valid
unicast Ethernet MAC; duplicates are removed and other clients remain ignored.
The ``raspberry-pi`` session is intentionally limited to one configured Pi target.
All targets share the served image and boot files. PXE messages identify the
requesting target. The session still monitors one COM port, not multiple serial
connections. With multiple PXE targets, automatic power-on and power-cycle
callbacks are disabled to avoid operating an ambiguous shared power switch.
The ``wake`` command also accepts comma-separated targets, including from the
Windows ``DebugDeviceMAC`` value. Physical unit tests still require one target.
Press **W** in ``remote-debug`` to send Wake-on-LAN to all configured PXE targets.
It cancels pending idle shutdown and restart recovery, never arms a watchdog,
and does not invoke the external power switch. Sending a packet does not confirm
that any machine woke up.
For a single target, if no serial bytes are buffered at startup, it sends one ``action=on`` request
through the configured power webhook, without sending off or arming recovery.
This is a precaution, not a determination that the target is powered off.
Compact PXE outcomes, TFTP transfer progress, and all serial lines appear together.
PXE reports the selected boot file or an ignored request without dumping packet
bytes. TFTP progress shows only the filename, percentage and elapsed seconds.
Optionally add ``--log <new-file>`` to tee the complete session output to a
UTF-8 log file; the file must not already exist. Example::

    dotnet bin\Mosa.Tool.HardwareDebugger.dll remote-debug 192.0.2.1 02:00:00:00:00:01 COM3 C:\mosa-pxe undionly.kpxe BOOTX64.EFI boot.ipxe --log C:\mosa-runs\remote-debug.log

Alternatively, run a TCP bridge for a separate host client or the physical test
runner::

    dotnet bin\Mosa.Tool.HardwareDebugger.dll serial COM3 127.0.0.1 4000

Connect one raw TCP client to the specified address and port before starting the
target. The bridge exits when its client disconnects. Stop it with Ctrl+C. Bind
to loopback unless remote access is specifically needed; the serial stream
permits input and is neither authenticated nor encrypted. Only one tool can own
the COM port at a time. For a proposed text format for future diagnostics, see
:doc:`serial-diagnostics`; the monitor and bridge do not impose that format.

Physical x86 unit-test sessions
------------------------------

Build the hardware-debugger tool, unit-test runner, x86 unit-test guest and x86
plugs. With an iPXE BIOS binary and MEMDISK available, run::

    dotnet bin\Mosa.Tool.HardwareDebugger.dll physical-tests <bind-ip> <target-mac> <serial-port> <ipxe-file> <memdisk-file> <new-run-directory> <test-filter>

The directory must not already exist. The coordinator builds and stages the
exact test image, connects the serial bridge, starts TFTP and ProxyDHCP, and
prompts you to start the target's BIOS PXE boot manually. It does not control
power. Output is written to the console and ``session.log`` in the run
directory. Ctrl+C or a failure stops only the coordinator's own processes;
the target is not reset. Network and serial port conflicts cause failure.

Optional positional arguments are optimization level (default 0), loopback
serial TCP port (4000), guest-ready timeout in seconds (300), compile timeout
in seconds (900), and test-runner DLL path, in that order. By default the runner
is ``Mosa.Utility.UnitTests.dll`` beside the hardware-debugger executable.
This workflow has not yet been verified with a physical serial adapter or physical
unit-test execution. The unit-test serial protocol is binary; do not interleave
diagnostic text with it.
