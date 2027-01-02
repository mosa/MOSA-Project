################
Settings options
################

Here are all the settings options available:

Application Location Settings
-----------------------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    AppLocation.Bochs,Location of the Bochs application
    AppLocation.Bochs.BIOS,Location of the Bochs BIOS
    AppLocation.Bochs.VGABIOS,Location of the Bochs VGA BIOS
    AppLocation.GDB,Location of the GDB application
    AppLocation.Mkisofs,Location of the mkisofs application
    AppLocation.Ndisasm,Location of the ndisasm application
    AppLocation.QemuX86,Location of the QEMU application for 32-bit x86 (qemu-system-i386)
    AppLocation.QemuX64,Location of the QEMU application for 64-bit x86 (qemu-system-x86\_64)
    AppLocation.QemuARM32,Location of the QEMU application for ARM32
    AppLocation.QemuARM64,Location of the QEMU application for ARM64
    AppLocation.QemuBIOS,Location of the QEMU BIOS
    AppLocation.QemuImg,Location of the QEMU image application (qemu-img)
    AppLocation.VmwarePlayer,Location of the VMware Workstation Player application
	AppLocation.VmwareWorkstation, Location of the VMware Workstation Pro application
	AppLocation.Graphviz, Location of the graphviz application
	AppLocation.QemuEDK2X86, Location of the QEMU 32-bit x86 UEFI firmware
	AppLocation.QemuEDK2X64, Location of the QEMU 64-bit x86 UEFI firmware
	AppLocation.QemuEDK2ARM32, Location of the QEMU ARM32 UEFI firmware
	AppLocation.QemuEDK2ARM64, Location of the QEMU ARM64 UEFI firmware
	AppLocation.VirtualBox, Location of the VirtualBox application
	AppLocation.UnitTestBisector, Location of the unit test bisector application used by the bisector supervisor

On Linux, x64 UEFI firmware discovery also recognizes the non-secure ``OVMF_CODE_4M.fd`` and ``OVMF_CODE.fd`` files installed by the ``ovmf`` package. Set ``AppLocation.QemuEDK2X64`` explicitly if the firmware is installed elsewhere.

Compiler Settings
-----------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    Compiler.BaseAddress,Base address of the compiled application
	Compiler.InitialStackAddress,Initial stack's starting address (note: the stack grows downwards)
    Compiler.Binary,"If true, emits object file, otherwise no object file is created"
    Compiler.MethodScanner,"If true, enable the experimental method scanner"
    Compiler.Multithreading,"If true, enables multithreading during compiling process"
    Compiler.Multithreading.MaxThreads,"Maximum number of threads used by the compiler; defaults to the available logical processor count"
    Compiler.OutputFile,Filename of the object file
    Compiler.Platform,"Target platform: x86, x64, ARM32, ARM64"
    Compiler.SourceFiles,File name(s) of the source file(s)
    Compiler.TraceLevel,Trace level for debugging
    Compiler.CpuGeneration,CPU generation (also selected by -gen)

For x86 and x64, generation values are case-sensitive: ``Core2``, ``SandyBridge``,
``Haswell``, ``Base``, or ``Modern`` (the default). For ARM32, the accepted values
are ``Base`` (ARMv6) and ``Modern`` (ARMv7, the default). The selected architecture
validates the value after platform resolution. ARM64 accepts this setting without
validation; it does not currently affect ARM64 code emission.

All x86 and x64 generations include SSE2 and SSE4.1. ``Base`` is an alias for
``Core2``. ``SandyBridge`` also enables POPCNT and AVX. ``Haswell`` enables
POPCNT, BMI1, BMI2, AVX, and AVX2, and ``Modern`` is an alias for ``Haswell``.
For x86 and x64, the QEMU launcher selects the corresponding Core 2, Sandy Bridge,
or Haswell CPU model. Hardware acceleration may limit the features QEMU can provide.
Selecting a preset does not guarantee compatibility with every CPU or the target
execution environment.

The method scanner is off by default. When enabled with ``-scanner``, it compiles
methods discovered from application entry points, calls and allocated types rather
than compiling every method. Type initializers and unit tests are retained, and
runtime-selected parameterless constructors are conservatively retained when needed.
The scanner remains experimental: code reached only through untracked native or
dynamic entry points may need the scanner disabled. Test the resulting image before
using it.

Compiler Debug Settings
-----------------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    CompilerDebug.AsmFile,File name to emit ASM disassembly
    CompilerDebug.CompileTimeFile,File name to emit compile times for each method
    CompilerDebug.DebugFile,File name to emit MOSA-specific debug information
    CompilerDebug.InlinedFile,File name to emit a list of all inlined methods
    CompilerDebug.MapFile,File name to emit a map of all symbols
    CompilerDebug.CounterFile,File name to emit the global counters
    CompilerDebug.NasmFile,File name to emit disassembly using the NASM tool
    CompilerDebug.PostLinkHashFile,File name to emit a list of all methods with their hash value after linking
    CompilerDebug.PreLinkHashFile,File name to emit a list of all methods with their hash value prior to linking
    CompilerDebug.Statistics,"If true, enables statistics gathering"
	CompilerDebug.CounterFilter,Filters the global counters within the global counters file

Compiler Diagnostic Settings
----------------------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

	Compiler.CheckMode,"If true, causes the compiler to run internal validate checks (used to test the compiler)"
	Compiler.Diagnostic,Emit debug/diagnostics information

Debugger Settings
-----------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    Debugger.BreakpointFile,File name of the breakpoint file (not implemented)
    Debugger.WatchFile,File name of the watch file (not implemented)

Emulator Settings
-----------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

	Emulator,"Type of emulator: qemu, vmware, bochs"
	Emulator.Cores,"Number of cores presented to the virtual machine (default: 2; use -cores 1 for a single-core run)"
	Emulator.Display,"If true, shows the video display"
	Emulator.FullScreen,"If true, open QEMU full-screen when gui mode is selected (default: false; use -fullscreen)"
	Emulator.HostScreen,"If true, use the Windows primary display size in full-screen or center a window with a display sized to 80% of its work area (default: false; use -host-screen)"
	Emulator.GDB,"If true, enables GDB integration within the emulator"
	Emulator.MaxRuntime,Maximum run time of the virtual machine in seconds
	Emulator.Memory,Amount of memory to allocate for the virtual machine in MB
	Emulator.Network,"Virtual network adapter: none, e1000, e1000-82545em, e1000e, virtio-net, virtio-net-mmio, or vmxnet3; availability depends on the emulator (default: none)"
	Emulator.Machine,"QEMU machine type; microvm currently supports only the documented x86 MB1/PVH direct-kernel profile"
	Emulator.KernelCommandLine,"Command line appended to a direct-kernel image; quotes and newlines are rejected"
	Emulator.Serial,"Serial emulation type: none, pipe, tcpserver, tcpclient"
	Emulator.Serial.Host,Serial host name or IP address
	Emulator.Serial.Port,"Serial port; 0 (the default) selects a random port from 49152 to 64999 when settings are resolved."
	Emulator.Serial.Pipe,Serial pipe name
	Emulator.Graphics,"Graphics device: none, std, cirrus, vbe, virtio, vmware, ramfb. QEMU ARM64 defaults to none and accepts only none or ramfb; ramfb is unavailable on ARM32 raspi2b; microvm requires none."
	Emulator.Acceleration,"Enables CPU hardware acceleration on the emulator, if available"

Explorer Settings
-----------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

	Explorer.DebugDiagnostic,"If true, debug diagnostics are captured"
    Explorer.Filter,Specifies the default method filter name when Explorer is launched
	Explorer.Start,"If true, immediately compiles all methods upon launch"

GDB Settings
------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    GDB.Host,Host IP or name
    GDB.Port,Port number

Image Settings
--------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    Image.Destination,Reserved setting; not currently used
    Image.FileSystem,"File system of the primary partition: fat32 (default), fat16, or fat12"
    Image.FileSystem.RootInclude,Include files from the specified directory into the final image
    Image.Folder,Destination directory of the image file
    Image.Format,"Format of the virtual image file: bin, img, vhd, vdi, vmdk"
    Image.ImageFile,File name of the image file
    Image.Firmware,"Firmware to build the target image for: bios, uefi"
    Image.DiskBlocks,"Number of 512-byte blocks, or 0 to size automatically. FAT32 automatic sizes include the files and partition metadata and are rounded up to whole MiB. Explicit sizes below the required FAT32 minimum are rejected."
    Image.VolumeLabel,Volume label of the image

Import Settings
---------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    Import,File name of a settings file to import (not implemented)

Hardware Debugger Settings
--------------------------

HardwareDebugger accepts shared ``-s``/``-setting`` assignments and settings
files like the other MOSA tools. Use one settings file to group any values you
want to reuse; command-line arguments can still supply command-specific values.
Positional command arguments are collected in order under
``HardwareDebugger.Arguments`` rather than requiring a separate setting for each
argument.

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    HardwareDebugger.Command,"HardwareDebugger command name; can be supplied on the command line instead"
    HardwareDebugger.Arguments,"Ordered list of positional command arguments; use this shared list instead of a separate setting for every argument"
    HardwareDebugger.SerialPort,"Serial port selected by Mosa.Tool.HardwareDebugger; ``-serial`` overrides it; blank values fall back to DebugCOMPort under HKCU\Software\Mosa on Windows"
    HardwareDebugger.TargetMac,"Fallback target MAC for wake commands; defaults to DebugDeviceMAC under HKCU\Software\Mosa on Windows"
    HardwareDebugger.LogFile,"Optional session log path for remote-debug or raspberry-pi"
    HardwareDebugger.ImageFile,"Optional ARM32 image copied to kernel7.img by raspberry-pi"
    HardwareDebugger.Timeout,"raspberry-pi session timeout in seconds (default 300)"

Launcher Settings
-----------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    Launcher.Debugger,"If true, launches the MOSA debugger application after VM launch"
    Launcher.Exit,"If true, immediately exits after launch"
    Launcher.GDB,"If true, launches the GDB application after VM launch"
    Launcher.Launch,"If true, launches a virtual machine after compiling the application and generating the virtual machine image"
    Launcher.PlugKernel,"If true, automatically includes the plugs for the BareMetal kernel"
    Launcher.PlugKorlib,"If true, automatically includes the plugs for the core library"
	Launcher.Serial,"If true, monitors VM serial data"
	Launcher.Serial.MarkersOnly,"If true (default), display only guest serial lines containing ##; false displays every serial line"
	Launcher.Start,"If true, immediately starts the compiler upon launch"
	Launcher.Test,"If true, monitors VM serial for success or failure messages"

Serial Debug Log Settings
-------------------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

	SerialDebugLog,"Path for the captured serial debug log; %DEFAULT% selects serial.log"
	SerialValidateRules,"Path to rules evaluated against the log after the VM closes; when set without a log path the default is serial.log"
	SerialValidateOnly,"If true in the console launcher, validate the existing SerialDebugLog without launching a VM; rules are required"

See :doc:`tool-launcher-console` for the rules format and usage examples.

Linker Settings
---------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    Linker.Dwarf,"If true, emits DWARF debug information into the object file"
    Linker.Format,"Type of ELF object file: elf32, elf64"
    Linker.ShortSymbolNames,"If true, emits short symbol names into the object file"
    Linker.StaticRelocations,"If true, emits static relocation information into the object file"
    Linker.Symbols,"If true, emits the symbols into the object file"
    Linker.CustomSections.{Name}.SectionName,Emits a custom linker section with this section name
    Linker.CustomSections.{Name}.SourceFile,Emits a custom linker section using the specific file
    Linker.CustomSections.{Name}.Address,Emits a custom linker section with this address

Multiboot Settings
------------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    Multiboot.Version,"Boot protocol: none, v1, v2, or pvh; pvh selects ELF64 linking and currently supports one x86 vCPU"
    Multiboot.Video,"If true, enables the framebuffer provided by Multiboot"
    Multiboot.Video.Width,Framebuffer width
    Multiboot.Video.Height,Framebuffer height

Compiler Optimizations Settings
-------------------------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    Optimizations.Basic,"If true, enables prebuilt transformation optimizations, like constant folding and strength reduction"
	Optimizations.ScanWindow,Maximum instruction window for the optimizer to scan
    Optimizations.BitTracker,"If true, enables the bit tracker optimizations"
    Optimizations.LoopRangeTracker,"If true, sets a minimum and maximum value for a loop's counter according to its range"
    Optimizations.LoopStrengthReduction,"Enables SSA loop strength reduction for simple induction variables; requires SSA"
    Optimizations.Devirtualization,"If true, transforms virtual methods calls into static method calls"
    Optimizations.Inline,"If true, small methods can be inlined"
    Optimizations.Inline.Aggressive,Methods to be aggressively inlined
    Optimizations.Inline.AggressiveMaximum,Maximum number of instructions that can be inlined when a method is explicitly marked to be inlined
    Optimizations.Inline.Exclude,Methods that may not be inlined
    Optimizations.Inline.Explicit,"If true, explicitly marked methods are inlined"
    Optimizations.Inline.Maximum,Maximum number of instructions that can be inlined within a method
    Optimizations.LongExpansion,"If true, transforms some 64-bit instructions into 32-bit instructions prior to platform transformations"
	Optimizations.ReduceCodeSize,"If true, the compiler will favor smaller code size"
    Optimizations.LoopInvariantCodeMotion,"If true, enables the loop invariant code motion optimizations"
    Optimizations.Platform,"If true, enable platform specific optimizations"
    Optimizations.SCCP,"If true, enables Sparse Conditional Constant Propagation (SCCP) optimizations"
    Optimizations.SSA,"If true, transforms instructions to Single Static Assignment (SSA) form"
    Optimizations.TwoPass,"If true, some optimization stages are executed twice"
    Optimizations.ValueNumbering,"If true, enables the Value Numbering (VN) optimizations"

OS Settings
-----------------------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

	OS.Name,Name of the operating system
	OS.BootOptions,Specifies a boot string to pass to the operating system
	OS.UserInterface,"Optional gui or console selection; adds ui=gui or ui=console to boot options unless an explicit ui option is present"

Bootloader Settings
-----------------------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    BootLoader.Timeout,Specifies the bootloader timeout (in seconds) before the OS starts

Common Settings
---------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    DefaultFolder,Default folder for output files
    FilePostfix,Postfix string appended to output file names
    SearchPaths,Folder to search for files
    TemporaryFolder,Specifies a temporary folder

Unit Test Settings
------------------

The unit-test runner's ``-physical-tcp`` option is runner-specific and has no
corresponding setting; see :doc:`unit-tests` for its requirements.

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

	UnitTest.Connection.MaxAttempts,Maximum number of restart attempts before aborting the unit tests
	UnitTest.Connection.TimeOut,Maximum connection timeout in milliseconds before retrying
	UnitTest.Filter,Specifies the default unit test filter name when the unit tests are launched
	UnitTest.Fuzzy,"If true, includes the separate fuzzy test assembly (default: false; use -fuzzy)"
	UnitTest.MaxErrors,Maximum number of errors before aborting the unit testing
	UnitTest.FailFast,"If true, aborts unit test execution after the first failed unit test"
	UnitTest.Workers,"Number of x86 QEMU workers, 0, or auto (default: 0; 0 and auto use available processors up to eight; at most one worker per 1,000 queued tests is used)"
	UnitTest.Bisector.Stage,"Specifies the transform stage name used by the unit test bisector: a bare name matches every stage whose name ends with it, a prefixed name (e.g. x86.OptimizationStage) matches only that stage; no value means all stages"
	UnitTest.Bisector.Masking,"Legacy setting name; -bisect-masking is an alias for -bisect-plan masking"
	UnitTest.Bisector.Pairwise,"If true, enables pairwise bisector analysis mode"
	UnitTest.Bisector.DisabledTransformsFile,"Path to a text file listing transform names to force-disable (one per line) in every bisector iteration, including the baseline"
	UnitTest.Bisector.StateFile,Path to the bisector state file used to resume interrupted runs
	UnitTest.Bisector.Plan,"Bisector plan: disable-one, enable-one, random, failure-inducing, or masking"
	UnitTest.Bisector.Order,"Iteration order for bisector plans: original or random"
	UnitTest.Bisector.Iterations,Total number of iterations in a random-plan session
	UnitTest.Bisector.RandomSeed,Optional random seed for deterministic random ordering/combinations (0 = auto)
	UnitTest.Bisector.ResetState,"If true, deletes existing state before starting"
	UnitTest.Bisector.WorkerIteration,"If true, executes only one bisector iteration per process run"
	UnitTest.Bisector.Supervisor.MaxRestarts,"Maximum retries after abnormal worker exits; 0 allows unlimited retries (default: 5)"
	UnitTest.Bisector.Supervisor.TimeoutMinutes,"Per-iteration worker timeout in minutes under the supervisor; 0 disables the timeout (default: 0)"
	UnitTest.Bisector.Supervisor.WorkingDirectory,"Working directory the supervisor starts the worker in (set by -bisect-working-dir)"

Compiler X86 Settings
---------------------

.. csv-table::
   :header: "Settings", "Description"
   :widths: 50, 200

    X86.InterruptMethodName,Name of the method that handles x86 interrupts
    X64.InterruptMethodName,Name of the method that handles x64 interrupts
