###################
Create core library
###################

To implement its own core library, MOSA generates a "dummy" one that includes all the public APIs but without the actual implementation code. The **Create core library** utility takes care of doing that work. To clone the official .NET core library repository, it requires ``git``. Here are the available command line arguments for the utility:

.. csv-table::
   :header: "Short name","Long name","Description"
   :widths: 100, 100, 50

    -o,\-\-output,Sets the output directory.
    -c,\-\-copy-files,"If enabled, only copies and patches the source files and stops."

TinyCoreLib mutex support
=========================

``System.Threading.Mutex`` provides atomic, recursive ownership by the current
thread. Only the owner may release it; a non-owner receives
``ApplicationException``. ``WaitOne()`` waits until acquisition, while timed
waits return ``false`` when their deadline expires. Waiting retries briefly,
then yields through the existing scheduler path. It is not a queued wait and
does not guarantee fairness or detect abandoned mutexes.

Named lookup and creation are synchronized within the process. ``OpenExisting``
and ``TryOpenExisting`` return the registered instance; constructors using the
same name share its state. Unlike .NET's independent native handles, these
aliases share disposal: closing an unowned alias invalidates all aliases.
Disposing a held mutex throws ``InvalidOperationException`` without releasing
it. Release every recursive acquisition before disposal.

Kernel plugs supply the thread identity and monotonic clock because
TinyCoreLib's thread and clock APIs are still stubs. Timed contention currently
requires the platform's boot uptime clock (100 ms resolution). Deadlines include
an extra clock quantum to avoid expiring early; scheduling can add further delay.
If that clock is unavailable, a positive timed wait throws
``PlatformNotSupportedException`` rather than using an iteration count as time.
Uncontended, zero-timeout, and infinite waits do not require that clock.

Host regression tests in ``Mosa.Kernel.BareMetal.xUnit`` link the actual mutex
and wait-handle sources and use real .NET threads for contention. They do not
validate bare-metal scheduling or kernel clock execution.

Running the utility
===================

To run the utility, simply execute the following command on any platform:

.. code-block:: bash

	dotnet bin/Mosa.Utility.CreateCoreLib.dll -o Output

The process can take between a few seconds to a few minutes depending on the speed of your internet connection and PC. At the end, you should get a ``System.Runtime.dll`` file at the directory where you executed the utility. At the end, you should get a console output that looks like this:

.. code-block:: text

  Cloning .NET runtime GitHub repository...
  Cloning into 'runtime'...
  remote: Enumerating objects: 65953, done.
  remote: Counting objects: 100% (65953/65953), done.
  remote: Compressing objects: 100% (42248/42248), done.
  Receiving objects: 100% (65953/65953), 88.04 MiB | 9.16 MiB/s, done.
  remote: Total 65953 (delta 25898), reused 34761 (delta 20956), pack-reused 0 (from 0)
  Resolving deltas: 100% (25898/25898), done.
  Updating files: 100% (58901/58901), done.
  Parsing input files...
  Patching System.DirectoryServices.manual.cs...
  Patching System.Net.Http.Json.cs...
  Patching System.Net.Http.WinHttpHandler.cs...
  Patching System.Configuration.ConfigurationManager.cs...
  Patching System.Data.Common.cs...
  Compiling source files...
  Decompiling assembly...
  Removing project file...
  Removing Properties folder...
  Patching System.Collections.Generic/PriorityQueue.cs...
  Patching System.Collections.Generic/PriorityQueue.cs...
  Patching System/Nullable.cs...
  Patching System/ReadOnlySpan.cs...
  Patching System.Runtime.InteropServices/Marshal.cs...
  Patching System.Runtime.InteropServices/MemoryMarshal.cs...
  Patching System.Runtime.CompilerServices/Unsafe.cs...
  Patching System.Numerics/Vector.cs...
  Patching System.Runtime.Intrinsics/Vector64.cs...
  Patching System.Runtime.Intrinsics/Vector128.cs...
  Patching System.Runtime.Intrinsics/Vector256.cs...
  Patching System.Runtime.Intrinsics/Vector512.cs...
  Patching System.Threading/Volatile.cs...
  Patching System.Threading/Interlocked.cs...
