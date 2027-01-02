Lab controller
==============

The **MOSA Lab Controller** is a persistent lab service and a console client in
one executable, ``Mosa.Tool.Lab``. It registers physical and virtual devices,
files images, starts runs, collects serial output, and records run results.

The service owns devices and the lab's home folder. The console is only a client:
closing it never shuts down the service.

Starting a service
------------------

Start a persistent lab service with::

  dotnet bin/Mosa.Tool.Lab.dll -service

The default service home is ``~/MosaLab`` and the default port is 4100. Supply
an explicit home or port when needed::

  dotnet bin/Mosa.Tool.Lab.dll -service --home C:\LabHome --port 4100

A second start using the same home and port is a no-op. The service remains
running until it receives a shutdown command, is interrupted, or its parent job
ends. It does not boot or power devices during normal startup. If
``lab.script`` exists in the home, the service runs that setup script unless
``--no-autorun`` is supplied.

The service can be stopped with::

  dotnet bin/Mosa.Tool.Lab.dll -shutdown

A shutdown command affects only a service that is running. The command exits
with code 0 even when no service answers.

Using the console
-----------------

With no mode argument, ``Mosa.Tool.Lab`` is a console client::

  dotnet bin/Mosa.Tool.Lab.dll

An explicit console connection is::

  dotnet bin/Mosa.Tool.Lab.dll -console --host 127.0.0.1 --port 4100

The console waits up to at least five seconds for the service to finish
starting. Interactive prompts send commands to the service. Closing the console
does not stop the lab.

At the prompt:

* ``quit`` closes the console only.
* ``exit`` closes the console only.
* ``shutdown`` stops the lab service through the protocol.

Neither ``quit`` nor ``exit`` is a protocol command.

Running a script
----------------

Pass ``--script`` to run a script as a client and exit when the script finishes::

  dotnet bin/Mosa.Tool.Lab.dll -console --host 127.0.0.1 --port 4100 --script setup.txt

Script lines are sequential lab commands. ``#`` begins a comment. Prefix a line
with ``?`` to make it a best-effort command that can fail without stopping the
script. ``quit`` or ``exit`` in a script closes the client locally and does not
stop the service.

Console script exit codes are:

* 0: every requested run passed.
* 1: at least one run failed validation.
* 2: a script or connection error occurred.

Script variables
----------------

Scripts can assign variables with ``@name`` syntax. Names are case-sensitive and
can contain letters, digits, ``-``, and ``_`` after the initial letter. An
assignment such as ``@name = test-vm`` does not send a command.

The following built-in variables are available:

* ``@home``: lab home folder.
* ``@scriptdir``: folder containing the script.
* ``@instance``: lab instance ID.
* ``@port``: lab command port.
* ``@sequence``: successive decimal values starting at 1.
* ``@random-mac``: a unique throwaway QEMU MAC.
* ``@date``: the service host's current local date in ``YYYY-MM-DD`` form.
* ``@time``: the service host's current local time in ``HH-MM-SS`` form.

Passed-in values can be supplied repeatably with ``--set name=value``. A passed-in
value takes priority over assignments in the script.

For example::

  @name = test-@sequence
  register name=@name kind=virtual-qemu platform=x86
  file device=@name kernel="@scriptdir\mosa.bin"
  run device=@name

``delay 10s`` pauses a script without sending a protocol command. It can also use
combinations such as ``delay 1m30s``.

Lab commands
------------

Common commands include:

* ``register``: create or replace a device registration.
* ``select``: set the console session's target device.
* ``list devices``: list registered devices and their states.
* ``file``: file a kernel, package, or image for a device.
* ``stage``: prepare the device's current artifact without booting.
* ``run``: stage and start a run.
* ``package``: create an image package from a device's current image.
* ``power``: control device power.
* ``unregister all``: unregister every idle device.
* ``unregister virtual``: unregister idle virtual devices of every virtual kind.
* ``unregister qemu``: unregister idle ``virtual-qemu`` devices.
* ``unregister physical``: unregister idle physical devices.
* ``cleanup``: remove device folders that are not registered with the service.
* ``shutdown``: stop the lab service and shut down running devices.

Category unregister commands ignore devices that are leased or running. They
never report or forcibly stop those devices. A separate, registered device
folder is never removed by ``cleanup``.

Filing and staging
------------------

File a loose kernel or a Composer package for a registered device, then stage
or run it::

  file device=test-vm kernel="C:\build\kernel.bin"
  stage device=test-vm
  run device=test-vm

``file kernel=`` stores a system package; it does not build an image yet.
Alternatively, ``file image=`` accepts a package, disk image, or loose kernel.
``stage`` and ``run`` also accept an ``image=`` path, which is filed first. A
path refers to the lab service's filesystem. Filing a new package replaces the
previous artifact rather than merging packages.

For a stored kernel or system package, the Lab uses Composer to build an image
for the selected device at stage time. An image package is unpacked instead.
The filed image remains pristine; the Lab boots an instance copy. Composer's
records, including ``package-specification.txt``, are kept alongside the image.
If composition fails, the Lab records ``error.txt`` and does not start a boot.

The platform comes from the kernel's ELF header or the package specification.
A device's configured ``platform=`` is its capability ceiling: an ``x64``
device can also run ``x86``; the other supported platforms must match. A
``platform=`` supplied with ``file``, ``stage``, or ``run`` is advisory: a
disagreement produces a warning and the determined platform is used.

For an x86 or x64 QEMU device, an explicit ``qemu-cpu=`` takes priority.
Otherwise the Lab uses the kernel generation recorded by Composer: ``base``
selects ``core2duo``, ``sandybridge`` selects ``SandyBridge``, and ``modern``
selects ``Haswell``. If the generation is not known, it defaults to
``Haswell``. Non-x86 QEMU devices keep their existing CPU defaults unless a
model is explicitly configured. The Lab does not check generation compatibility
with a device.

For image boot, place one bootloader ZIP package per platform in
``<home>/bootloaders/``. Each package's root ``package-specification.txt``
must declare ``platform=`` and reference the complete bootloader file set for
that platform, including its BIOS and UEFI files. The Lab selects by that
platform value, not the ZIP filename, and reads the folder at each composition.
Replacing a package takes effect on the next compose without restarting the
service. This lets a loose kernel compose for an image-boot device.

If no home package covers the image's determined platform, the Lab uses the
bootloader files carried by the input package instead. Image boot fails at
injection if neither source supplies the required files. A covering but
incomplete home package does not fall back to the input.

PXE devices compose without those on-image files. Their BIOS and UEFI network
boot programs are served directly from embedded streams through each device's
virtual TFTP folder; serving them writes no boot-program files to ``<home>/pxe``
or the device's instance folder. Other PXE files are left untouched.

After an image is available, ``package device=test-vm`` creates an image
package in the device's folder. Its specification describes the partition
layout and the kernel read back from the image; it is not the original build
record. For Composer options and package names, see :doc:`tool-composer`.

Leases and disconnects
----------------------

Device leases are implicit. Selecting a device or issuing a mutating command can
lease it for the session. A session that disconnects drops its leases and
selection immediately. A run retains its own lease until the run completes and
its grace period ends, even if the console disconnects.

A session that remains connected is subject to inactivity expiry if it stays
silent; normal commands keep its leases active.

Teardown
--------

Lab shutdown attempts to stop every running device. A physical guest that
supports the lab's guest shutdown request is asked to shut down orderly; if it
does not acknowledge and comply, the lab falls back to its configured power
action. Running QEMU processes are ended by the lab.
