
#####
Demos
#####

MOSA includes three demos applications to demonstrate various capabilities of the MOSA project.

.. tip:: You can start any demo by launching its respective script in the Demos folder.

CoolWorld
=========

It's MOSA's flagship demo. It can boot into either console mode (containing a shell with a few basic commands) or
graphical mode (which makes use of the GPU and some other features offered by MOSA). You can boot into console mode by
inserting the ``-bootoptions coolworldui=consolemode`` command line option when starting the MOSA launcher.

The experimental ARM32 console-mode scripts are ``Demos/Run-BareMetal.Console.CoolWorld.ARM32`` and ``Demos/Console/Run-BareMetal.Console.CoolWorld.ARM32``, with ``.bat`` and ``.sh`` variants. Both use the console launcher to show serial output. Build ``Mosa.Tool.Launcher.Console`` and ``Mosa.BareMetal.CoolWorld.ARM32`` first and install QEMU. The scripts use optimization level 0; the serial monitor stops after one hour without output. Optional launcher arguments can override the defaults, for example ``-timeout 120``. ARM32 currently lacks the keyboard and display support needed for an interactive shell, so reaching the shell prompt does not imply it can accept input.

The x64 UEFI/Limine console is an early, single-threaded CoolWorld console rather than the full x86 kernel.
Run it with ``Demos/Run-BareMetal.Console.CoolWorld.x64.bat`` on Windows or
``bash Demos/Run-BareMetal.Console.CoolWorld.x64.sh`` on Linux. With
``coolworldui=consolemode`` it uses a 32-bit RGB Limine framebuffer and a polled PS/2 keyboard (US layout,
firmware-initialized controller with translated set-1 scan codes). Its commands are ``help``, ``clear``, ``echo TEXT``,
and ``quit``. Input supports backspace but not history or cursor movement, and is limited to 128 characters or one
screen row, whichever is shorter. Console output is mirrored to COM1, but input is keyboard-only. ``quit`` halts
rather than powering off the machine. The path uses the 64 MiB initial heap without full kernel garbage collection,
and does not start the scheduler or device services. Disks, networking, the x86 shell
applications and graphical mode are not yet available. Without the console-mode option, x64 displays an
unsupported-mode message instead of starting the console. The x64 unit-test boot path remains separate.

The full x86 modes show the number of firmware-enabled processors and the number currently online in MOSA. Firmware
counts are unavailable where discovery is not supported. In x86 console mode, use ``ShowCPU`` to display the counts
again. A discovered processor is not necessarily online; multicore scheduling is not yet enabled.

The x64 console can be smoke-tested against an already-built console-mode image with Python and QEMU::

    python Tests\Test-Harness-Tools\DeveloperValidation\X64CoolWorldSmoke.py <qemu-system-x86_64> <edk2-x86_64-code.fd> <image> <output-directory>

The test sends PS/2 key events through QMP and checks command responses and framebuffer changes. The screenshots
below show the full x86 demo, not the limited x64 console.

Console mode:

.. image:: images/mosa-demo-coolworld-console.png

Graphical mode:

.. image:: images/mosa-demo-coolworld-graphical.png

TestWorld
=========

It's primarily used for testing and debugging, and thus doesn't serve any practical purpose other than finding bugs in
the MOSA compiler for example.

.. image:: images/mosa-demo-testworld.png

Starter
=======

It's used as a simple demo template project (just like the templates on NuGet), except it's directly bundled within the
MOSA solution.

.. image:: images/mosa-demo-starter.png
