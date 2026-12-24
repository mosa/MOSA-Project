######################
Command Line Arguments
######################

The command line arguments serve as shortcuts to the common set of :doc:`settings-options` used by the MOSA tools.

.. tip:: Specific settings may also be specified on the command line using the ``-setting`` argument (or using the shorthand version ``-s``).
	For example, to set the ``Compiler.OutputFile`` setting with ``Mosa.BareMetal.HelloWorld.x86.bin``, pass the following two arguments ``-setting Compiler.OutputFile=Mosa.BareMetal.HelloWorld.x86.bin`` on the command line.

Below are the command line arguments available:

The compiler CLI also accepts ``-compile-filter {value}`` for a compile-only method check; see :doc:`unit-tests`. It does not produce a linked image.

The unit-test runner also accepts ``-physical-tcp <loopback-ip> <port>`` with an explicit ``-image`` path to use a physical x86 serial bridge instead of QEMU. This runner-specific option has no corresponding general setting; see :doc:`unit-tests`.

For x64, emulator memory is at least 256 MiB; smaller ``-memory`` values are raised to that minimum. Other platforms retain their existing memory settings.

For x86, ``-s Compiler.x86.LegacySupport=true`` currently replaces BMI2 variable shifts with legacy shifts. This does not disable BMI1 or guarantee compatibility with older processors.

For x86 hardware diagnostics, ``-bootoptions "early-pci=1"`` displays PCI device IDs before the physical page allocator starts. Press Space to advance each page and continue boot; this requires a PS/2 keyboard or firmware USB keyboard emulation.

On x86 BareMetal and supported x64 Limine boots, secondary processors are enabled by default.
Use ``-bootoptions "secondary-processors=0"`` to disable them. The standard x64 kernel entry
and Nova managed entry request Limine SMP by default. The diagnostic ``x64-ap-inventory-test=1`` inspects the Limine
processor inventory without releasing APs. The experimental ``x64-ap-quarantine=1`` instead releases
APs to a native identity-checking trampoline that permanently halts them. With ``x64-ap-managed-test=1``,
each AP briefly calls a nonallocating managed identity probe and returns to the trampoline. The alternative
``x64-ap-parallel-test=1`` coordinates a bounded, nonallocating shared-counter probe across the BSP and
APs before they return to quarantine; it requires the managed quarantine probe and does not enable
scheduler work. The additional ``x64-ap-interrupt-test=1`` exercises SSE setup and a software interrupt on each AP before restoring
its containment IDT. ``x64-ap-mtrr-test=1`` compares each AP's xAPIC base, PAT and APIC-page MTRR
type with the BSP on supported Intel CPUs. The additional ``x64-ap-apic-register-test=1`` requires
that MTRR test and a proven uncached alias audit; it reads each AP's local APIC ID, version, priorities
and routing state under the mapping lock and checks its page-table and memory-type state. The separate
``x64-ap-ipi-test=1`` requires the register probe and temporarily enables a quiescent AP's local APIC
for two acknowledged IPIs before restoring its state. A sender failure stops startup and leaves the AP
waiting with the shared IDT and mapping retained; this is not recoverable. The diagnostic-only
``x64-ap-ipi-late-test=1`` holds AP interrupts disabled until a shortened acknowledgement wait expires,
then checks delayed acceptance before fatal termination. ``x64-ap-tlb-test=1`` additionally
checks a remapped private address after an IPI-triggered AP-local invalidation. The fatal
``x64-ap-tlb-failure-test=1`` requires that test and at least two APs; it supplies a mismatched
replacement value and checks that no later AP is released. Neither test establishes a production
shootdown or frame-reuse safety. These probes remain isolated diagnostics; the normal x64 startup
path brings APs into managed startup and enables scheduler work when the scheduler starts. Each AP
switches to a protected private stack; quarantine retains bootloader memory, original stacks and GDT.
Limine's IDT is undefined at AP entry, leaving an NMI/fault window before the quarantine trampoline
installs its containment IDT; this experiment is not validated for physical hardware. The disable
option takes precedence. The separate ``x64-scheduler-test=1`` option enables the TestWorld scheduler
diagnostic. For Nova, ``ui=gui`` selects the supported x64 UEFI desktop and its multicore
scheduler; request multiple QEMU processors to exercise SMP.
The x64 SMP path requires an Intel xAPIC configuration whose memory types can be audited, a working
ACPI I/O PM timer, and compatible Limine/ACPI processor records; it fails closed otherwise. AP local
APIC timers provide periodic scheduling, calibrated against the PM timer. The BSP retains its existing
IRQ0 clock path. Multicore GC stop is not supported, and QEMU results do not establish physical-hardware
safety. Other custom Limine entry points remain unsupported unless they explicitly opt into this path.
See :doc:`demos` for launch scripts and limitations. The separately gated
``x64-apic-register-test=1`` runs a read-only BSP APIC register probe only when the Intel
memory-type audit succeeds, one firmware processor is enabled, and no Limine SMP request exists.
It does not attach or configure the APIC. See the x64 UEFI diagnostic README and
:doc:`a-dive-into-baremetal` for prerequisites, limitations and validation.

.. note:: ``{value}`` is the next argument

.. csv-table::
   :header: "Argument","Setting","Value Set"
   :widths: 100, 100, 50

    -s,{name},{value}
    -setting,{name},{value}

    -settings,Settings,{value}

    Compiler:
    {none},Compiler.SourceFiles,{value}
    -o,Compiler.OutputFile,{value}

    -path,SearchPaths,{list}
    -postfix,FilePostfix,{value}

    -threading,Compiler.Multithreading,true
    -threading-off,Compiler.Multithreading,false
    -threads,Compiler.Multithreading.MaxThreads,{value}

    -base,Compiler.BaseAddress,{value}
    -scanner,Compiler.MethodScanner,true
    -no-code,Compiler.Binary,false

    -inline,Optimizations.Inline,true
    -inline-off,Optimizations.Inline,false
    -ssa,Optimizations.SSA,true
    -ssa-off,Optimizations.SSA,false
    -sccp,Optimizations.SCCP,true
    -sccp-off,Optimizations.SCCP,false
    -basic-optimizations,Optimizations.Basic,true
    -basic-optimizations-off,Optimizations.Basic,false
    -inline-explicit,Optimizations.Inline.Explicit,true
    -inline-explicit-off,Optimizations.Inline.Explicit,false
    -long-expansion,Optimizations.LongExpansion,true
    -long-expansion-off,Optimizations.LongExpansion,false
    -two-pass,Optimizations.TwoPass,true
    -two-pass-off,Optimizations.TwoPass,false
    -value-numbering,Optimizations.ValueNumbering,true
    -value-numbering-off,Optimizations.ValueNumbering,false
    -loop-invariant-code-motion,Optimizations.LoopInvariantCodeMotion,true
    -loop-invariant-code-motion-off,Optimizations.LoopInvariantCodeMotion,false
    -platform-optimizations,Optimizations.Platform,true
    -platform-optimizations-off,Optimizations.Platform,false
    -bittracker,Optimizations.BitTracker,true
    -bittracker-off,Optimizations.BitTracker,false
    -looprange,Optimizations.LoopRangeTracker,true
    -looprange-off,Optimizations.LoopRangeTracker,false
    -loop-strength-reduction,Optimizations.LoopStrengthReduction,true
    -loop-strength-reduction-off,Optimizations.LoopStrengthReduction,false
    -devirtualization,Optimizations.Devirtualization,true
    -devirtualization-off,Optimizations.Devirtualization,false
    -inline-level,Optimizations.Inline.Maximum,{value}
	-reduce-size,Optimizations.ReduceCodeSize,true
	-scanwindow,Optimizations.ScanWindow,{value}

    Compiler - Platform:
    -platform,Compiler.Platform,{value}
    -x86,Compiler.Platform,x86
    -x64,Compiler.Platform,x64
    -arm32,Compiler.Platform,ARM32
    -arm64,Compiler.Platform,ARM64

    Compiler - Debug Output:
    -output-nasm,CompilerDebug.NasmFile,%DEFAULT%
    -output-asm,CompilerDebug.AsmFile,%DEFAULT%
    -output-map,CompilerDebug.MapFile,%DEFAULT%
    -output-counters,CompilerDebug.CounterFile,%DEFAULT%
    -output-time,CompilerDebug.CompileTimeFile,%DEFAULT%
    -output-debug,CompilerDebug.DebugFile,%DEFAULT%
    -output-inlined,CompilerDebug.InlinedFile,%DEFAULT%
    -output-hash,CompilerDebug.PreLinkHashFile,%DEFAULT%
    -output-hash,CompilerDebug.PostLinkHashFile,%DEFAULT%
    -asm,CompilerDebug.AsmFile,%DEFAULT%
    -map,CompilerDebug.MapFile,%DEFAULT%
    -counters,CompilerDebug.CounterFile,{value}
    -counters-filter,CompilerDebug.CounterFilter,{value}

    Compiler - Debug:
    -inline-exclude,Optimizations.Inline.Exclude,{list}

	Compiler - Diagnostic:
    -check,Compiler.CheckMode,true
	-diagnostic,Compiler.Diagnostic,true
	-diag,Compiler.Diagnostic,true
	-stats,CompilerDebug.Statistics,true
    -interrupt-method,X86.InterruptMethodName,{value}

    Linker:
    -emit-all-symbols,Linker.Symbols,true
    -emit-all-symbols-off,Linker.Symbols,false
    -emit-relocations,Linker.StaticRelocations,true
    -emit-relocations-off,Linker.StaticRelocations,false
    -emit-dwarf,Linker.Dwarf,true
    -emit-dwarf-off,Linker.Dwarf,false

    Explorer:
    -filter,Explorer.Filter,{value}
	-autostart,Explorer.Start,true

    Launcher:
    -autoexit,Launcher.Exit,true
    -autoexit-off,Launcher.Exit,false
    -autostart,Launcher.Start,true
    -autostart-off,Launcher.Start,false
    -autolaunch,Launcher.Launch,true
    -autolaunch-off,Launcher.Launch,false

    Launcher - Emulator:
    -emulator,Emulator,qemu|vmware|bochs|virtualbox
    -qemu,Emulator,qemu
    -vmware,Emulator,vmware
    -bochs,Emulator,bochs
    -virtualbox,Emulator,virtualbox

    -display,Emulator.Display,on
    -display-off,Emulator.Display,off
    -fullscreen,Emulator.FullScreen,true
    -fullscreen-off,Emulator.FullScreen,false
    -host-screen,Emulator.HostScreen,true
    -host-screen-off,Emulator.HostScreen,false
    -memory,Emulator.Memory,{value}
    -cores,Emulator.Cores,{value}
    -gdb,Emulator.GDB,true
	-vmware-svga,Emulator.Graphics,vmware
	-virtio-vga,Emulator.Graphics,virtio
	-network,Emulator.Network,{value}
	-e1000,Emulator.Network,e1000
	-e1000-82545em,Emulator.Network,e1000-82545em
	-e1000e,Emulator.Network,e1000e
	-virtio-net,Emulator.Network,virtio-net
	-vmxnet3,Emulator.Network,vmxnet3
	-acceleration,Emulator.Acceleration,true

    Launcher - Image:
    -image,Image.ImageFile,{value}
    -destination,Image.Folder,{value}

    -bin,Image.Format,bin
    -vhd,Image.Format,vhd
    -img,Image.Format,img
    -vdi,Image.Format,vdi
    -vmdk,Image.Format,vmdk

    -blocks,Image.DiskBlocks,{value}
    -volume-label,Image.VolumeLabel,{value}

    -include,Image.FileSystem.RootInclude,{value}

	-bios,Image.Firmware,bios
	-uefi,Image.Firmware,uefi
	-firmware,Image.Firmware,{value}

    -video,Multiboot.Video,true
    -video-width,Multiboot.Video.Width,{value}
    -video-height,Multiboot.Video.Height,{value}

    -osname,OS.Name,{value}
    -bootoptions,OS.BootOptions,{value}
    -gui,OS.UserInterface,gui
    -console,OS.UserInterface,console
    -bootloader-timeout,BootLoader.Timeout,{value}

    Launcher - Boot:
    -multiboot-v2,Multiboot.Version,v2
    -multiboot-none,Multiboot.Version,
    -multiboot,Multiboot.Version,{value}

    Launcher - Serial:
    -serial-connection,Emulator.Serial,{value}
    -serial-pipe,Emulator.Serial,pipe
    -serial-tcpclient,Emulator.Serial,tcpclient
    -serial-tcpserver,Emulator.Serial,tcpserver
    -serial-connection-port,Emulator.Serial.Port,{value}
    -serial-connection-host,Emulator.Serial.Host,{value}

    -gdb-port,GDB.Port,{value}
    -gdb-host,GDB.Host,{value}

    -launch-gdb,Launcher.GDB,true
    -launch-debugger,Launcher.Debugger,true

    -output-serial-connection,Launcher.Serial,{value}
    -debug,Launcher.Serial,true
    -debug,OS.BootOptions,bootoptions=serialdebug

    -timeout,Emulator.MaxRuntime,{value}

    Advanced:
    -plug-kernel,Launcher.PlugKernel,true
    -plug-korlib,Launcher.PlugKorlib,true
    -test,Launcher.Test,true
    -test,OS.BootOptions,bootoptions=serialdebug

    Debugger:
    -breakpoints,Debugger.BreakpointFile,{value}
    -watch,Debugger.WatchFile,{value}

	Unit Tests:
	-filter,UnitTest.Filter,{value}
	-fuzzy,UnitTest.Fuzzy,true
	-fail-fast,UnitTest.FailFast,true
	-maxerrors,UnitTest.MaxErrors,{value}
	-test-workers,UnitTest.Workers,{value}

	Bisect:
	-bisect,UnitTest.Bisector.Plan,disable-one
	-bisect-stage,UnitTest.Bisector.Stage,{value}
	-bisect-masking,UnitTest.Bisector.Masking,true
	-bisect-masking-off,UnitTest.Bisector.Masking,false
	-bisect-pairwise,UnitTest.Bisector.Pairwise,true
	-bisect-pairwise-off,UnitTest.Bisector.Pairwise,false
	-bisect-disabled-file,UnitTest.Bisector.DisabledTransformsFile,{value}
	-bisect-state,UnitTest.Bisector.StateFile,{value}
	-bisect-plan,UnitTest.Bisector.Plan,{value} (disable-one|enable-one|random|failure-inducing|masking)
	-bisect-order,UnitTest.Bisector.Order,{value}
	-bisect-iterations,UnitTest.Bisector.Iterations,{value}
	-bisect-seed,UnitTest.Bisector.RandomSeed,{value}
	-bisect-reset,UnitTest.Bisector.ResetState,true

	Bisect Supervisor:
	-bisect-worker-iteration,UnitTest.Bisector.WorkerIteration,true
	-bisect-working-dir,UnitTest.Bisector.Supervisor.WorkingDirectory,{value}
	-bisect-max-restarts,UnitTest.Bisector.Supervisor.MaxRestarts,{value}

    Optimization Levels:
    -o0,Optimizations.Basic,false
    -o0,Optimizations.SSA,false
    -o0,Optimizations.ValueNumbering,false
    -o0,Optimizations.SCCP,false
    -o0,Optimizations.Devirtualization,false
    -o0,Optimizations.LongExpansion,false
    -o0,Optimizations.Platform,false
    -o0,Optimizations.Inline,false
    -o0,Optimizations.Inline.Explicit,false
    -o0,Optimizations.LoopInvariantCodeMotion,false
    -o0,Optimizations.BitTracker,false
    -o0,Optimizations.LoopRangeTracker,false
    -o0,Optimizations.LoopStrengthReduction,false
    -o0,Optimizations.TwoPass,false
    -o0,Optimizations.Inline.Maximum,0
    -o0,Optimizations.ScanWindow,0
	-o0,Optimizations.ReduceCodeSize,false

    -o1,Optimizations.Basic,true
    -o1,Optimizations.SSA,false
    -o1,Optimizations.ValueNumbering,false
    -o1,Optimizations.SCCP,false
    -o1,Optimizations.Devirtualization,true
    -o1,Optimizations.LongExpansion,false
    -o1,Optimizations.Platform,false
    -o1,Optimizations.Inline,false
    -o1,Optimizations.Inline.Explicit,false
    -o1,Optimizations.LoopInvariantCodeMotion,false
    -o1,Optimizations.BitTracker,false
    -o1,Optimizations.LoopRangeTracker,false
    -o1,Optimizations.LoopStrengthReduction,false
    -o1,Optimizations.TwoPass,false
    -o1,Optimizations.Inline.Maximum,0
    -o1,Optimizations.ScanWindow,30
	-o1,Optimizations.ReduceCodeSize,false

    -o2,Optimizations.Basic,true
    -o2,Optimizations.SSA,true
    -o2,Optimizations.ValueNumbering,true
    -o2,Optimizations.SCCP,false
    -o2,Optimizations.Devirtualization,true
    -o2,Optimizations.LongExpansion,false
    -o2,Optimizations.Platform,false
    -o2,Optimizations.Inline,false
    -o2,Optimizations.Inline.Explicit,false
    -o2,Optimizations.LoopInvariantCodeMotion,false
    -o2,Optimizations.BitTracker,false
    -o2,Optimizations.LoopRangeTracker,false
    -o2,Optimizations.LoopStrengthReduction,false
    -o2,Optimizations.TwoPass,false
    -o2,Optimizations.Inline.Maximum,0
    -o2,Optimizations.ScanWindow,30
	-o2,Optimizations.ReduceCodeSize,false

    -o3,Optimizations.Basic,true
    -o3,Optimizations.SSA,true
    -o3,Optimizations.ValueNumbering,true
    -o3,Optimizations.SCCP,true
    -o3,Optimizations.Devirtualization,true
    -o3,Optimizations.LongExpansion,false
    -o3,Optimizations.Platform,false
    -o3,Optimizations.Inline,false
    -o3,Optimizations.Inline.Explicit,false
    -o3,Optimizations.LoopInvariantCodeMotion,false
    -o3,Optimizations.BitTracker,false
    -o3,Optimizations.LoopRangeTracker,false
    -o3,Optimizations.LoopStrengthReduction,false
    -o3,Optimizations.TwoPass,false
    -o3,Optimizations.Inline.Maximum,0
    -o3,Optimizations.ScanWindow,30
	-o3,Optimizations.ReduceCodeSize,false

    -o4,Optimizations.Basic,true
    -o4,Optimizations.SSA,true
    -o4,Optimizations.ValueNumbering,true
    -o4,Optimizations.SCCP,true
    -o4,Optimizations.Devirtualization,true
    -o4,Optimizations.LongExpansion,true
    -o4,Optimizations.Platform,false
    -o4,Optimizations.Inline,false
    -o4,Optimizations.Inline.Explicit,false
    -o4,Optimizations.LoopInvariantCodeMotion,false
    -o4,Optimizations.BitTracker,false
    -o4,Optimizations.LoopRangeTracker,false
    -o4,Optimizations.LoopStrengthReduction,false
    -o4,Optimizations.TwoPass,false
    -o4,Optimizations.Inline.Maximum,0
    -o4,Optimizations.ScanWindow,30
	-o4,Optimizations.ReduceCodeSize,false

    -o5,Optimizations.Basic,true
    -o5,Optimizations.SSA,true
    -o5,Optimizations.ValueNumbering,true
    -o5,Optimizations.SCCP,true
    -o5,Optimizations.Devirtualization,true
    -o5,Optimizations.LongExpansion,true
    -o5,Optimizations.Platform,true
    -o5,Optimizations.Inline,false
    -o5,Optimizations.Inline.Explicit,false
    -o5,Optimizations.LoopInvariantCodeMotion,false
    -o5,Optimizations.BitTracker,false
    -o5,Optimizations.LoopRangeTracker,false
    -o5,Optimizations.LoopStrengthReduction,false
    -o5,Optimizations.TwoPass,false
    -o5,Optimizations.Inline.Maximum,0
    -o5,Optimizations.ScanWindow,30
	-o5,Optimizations.ReduceCodeSize,false

    -o6,Optimizations.Basic,true
    -o6,Optimizations.SSA,true
    -o6,Optimizations.ValueNumbering,true
    -o6,Optimizations.SCCP,true
    -o6,Optimizations.Devirtualization,true
    -o6,Optimizations.LongExpansion,true
    -o6,Optimizations.Platform,true
    -o6,Optimizations.Inline,true
    -o6,Optimizations.Inline.Explicit,true
    -o6,Optimizations.LoopInvariantCodeMotion,false
    -o6,Optimizations.BitTracker,false
    -o6,Optimizations.LoopRangeTracker,false
    -o6,Optimizations.LoopStrengthReduction,false
    -o6,Optimizations.TwoPass,false
    -o6,Optimizations.Inline.Maximum,5
    -o6,Optimizations.ScanWindow,30
	-o6,Optimizations.ReduceCodeSize,false

    -o7,Optimizations.Basic,true
    -o7,Optimizations.SSA,true
    -o7,Optimizations.ValueNumbering,true
    -o7,Optimizations.SCCP,true
    -o7,Optimizations.Devirtualization,true
    -o7,Optimizations.LongExpansion,true
    -o7,Optimizations.Platform,true
    -o7,Optimizations.Inline,true
    -o7,Optimizations.Inline.Explicit,true
    -o7,Optimizations.LoopInvariantCodeMotion,true
    -o7,Optimizations.BitTracker,false
    -o7,Optimizations.LoopRangeTracker,false
    -o7,Optimizations.LoopStrengthReduction,true
    -o7,Optimizations.TwoPass,false
    -o7,Optimizations.Inline.Maximum,10
    -o7,Optimizations.ScanWindow,30
	-o7,Optimizations.ReduceCodeSize,false

    -o8,Optimizations.Basic,true
    -o8,Optimizations.SSA,true
    -o8,Optimizations.ValueNumbering,true
    -o8,Optimizations.SCCP,true
    -o8,Optimizations.Devirtualization,true
    -o8,Optimizations.LongExpansion,true
    -o8,Optimizations.Platform,true
    -o8,Optimizations.Inline,true
    -o8,Optimizations.Inline.Explicit,true
    -o8,Optimizations.LoopInvariantCodeMotion,true
    -o8,Optimizations.BitTracker,true
    -o8,Optimizations.LoopRangeTracker,false
    -o8,Optimizations.LoopStrengthReduction,true
    -o8,Optimizations.TwoPass,false
    -o8,Optimizations.Inline.Maximum,10
    -o8,Optimizations.ScanWindow,30
	-o8,Optimizations.ReduceCodeSize,false

    -o9,Optimizations.Basic,true
    -o9,Optimizations.SSA,true
    -o9,Optimizations.ValueNumbering,true
    -o9,Optimizations.SCCP,true
    -o9,Optimizations.Devirtualization,true
    -o9,Optimizations.LongExpansion,true
    -o9,Optimizations.Platform,true
    -o9,Optimizations.Inline,true
    -o9,Optimizations.Inline.Explicit,true
    -o9,Optimizations.LoopInvariantCodeMotion,true
    -o9,Optimizations.BitTracker,true
    -o9,Optimizations.LoopRangeTracker,true
    -o9,Optimizations.LoopStrengthReduction,true
    -o9,Optimizations.TwoPass,true
    -o9,Optimizations.Inline.Maximum,12
    -o9,Optimizations.ScanWindow,50
	-o9,Optimizations.ReduceCodeSize,false

    -oNone,Optimizations.Basic,false
    -oNone,Optimizations.SSA,false
    -oNone,Optimizations.ValueNumbering,false
    -oNone,Optimizations.SCCP,false
    -oNone,Optimizations.Devirtualization,false
    -oNone,Optimizations.LongExpansion,false
    -oNone,Optimizations.Platform,false
    -oNone,Optimizations.Inline,false
    -oNone,Optimizations.Inline.Explicit,false
    -oNone,Optimizations.LoopInvariantCodeMotion,false
    -oNone,Optimizations.BitTracker,false
    -oNone,Optimizations.LoopRangeTracker,false
    -oNone,Optimizations.LoopStrengthReduction,false
    -oNone,Optimizations.TwoPass,false
    -oNone,Optimizations.Inline.Maximum,0
    -oNone,Optimizations.ScanWindow,1
	-oNone,Optimizations.ReduceCodeSize,false

    -oMax,Optimizations.Basic,true
    -oMax,Optimizations.SSA,true
    -oMax,Optimizations.ValueNumbering,true
    -oMax,Optimizations.SCCP,true
    -oMax,Optimizations.Devirtualization,true
    -oMax,Optimizations.LongExpansion,true
    -oMax,Optimizations.Platform,true
    -oMax,Optimizations.Inline,true
    -oMax,Optimizations.Inline.Explicit,true
    -oMax,Optimizations.LoopInvariantCodeMotion,true
    -oMax,Optimizations.BitTracker,true
    -oMax,Optimizations.LoopRangeTracker,true
    -oMax,Optimizations.LoopStrengthReduction,true
    -oMax,Optimizations.TwoPass,true
    -oMax,Optimizations.Inline.Maximum,12
    -oMax,Optimizations.ScanWindow,50
	-oMax,Optimizations.ReduceCodeSize,false

    -oSize,Optimizations.Basic,true
    -oSize,Optimizations.SSA,true
    -oSize,Optimizations.ValueNumbering,true
    -oSize,Optimizations.SCCP,true
    -oSize,Optimizations.Devirtualization,true
    -oSize,Optimizations.LongExpansion,true
    -oSize,Optimizations.Platform,true
    -oSize,Optimizations.Inline,true
    -oSize,Optimizations.Inline.Explicit,true
    -oSize,Optimizations.LoopInvariantCodeMotion,true
    -oSize,Optimizations.BitTracker,true
    -oSize,Optimizations.LoopRangeTracker,false
    -oSize,Optimizations.LoopStrengthReduction,false
    -oSize,Optimizations.TwoPass,true
    -oSize,Optimizations.Inline.Maximum,3
    -oSize,Optimizations.ScanWindow,50
	-oSize,Optimizations.ReduceCodeSize,true

    -oFast,Optimizations.Basic,true
    -oFast,Optimizations.SSA,true
    -oFast,Optimizations.ValueNumbering,true
    -oFast,Optimizations.SCCP,false
    -oFast,Optimizations.Devirtualization,true
    -oFast,Optimizations.LongExpansion,false
    -oFast,Optimizations.Platform,false
    -oFast,Optimizations.Inline,false
    -oFast,Optimizations.Inline.Explicit,false
    -oFast,Optimizations.LoopInvariantCodeMotion,false
    -oFast,Optimizations.BitTracker,false
    -oFast,Optimizations.LoopRangeTracker,false
    -oFast,Optimizations.LoopStrengthReduction,false
    -oFast,Optimizations.TwoPass,false
    -oFast,Optimizations.Inline.Maximum,0
    -oFast,Optimizations.ScanWindow,5
	-oFast,Optimizations.ReduceCodeSize,false
