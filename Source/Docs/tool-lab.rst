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

Interactive dashboard
---------------------

To watch all registered devices in a full-screen terminal, start::

  dotnet bin/Mosa.Tool.Lab.dll -interactive --host 127.0.0.1 --port 4100

The device list updates from Lab events and refreshes about every 2.5 seconds
while the connection and command worker are responsive. Select a device with
Up and Down; its serial output appears below the list. The console follows
boot milestones for all devices but streams full serial text only for the
selected device. Selecting a device with a run log first loads that log, then
streams new text. Without a run log, only live selected-device text is shown;
unselected full serial text is not retained by the dashboard. If a serial
connection cannot be opened, the error appears in the Lab log pane; press
``s`` to retry.

The compact bottom bar shows the selected device's name and highlights the
shortcut letters. The selected-device shortcuts are ``o`` power
on, ``f`` power off, ``y`` power cycle, ``c`` clone, ``w`` wake, ``d`` guest
shutdown, ``b`` reboot, ``x`` reset, ``r`` run, and ``a`` abort. Use ``s`` to
refresh, ``Tab`` to switch between the devices and serial panes, and ``/`` to
enter a Lab command. Uppercase ``Q`` (Shift+Q) closes the dashboard without
stopping the service.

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
* ``clone``: copy a device registration and filed image under a new name.
* ``power``: control device power.
* ``unregister all``: unregister every idle device.
* ``unregister virtual``: unregister idle virtual devices of every virtual kind.
* ``unregister qemu``: unregister idle ``virtual-qemu`` devices.
* ``unregister physical``: unregister idle physical devices.
* ``cleanup``: remove device folders that are not registered with the service.
* ``shutdown``: stop the lab service and shut down running devices.

Category unregister commands skip devices owned by another session and all
running devices. They unregister every other idle device in the category,
including devices owned by the issuing session. A separate, registered device
folder is never removed by ``cleanup``.

Cloning a device
----------------

Clone a selected device with::

  clone name=test-vm-copy

Or name the source explicitly::

  clone device=test-vm name=test-vm-copy

The clone copies the source's configuration and its whole filed ``image/``
folder under a new name and MAC. A virtual QEMU clone receives a fresh unused
``52:54:00`` MAC when ``mac=`` is omitted. Physical devices require an explicit
``mac=``. Staged instances, run history, boot options, and runtime state are not
copied. Running or changing the source does not affect an existing clone.

Cloning does not claim or lease the new device. The cloning session's first
mutating command on the clone claims it like any unowned device. A taken name
or MAC is rejected as already registered.

In the interactive console's devices view, ``c`` clones the selected device
using a derived ``-n`` name. ``y`` performs a power cycle.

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

Each QEMU window name includes the Lab instance, device name, and a launch
sequence number, for example ``mosa-lab-ABC-123-test-vm-1``. The sequence
increments for each QEMU launch in that Lab service and starts again when the
service restarts. The Lab waits for QEMU's management connection to confirm
startup; a failed connection is reported and the child is stopped. Window
positioning runs separately so it does not delay power-on confirmation. If
QEMU exits, the Lab clears the device's powered-on state, including through a
periodic child-process check.

ARM64 QEMU devices using ``qemu-machine=virt`` receive ``gic-version=3`` unless
an explicit GIC version is already present. The Lab disables the NIC's x86
boot ROM for ARM64. These launch defaults do not imply a supported ARM64 Nova
kernel or SMP path.

Image boot uses embedded bootloader files when the input does not supply them.
For x86 and x64 BIOS images these are Limine v12's disk boot code and
``limine-bios.sys``; x64 UEFI uses ``BOOTX64.EFI``. ARM64 UEFI uses the existing
Limine v4 ``BOOTAA64.EFI`` and ``limine.cfg`` configuration. The x86 and x64
configuration file is ``limine.conf``. The Lab generates the configuration,
including its connect-back options, for the selected platform.

To override bootloader files, place one ZIP package per platform in
``<home>/bootloaders/``. Its root ``package-specification.txt`` must declare
``platform=`` and reference the files it supplies. The Lab selects by that
value, not the ZIP filename, and reads the folder at each composition. For each
required file, home-package material takes priority, then input-package
material, then the embedded fallback. A partial home package can therefore be
completed from the input or embedded files. More than one home package for the
same platform is an error. Replacing a package takes effect on the next compose
without restarting the service; image boot fails if required material is still
unavailable.

For the embedded Limine BIOS disk boot code, Composer installs both the first
stage and the second stage with its pointer, preserving the partition table
and filesystem. Already filed disk images or image packages are not repaired
by this step. To replace an image composed by an older Lab, re-stage its stored
kernel or system package after updating and restarting the service. If you
filed only the old disk image or image package, file the source kernel or system
package again before staging.

PXE devices compose without those on-image files. Their BIOS and UEFI network
boot programs are served directly from embedded streams through each device's
virtual TFTP folder; serving them writes no boot-program files to ``<home>/pxe``
or the device's instance folder. Other PXE files are left untouched.

After an image is available, ``package device=test-vm`` creates an image
package in the device's folder. Its specification describes the partition
layout and the kernel read back from the image; it is not the original build
record. For Composer options and package names, see :doc:`tool-composer`.

Power state
-----------

The dashboard and ``status`` report tracked power stages: ``starting``, ``on``,
``stopping``, and ``off``. A non-off episode can include ``power-since``. These
fields describe the Lab's power transition, not a fresh physical hardware
measurement. Use ``power status device=test-vm`` when you need a measurement
from a configured physical power controller.

Ownership and disconnects
-------------------------

A device is owned by at most one connected session. Registering a device makes
the registering session its owner, including replacement and
``if-missing=true`` registration of an existing device. The first mutating
command on an unowned device also claims it for the issuing session. Selecting,
reading, following a device, and streaming serial never claim ownership.

Ownership lasts until the owner disconnects, the owner unregisters the idle
device, or the lab stops. It does not lapse after inactivity and requires no
renewal. A reconnected session owns no devices until it registers or mutates
one again. A monitoring session can select, follow, and stream a device owned
by someone else without taking ownership; its own mutating command for that
device is refused as ``ERR device-busy``.

A run's lease is separate from device ownership. It belongs to the run until
completion plus its grace period, independent of the session that started it.
Connected owner rules still apply to registration, replacement, unregister,
and abort operations. A shared-switch power lock is active only for running
devices; an idle owned device does not lock a switch mate.

Scripts that stay idle may issue lightweight reads to confirm connection
liveness. Those reads do not renew device ownership.

Teardown
--------

Lab shutdown attempts to stop every running device. A physical guest that
supports the lab's guest shutdown request is asked to shut down orderly; if it
does not acknowledge and comply, the lab falls back to its configured power
action. Running QEMU processes are ended by the lab.
