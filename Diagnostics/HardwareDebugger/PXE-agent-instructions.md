# Physical PXE boot: agent instructions

This is an agent-facing lab runbook. Preserve an active boot or test session: do
not stop, restart, replace, or change the files served by running services unless
the user explicitly authorizes the switch. Build and test changes in a separate
output and staging directory. Background processes attached to a Copilot session
may terminate when that session ends; check their status rather than assuming
they persist.

## Maintain hardware specifications

After each observed boot, match `firmware system.product` to the hardware profile;
never infer the model from a log filename or the previously selected target.
When observed hardware changes, update the matching profile under
`Diagnostics\__Device Profiles__` with motherboard, processor, DIMM, display and PCI
data, preserving distinct variants. Sync each changed profile to its same-named
file in the user's configured local OneDrive folder and verify identical contents.
Profiles contain specifications only: no service/asset tags, serial numbers,
UUIDs, MAC/IP addresses, personal paths, secrets, MOSA references or evidence
sections. Do not invent unavailable data or infer installed RAM from the boot
allocator's physical address span. Record display observations separately for
x86 (32-bit) and x64 (64-bit) boots when known, including boot firmware, selected
resolution and any reported mode list; mark unknown architecture as unrecorded.
Color depth in bits per pixel is not the boot architecture.

For BIOS storage changes, retain distinct observed PCI controller variants keyed
by BDF, vendor/device ID, class/subclass and programming interface. Record IDE,
RAID, AHCI or NVMe presentation and firmware-initialized command/status when
available. Keep previous variants instead of overwriting them; controller absence
is not proof of a BIOS setting without a complete new inventory. Do not claim
that disk I/O works just because the controller was enumerated. BAR reports are
raw observations and may include limitations of the PCI probing implementation.

Ordinary inactivity must not arm power control. Leave idle shutdown unarmed
unless explicitly requested; **I** arms it. **C** cancels idle shutdown and pending
restart recovery. **S** requests guest ACPI S5 without cutting external power
or arming recovery, preserving the possibility of Wake-on-LAN. Unsupported
firmware reports failure; do not fall back to external power-off. Wake still
requires BIOS and NIC configuration. Do not send power commands just to collect
more observations without authorization.

ProxyDHCP and remote-debug accept comma-separated MAC allowlists; all targets
share the boot files and one serial port. Multi-target sessions disable automatic
power-switch callbacks. **N** explicitly turns external power on; **O** cuts it
immediately, cancelling recovery and idle timers. Both operate the configured
shared switch, not an individual MAC. **O** prevents Wake-on-LAN until external
power is restored; prefer **S** for guest soft-off. Do not send **N/O** without
authorized power-operation intent. **W** explicitly wakes every configured PXE target using
magic packets and cancels old recovery/idle timers without arming new ones. Keep
MAC lists out of the specification files. **A** probes cached IPv4 addresses for
configured MACs and cancels pending power timers without sending wake packets or
operating the power switch. If no IP is cached, use `arp <target-ip> [source-ip]`.
ARP resolution may be cached, proxied or NIC-offloaded during sleep; neither a
response nor silence determines actual power state. A resolved different MAC is
not target-on evidence. Do not write these addresses into hardware profiles.

## Reuse the debug terminal

The **debug terminal** is the visible `remote-debug` console with its TFTP,
ProxyDHCP and serial services. Keep it running during image builds. Do not open a new terminal per iteration.
Build each image in an isolated directory; do not overwrite a file being served.
When the user authorizes a switch, first confirm the target is not booting and no
TFTP transfers are active. Copy the completed image into the served root under a
new unique filename and verify the copy. Prepare a new iPXE script referencing
that filename, then atomically replace `boot.ipxe` in the same directory while
retaining its previous version and all previously served images. If replacement
fails because the script is in use, leave the old script intact and retry only
when the transfer is finished. Verify the served script before restarting the
physical target. A boot already underway may have fetched the old script, so do
not switch during a boot.

The running monitor continues using the host binaries loaded at startup. Build
updated host tools to a separate output directory to avoid locked files; updating
the monitor itself requires a deliberate restart, preferably in the same visible
terminal rather than opening another window. Do not interrupt an active session
without authorization.

## Debug terminal procedure

1. Inspect UDP 67, 69 and 4011 owners and the existing `remote-debug` process
   and log before starting anything. Reuse its visible terminal and COM3; do not
   launch a second monitor against occupied ports.
2. Build Nova and the launcher separately from any active monitor, then build a
   bootable image in a new staging folder using the target's previously verified
   architecture and boot settings. For the Sandy Bridge x64 target, use
   `-gen SandyBridge`. After the CPU-generation merge, an `-o9` BIOS image reached
   the physical desktop with four processors, correct cache sizes, and consistent
   benchmark totals. Continue checking those values: an earlier `-o9` image
   reported incorrect values despite a PASS marker.
   Check the launcher exit status and image file. When starting a new debug
   terminal, prepare and publish the current image before launching it; do not
   silently reuse an older image.
3. Switch the live script only with explicit authorization and only when no
   boot or TFTP transfer is active, following the atomic publication procedure
   above. Verify the served script by fetching `boot.ipxe` over TFTP. A successful
   fetch verifies the server, not that a physical target is running. Do not
   automatically send reboot, wake or power commands; obtain authorization first.
4. Observe the terminal and log for PXE requests, completed image transfer,
   serial startup, and the specific expected guest behavior. A target with a
   dead CMOS battery may require the user to press physical keys before boot can
   continue; allow time for this rather than assuming it is unresponsive. COM3
   waiting for data does not establish a successful boot. Record failures and
   distinguish image compilation, TFTP responsiveness and actual hardware
   execution. Keep the terminal and services alive for the next iteration.

If no monitor is running, verify the host interface, target allowlist, COM port,
boot files and permissions first. Start one visible `remote-debug` terminal using
`Mosa.Tool.HardwareDebugger` and the syntax shown by its `--help`; use a fresh log
path. Never include the power webhook in command arguments or logs. Confirm all
three listeners and the serial startup message before attempting a boot. Only
restart or replace an existing monitor with explicit authorization.

## Safety and configuration

- Use only the user's target and trusted lab network. ProxyDHCP and TFTP are
  unauthenticated. The existing DHCP server continues to provide IP leases.
- The target MAC is stored in `HKCU\Software\Mosa\DebugDeviceMAC`. The user
  asked that the MAC be displayed when a Wake-on-LAN packet is sent. Sending a
  packet does not confirm the machine woke up.
- The Home Assistant power webhook URL is stored in
  `HKCU\Software\Mosa\DebugHAPowerURL`. Its webhook component is a secret:
  **never print, log, hardcode, commit, or pass the URL in command arguments**.
  Do not dump registry values or include it in diagnostics, exceptions, or
  screenshots. Read it only in memory when the user requests a power operation.
- The local-network, POST-only Home Assistant webhook requires JSON with both
  `action` (`on`, `off`, or `cycle`) and `device` exactly
  `MOSA Device Power Switch`. Use `application/json`, with no auth header.
  The secret webhook URL is read from the registry only in memory.
  The host sends separate off/on commands, waiting 3 seconds after a successful
  off response; a failed off response stops the sequence. It does not use
  `cycle`, which performs off, a 5-second delay, then on in the automation.
  Invalid actions/device names are silently ignored despite HTTP success.
  The automation runs in single mode: calls during an active cycle are dropped,
  not queued. It controls `switch.mosa_device_power_switch`, not Wake-on-LAN.
  Do not perform power operations or wake the machine without the user's
  direction. HTTP success does not prove execution, physical power state or
  boot. Sensor reads require a separate token; do not assume one is configured.

## Quick start for the next session

1. Check `git status --short`, identify existing work and check listeners with
   `Get-NetUDPEndpoint -LocalPort 67,69,4011 -ErrorAction SilentlyContinue`.
   Do not replace active services or staging files without permission.
2. If a new build is needed, run `dotnet build Source\Mosa.Tool.HardwareDebugger\Mosa.Tool.HardwareDebugger.csproj`.
   Use `bin\Mosa.Tool.HardwareDebugger.dll` for the commands below. Building
   does not update a running process; do not overwrite a build in use.
3. Check that the selected staging root contains `undionly.kpxe`, `memdisk`,
   `nova.img` and `boot.ipxe`. The last root was
   `C:\Users\phil\AppData\Local\Microsoft\VisualStudio\CopilotCli\session-state\files\optiplex-pxe`;
   session files may disappear. If missing, locate or rebuild the image and
   obtain the boot components before starting services; do not assume they exist.
4. After confirming the host IPv4 address and MAC, launch these in **separate**
   attached PowerShell sessions, substituting the current address, MAC and root:

   ```powershell
   dotnet bin\Mosa.Tool.HardwareDebugger.dll tftp 192.168.86.4 69 C:\path\to\pxe-root
   dotnet bin\Mosa.Tool.HardwareDebugger.dll proxydhcp 192.168.86.4 67 192.168.86.4 18:03:73:4B:8E:1F undionly.kpxe BOOTX64.EFI boot.ipxe
   dotnet bin\Mosa.Tool.HardwareDebugger.dll proxydhcp 192.168.86.4 4011 192.168.86.4 18:03:73:4B:8E:1F undionly.kpxe BOOTX64.EFI boot.ipxe
   ```

   `BOOTX64.EFI` was a placeholder, not a staged or tested UEFI boot file.
   Confirm all three listeners and use Windows curl to retrieve `boot.ipxe`
   before asking the user to start BIOS PXE. Monitor the TFTP session for
   negotiated sizes, retries, transfer completion and elapsed time.
5. The user expects a USB-to-serial adapter in the next session. Once connected,
   identify its COM port, check the target connector and null-modem wiring, then
   start `dotnet bin\Mosa.Tool.HardwareDebugger.dll serial COM3 127.0.0.1 4000`
   with the actual COM port. Connect the intended raw TCP client **before**
   starting the target; the bridge is 115200 baud, 8N1, no flow control, serves
   one client and exits on disconnect. Keep serial debugging off unless needed.
   The x86 unit-test engine uses COM1 for a binary request/result protocol, not
   just textual logs. Establish the matching host runner and image before
   claiming that captured serial output constitutes a test result.

## Known working BIOS path

1. Check running UDP listeners and their owners before starting anything; do not
   kill processes owned by another user or service. The previous lab setup used
   the host address `192.168.86.4`, TFTP UDP 69, and ProxyDHCP UDP 67 and 4011.
   Addresses and interfaces can change; verify them before use.
2. Provide `undionly.kpxe`, `memdisk`, an actual bootable MOSA disk image, and
   `boot.ipxe` in a dedicated read-only TFTP root. The previously used root was
   the session artifact directory `optiplex-pxe`; it is not a permanent source
   location. The successfully booted image was Nova, not a unit-test image.
3. Run `Mosa.Tool.HardwareDebugger` TFTP and both ProxyDHCP listeners in
   separate attached sessions. Pass the configured target MAC to ProxyDHCP, and
   set its optional iPXE filename to `boot.ipxe` so an iPXE client receives the
   script rather than repeatedly chainloading the BIOS binary. See
   `Source\Docs\hardware-services.rst` and the tool's `--help` for syntax.
4. The observed BIOS boot script was:

   ```ipxe
   #!ipxe
   kernel memdisk harddisk raw
   initrd nova.img
   boot
   ```

5. If requested, send Wake-on-LAN with `dotnet <path-to-Mosa.Tool.HardwareDebugger.dll> wake`.
   Without a MAC argument this reads the registry and sends directed broadcasts
   on active IPv4 networks with default gateways. The user can then initiate PXE.
6. Follow the TFTP progress and ask the user to confirm the target screen. The
   previous physical run downloaded the image and reached the Nova shell. This
   establishes one BIOS boot, not UEFI support or broad hardware compatibility.
   A UEFI filename was configured previously but no UEFI binary was staged.

## Raspberry Pi 3 network boot

Use this as a separate boot path from the x86 BIOS/iPXE procedure above. The
Pi 3B+ can network-boot without an SD card; a Pi 3B requires its one-time network
boot OTP fuse to be set. ARM64/Pi 4 boot and U-Boot SD-card fallback are out of
scope. This procedure describes the implemented boot path; it does not establish
that a physical Pi has successfully booted MOSA. The Pi session automatically
requests a power cycle, so obtain the user's authorization before launching it
and do not interrupt an active target.

1. Prepare a dedicated TFTP root with root-level `bootcode.bin`, `start.elf`,
   `fixup.dat`, `config.txt`, `bcm2710-rpi-3-b-plus.dtb` and
   `bcm2710-rpi-3-b.dtb`. Ensure `config.txt` contains `enable_uart=1` and has
   either a valid `kernel=` filename or the default `kernel7.img`. The validator
   reports missing files/settings and never edits the config.
2. Build the renamed tool if needed with
   `dotnet build Source\Mosa.Tool.HardwareDebugger\Mosa.Tool.HardwareDebugger.csproj`.
   Use the host's current local IPv4 address, the target MAC, its serial COM port
   and the prepared root. Example (substitute actual values):

   ```powershell
   dotnet bin\Mosa.Tool.HardwareDebugger.dll raspberry-pi 192.168.86.4 02:00:00:00:00:01 COM3 C:\path\to\pi-root --image C:\path\to\built-arm32.img --timeout 300
   ```

   `--image` copies the built ARM32 image to `kernel7.img` in the root before
   validation. The default timeout is 300 seconds; `--log <new-file>` selects a
   log path instead of the automatically timestamped current-directory log.
3. The command starts TFTP UDP 69 and allowlisted Pi ProxyDHCP UDP 67, waits for
   both services, then requests the configured external power off/on sequence.
   DHCP leases still come from the network's DHCP server. Verify the serial log
   for Pi boot-ROM/TFTP activity and MOSA startup or `##PASS##`; a completed TFTP
   transfer alone does not prove MOSA booted. Ctrl+C stops the session services.
   The same secret-handling and network-safety requirements above apply.

## Transfer acceleration and gzip

- The updated TFTP server negotiates `blksize`, `windowsize`, and `tsize`.
  The server caps requested block size at 32 KiB and window size at 16; the
  client must request an option for it to be used. Large datagrams can fragment
  and large windows can overflow buffers. A running process continues using its
  original build until it is deliberately restarted.
- Upstream iPXE's TFTP client requests `blksize` and `tsize`; the inspected
  upstream implementation does not request RFC 7440 `windowsize`. Do not claim
  a window speedup for iPXE without verifying the actual client build. In an
  isolated QEMU test, its bundled iPXE negotiated 1,432-byte blocks with the
  updated server, transferred Nova, and booted it after the keyboard prompt.
  On 2026-12-23 the user also reported a successful physical PXE test with the
  updated TFTP server on port 69. The negotiated size and elapsed time were not
  recorded; do not infer them or claim a measured speedup.
- Windows `curl.exe` can test an isolated TFTP server with
  `curl.exe --tftp-blksize 8192 tftp://127.0.0.1:17690/nova.img -o <output>`.
  Substitute the actual test address, port, filename, and a separate output
  path. Compare the downloaded file with the source, for example with
  `Get-FileHash`, and check the server log for the negotiated block size. This
  curl test downloaded the full Nova image with 8,192-byte blocks and a matching
  SHA-256 hash. It used window size 1; it does not validate window negotiation.
- A compressed image is **not yet a verified boot path**. iPXE `imgextract`
  requires a build with `IMAGE_GZIP` and `IMAGE_ARCHIVE_CMD`. A QEMU-bundled
  iPXE test reported `imgextract: command not found`. The existing physical
  chainloader has not been verified to contain these features. Prepare a
  separate gzip-capable iPXE binary and isolated staging root, then verify
  extraction and a full QEMU boot before any physical deployment. Do not change
  the live script or image while it is in use.

## Unit-test continuation

The successful physical run used Nova and did not execute MOSA unit tests. Do
not report unit-test success based on that boot. Once the USB serial adapter is
available, build `Mosa.Tool.HardwareDebugger`, `Mosa.Utility.UnitTests`,
`Mosa.UnitTests.BareMetal.x86` and `Mosa.Plug.Korlib.x86`, then run:

```powershell
dotnet bin\Mosa.Tool.HardwareDebugger.dll physical-tests 192.168.86.4 18:03:73:4B:8E:1F COM3 C:\path\to\undionly.kpxe C:\path\to\memdisk C:\path\to\new-run CallOrderTests.CallOrderI4I4_2
```

Substitute current values. The output directory must not exist. The C# coordinator
starts a local serial bridge, builds the exact test image, connects the runner,
stages BIOS PXE files in that new directory, starts TFTP and ProxyDHCP, and
prompts for a manual target boot. It logs prefixed text and the test summary in
`session.log` and stops only its own processes. It never controls power. A
failure or disconnect aborts without resetting the target. Port conflicts fail
rather than stopping existing services. Physical serial and test execution are
not yet verified. For a disposable QEMU relay check, build the same projects and
run `python Diagnostics\DeveloperValidation\PhysicalUnitTestValidation.py`.

Prefer readable, filterable text for future diagnostics, potentially including
standard records for method entry/exit, parameters and data points. This is a
future design direction, not permission to rewrite existing drivers or output.
The current x86 host-driven unit-test exchange is binary; do not interleave text
with it. Serial debugging remains off unless explicitly required.
