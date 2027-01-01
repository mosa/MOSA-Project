################
Console launcher
################

The **MOSA Console Launcher** is a console application that automates the entire build process including launching of a virtual machine.

.. tip:: Check out the :doc:`launcher <tool-launcher>` for a GUI version of this tool.

Usage
-----

Here's a quick example that compiles ``Mosa.BareMetal.HelloWorld.x86.dll`` demo with ``-oMax`` (all optimizations enabled) and launches it using ``QEMU``:

.. code-block:: text

  Mosa.Tool.Launcher.Console -oMax Mosa.BareMetal.HelloWorld.x86.dll

.. code-block:: text

    Current Directory: X:\MOSA-Project-tgiphil\bin
    Compiling: 0.89 secs: Compile Started
    Compiling: 0.94 secs: Compiling Methods
    Compiling: 4.32 secs: Compiling Methods Completed
    Compiling: 4.56 secs: Linking Started
    Compiling: 4.59 secs: Linking Completed
    Compiling: 4.66 secs: Compile Completed
    Generating Image: img
    Launching Application: ..\Tools\QEMU\qemu-system-i386.exe
    Arguments:  -L "..\Tools\QEMU" -cpu qemu32,+sse4.1 -serial null -hda "C:\Users\phil\AppData\Local\Temp\MOSA\Mosa.BareMetal.HelloWorld.x86.img"

Command Line Options
--------------------

When monitoring guest serial output, the launcher displays only lines containing
``##`` by default. Use ``-serial-output-all`` to display every guest serial
line, or ``-serial-output-markers`` to restore the default. This only filters
what is displayed: test result detection and timeout handling still receive all
serial data. Launcher status and errors remain visible. The ``-debug`` option
explicitly enables guest serial diagnostics and displays the full serial stream.
A later ``-serial-output-markers`` overrides that display choice.

Serial debug log and validation
-------------------------------

Use ``-serial-debug-log <path>`` to save the guest's serial output. It can be
used on its own; no validation runs unless a rules file is supplied. Saving the
log does not itself enable guest serial diagnostics. Enable them as appropriate
for the image, for example with ``-bootoptions serialdebug`` or ``-test``.

Use ``-validation-checks <rules-file>`` to check the saved log after the VM has
closed. If no log path is specified, the launcher uses ``serial.log`` in the
current working directory. ``-serial-debug-log %DEFAULT%`` also selects that
name. For example, after building the launcher and x86 TestWorld image, create
a rules file named ``rules.txt`` containing at least one check (see below), then
run::

    dotnet bin/Mosa.Tool.Launcher.Console.dll bin/Mosa.BareMetal.TestWorld.x86.dll -o0 -check -test -timeout 120 -validation-checks rules.txt -serial-debug-log serial.log

The launcher captures until the VM exits, a ``##PASS##`` or ``##KILL##``
marker is followed by a short quiet period, or the timeout expires. It then
closes the VM and saves the log. A connection error or timeout fails the run;
a marker alone does not establish that the rules passed. With rules, the log
need not contain ``##PASS##`` unless a rule requires it. Without rules,
``-test`` still requires the pass marker. Runs without log capture or rules
retain the existing ``-test`` behavior.

A rules file contains one check per line, with a nonnegative number, a name,
and an expression separated by the first two commas. Numbers must be unique
and strictly increasing. Blank lines are ignored; an empty file, malformed
line, or unknown expression fails validation. For example::

    1, boot completed, contains "##PASS##"
    2, no fatal error, not-contains "Fatal"
    3, worker messages, count "worker ready" >= 2
    4, completed workers, count "worker done" == 2
    5, version record, regex "version=[0-9]+,[0-9]+"

``contains`` and ``not-contains`` check literal, case-sensitive text; ``count``
counts non-overlapping literal occurrences; ``regex`` uses a .NET regular
expression. Expressions may contain commas. Checks do not assert the ordering
of messages; this is important when output from multiple processors can
interleave.

The console launcher succeeds only when capture succeeds and every rule passes.
It prints each failure with its number, name, and expression, and writes the
result to ``<log-path>.validation.txt`` alongside the log. To recheck a saved
log without compiling or launching a VM, use::

    dotnet bin/Mosa.Tool.Launcher.Console.dll -validate-serial-log serial.log -validation-checks rules.txt

This reads the existing log and writes its validation report; a failed check
returns a nonzero exit code. See :doc:`serial-diagnostics` for enabling and
interpreting guest diagnostics.

See the :doc:`command line arguments<command-line-arguments>` for a list of available options.
