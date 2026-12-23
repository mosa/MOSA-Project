Hardware smoke testing
======================

This experimental workflow builds a small TestWorld smoke-test image and records
its result over COM1. It checks that the system reaches managed code and can
perform a small arithmetic and array test. It is not the complete MOSA unit test
suite, a hardware compatibility certification, or proof that the machine is safe
to use for other workloads. x64 support remains experimental. ARM targets are
not yet supported by the image builder.

You need the .NET 10 SDK, Python 3, and a controller that can connect to a raw
serial-to-TCP service. The test machine needs a working PC-compatible COM1 port;
USB serial ports attached only to the test machine are not currently supported.
Configure the serial adapter for 115200 baud, 8 data bits, no parity, and one stop
bit. Connect the controller before powering on the test machine so it does not
miss the start of the test. The TCP service must be ready before boot and must
not add protocol characters to the serial stream. Use a trusted network: the
serial stream is not authenticated or encrypted.

Safety
------

The builder creates image files only. It does not choose, format, or write a
physical device, or control the test machine's power. The optional automated
workflow runs deployment and restart commands you configure, which **can** write
to devices or reset machines. Carefully verify the target and commands before
running them. Deploying to a USB drive is destructive. Disconnect or otherwise
protect internal and other valuable drives before testing. TestWorld initializes
device and disk services, and this experimental workflow has not been validated
on arbitrary physical hardware. Back up important data first.

Build and collect
-----------------

From the repository root, build a fresh image for each run::

	python Diagnostics\HardwareTesting\hardware_test.py build --architecture x86 --output C:\mosa-runs

Use ``x64`` instead of ``x86`` for the experimental UEFI image; x86 uses the
normal x86 image configuration. The command prints the path to a new run's
``manifest.json``. The same directory contains ``disk.img`` and ``kernel.bin``.
Images are compiled at ``-o0``. The manifest contains the run ID and image
SHA-256 so the image can be checked before manual deployment. Do not reuse an
image for a new run: the ID is embedded in the image.

Start the collector, then boot that image on the target machine::

	python Diagnostics\HardwareTesting\hardware_test.py collect --manifest C:\mosa-runs\RUN_ID\manifest.json --host 192.0.2.10 --port 4000 --timeout 120 --report C:\mosa-runs\RUN_ID\report.json --log C:\mosa-runs\RUN_ID\serial.log

Replace the address, port and ``RUN_ID`` with your own. The collector connects
to an existing TCP server; it does not create the serial bridge. It requires the
matching ID, architecture, test pass and completion records, in order. A
failure, malformed record, disconnect, or timeout produces a failed report and
a nonzero exit code. The log and report must be new paths; existing files are
never overwritten. Keep the report, serial log and manifest together when
reporting a problem.

Automated deployment and restart
--------------------------------

If the lab has a boot service and remote power controller, configure commands
in a JSON file on the controller. For example, the following copies the image to
a separately configured network boot service, then uses IPMI to power-cycle an
already powered-on target::

    {
      "deploy": ["scp", "{image}", "bootuser@bootserver:/srv/mosa/disk.img"],
      "restart": ["ipmitool", "-I", "lanplus", "-H", "bmc.example", "-U", "tester", "-E", "chassis", "power", "cycle"]
    }

This is an example, not a complete network boot setup. The boot service must be
configured separately to boot this raw disk image on the intended machine; a
normal PXE server cannot necessarily boot a raw disk image directly. Install and
configure the chosen tools, access, serial bridge, target boot order and power
controller first. The IPMI example reads its password from the ``IPMI_PASSWORD``
environment variable. Do not put credentials in the JSON file or command
arguments. Use a protected management network. Most consumer machines do not
provide IPMI, so use an appropriate external controller and command instead.

Run the workflow explicitly::

    python Diagnostics\HardwareTesting\hardware_test.py run --manifest C:\mosa-runs\RUN_ID\manifest.json --config C:\mosa-runs\controller.json --host 192.0.2.10 --port 4000 --report C:\mosa-runs\RUN_ID\report.json --log C:\mosa-runs\RUN_ID\serial.log --confirm-deploy-and-restart

The controller checks the image against its manifest, runs the deploy command,
connects to serial, runs the restart command, and then collects the result. It
will not restart if deployment or serial connection fails. Commands are argument
arrays, not shell scripts; use trusted executables and configurations only.
``{image}`` is required in the deploy command; ``{run_id}`` and
``{architecture}`` are also available. Commands must finish successfully and not
detach background work. ``--command-timeout`` bounds each command in seconds;
``--timeout`` bounds the overall deployment, connection and result wait.
The report and serial log paths must not already exist. Review command output
on the controller as well as the report when diagnosing deployment failures.

QEMU verification
-----------------

To check the same image and collector before using hardware, run::

	python Diagnostics\HardwareTesting\verify_qemu.py --manifest C:\mosa-runs\RUN_ID\manifest.json --qemu Tools\qemu\qemu-system-i386.exe --report C:\mosa-runs\RUN_ID\qemu-report.json --log C:\mosa-runs\RUN_ID\qemu-serial.log

For x64, use ``qemu-system-x86_64.exe`` and add
``--firmware Tools\qemu\share\edk2-x86_64-code.fd``. This uses QEMU's
``max`` CPU model and a temporary snapshot so the image is not modified.
QEMU success does not establish that the image will work on real hardware.

The framework does not yet provision USB drives, configure network boot or a
serial bridge, or run the full unit suite on a physical target. Automated
power control requires an independently configured restart command and hardware.
