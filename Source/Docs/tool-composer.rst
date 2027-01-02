Composer
========

The MOSA Composer combines a kernel and optional components into a system
package or a disk image. The Lab Controller also uses Composer when it stages
a package for a device. See :doc:`tool-lab` for the Lab workflow.

Creating a package or image
---------------------------

For example, create a system package from a loose kernel and two components::

  dotnet bin/Mosa.Tool.Composer.dll -kernel kernel.bin -o system.zip component.txt component.zip

A component can be a text specification or a zip package. Files referenced by
a text specification are resolved relative to that specification. Components
are processed in the order given.

To build a loose disk image, use ``-image`` without ``-o``::

  dotnet bin/Mosa.Tool.Composer.dll -kernel kernel.bin -image system.img

To build an image package instead, supply both options::

  dotnet bin/Mosa.Tool.Composer.dll -kernel kernel.bin -image system.img -o image.zip

In the last example, ``system.img`` is the image name *inside* ``image.zip``;
no separate image file is written. Without ``-image``, ``-o`` writes a system
package and no disk image is built. ``-specification image.txt`` supplies an
optional image layout specification when building an image.

BIOS boot code
--------------

A specification can select a container file with ``bootcode=filename``. This
alone does not supply the kernel's bootloader files or configuration; include
those files with the appropriate ``file`` commands. The Lab supplies its own
bootloader material when it hosts Composer (see :doc:`tool-lab`).

When the selected boot code exactly matches the embedded Limine v12 BIOS disk
payload, Composer installs its complete bootloader after writing the
filesystem: first-stage boot code, second-stage payload, and the pointer to
that payload. On MBR images, the second stage uses reserved space before the
partition. On GPT images, it follows the primary partition entry array.
Installation preserves partition tables and filesystem contents and fails if
the stage storage is occupied or overlaps a partition.

Custom boot code is written as supplied; Composer does not deploy additional
stages for it. UEFI boot files continue to be placed by the file commands and
do not use this BIOS installation step. Merely including
``limine-bios.sys`` without selecting the matching disk boot code does not
install a BIOS bootloader.

Kernel platform
---------------

For a loose ELF kernel, Composer reads the ELF header to determine ``x86``,
``x64``, ``arm32``, ``arm64``, or ``riscv64``. For a kernel package, it reads
``platform=`` from the package specification. ``-platform`` is advisory: if
it disagrees with the determined platform, Composer prints a warning and uses
the determined value. An unrecognized or missing platform cannot be used to
build an image.

Kernel generation and build ID
------------------------------

Composer also reads CPU generation and build ID notes from the kernel file,
including the file named by ``kernel=`` in a kernel or system package. When
available, these are recorded as ``generation=`` and ``buildid=`` in output
package specifications. The build ID is written as lowercase hexadecimal.

For x86 and x64 kernels, the compiler's ``Core2``, ``SandyBridge``, and
``Haswell`` generations appear as ``base``, ``sandybridge``, and ``modern``.
Older kernels may have no generation or build ID; either value can then be
omitted without an error. For a package containing an older kernel, Composer
uses the corresponding specification pair if the kernel has no such note.
When a note and specification pair disagree, Composer warns and uses the note.
An unrecognized generation or unsupported MOSA note version is not reported
as a generation.

Package records
---------------

A Composer package is a zip containing ``package-specification.txt`` at its
package root. Earlier package specifications travel as numbered records, such
as ``package-specification-1.txt``. If an output package was requested and a
run fails, Composer attempts to write the available records and an ``error.txt``
to that package. The tool reports the error and exits with a nonzero status.

The command-line ``-kernel`` input is treated as a kernel-stage input, whether
it is a loose kernel, a specification, or a kernel package. A program hosting
Composer can explicitly identify a system-stage input when using the library.

Specification format
--------------------

A specification is a text file containing settings and commands, one per line.
Blank lines are ignored. A ``#`` at the start of a line or after whitespace
starts a comment; quoted paths can contain spaces. Setting names are
case-insensitive, and a setting is split at the first ``=``.

Common entries include:

* ``name=value`` sets a value, such as ``disktype=gpt``. The settings used
  depend on the kind of specification.
* ``file source [target]`` includes a file. If the target is omitted, the
  source's relative name is used. ``file [0] source target`` explicitly selects
  partition 0 for that file.
* ``mkdir path`` creates a directory.
* ``attribute read-only path`` sets a FAT attribute. ``attrib`` is a shorter
  spelling of ``attribute``; supported attributes are ``read-only``,
  ``hidden``, ``system``, and ``archive``.
* ``metadata filename`` identifies a record carried with a package, rather
  than a file to place in the image. Kernel specifications can use this for
  files such as a compiler map.
* ``select 0`` selects partition 0 for subsequent file commands in an image
  specification.

For example, place these two files in the same folder:

``component.txt``::

  # Add a file to the system
  file hello.txt

``hello.txt``::

  Hello from MOSA!

Then run::

  dotnet bin/Mosa.Tool.Composer.dll -kernel kernel.bin -o system.zip component.txt

Composer reads ``hello.txt`` relative to ``component.txt`` and includes it in
``system.zip``. The example uses only a component specification; an image
specification can additionally describe the disk and partitions.
