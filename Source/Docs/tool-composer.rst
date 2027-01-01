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

Kernel platform
---------------

For a loose ELF kernel, Composer reads the ELF header to determine ``x86``,
``x64``, ``arm32``, ``arm64``, or ``riscv64``. For a kernel package, it reads
``platform=`` from the package specification. ``-platform`` is advisory: if
it disagrees with the determined platform, Composer prints a warning and uses
the determined value. An unrecognized or missing platform cannot be used to
build an image.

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
