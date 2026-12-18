Bare-metal compiler benchmarks
==============================

``Mosa.Kernel.BareMetal.Benchmark`` provides five deterministic, safe,
single-threaded workloads for comparing MOSA compiler optimization levels. The
bare-metal kernel automatically runs them during startup when the ``serialdebug``
boot option is present and the platform's debug output is available. On x86 and
x64, the image must also set ``BootSettings.EnableDebugOutput``. The benchmark
library references Korlib only; its runner accepts a monotonic tick
reader and an output callback.

Workloads and provenance
------------------------

The algorithms are independently implemented, inspired by these files in
`dotnet/performance <https://github.com/dotnet/performance/tree/73067fd6006a42267d09162e3dc6e5547eb17be0>`_
(the upstream project is MIT licensed). No BenchmarkDotNet, unsafe code, SIMD,
TPL or System.IO.Hashing dependency is required. These are MOSA scalar variants,
not exact ports or scores comparable to the upstream suite:

* ``fib(27)``: naive recursive Fibonacci, F(0)=0 and F(1)=1; returns 196418.
  Reference: ``src/benchmarks/micro/runtime/Benchstones/BenchI/Fib.cs`` (upstream uses 24).
* ``sieve(500000)``: inclusive Eratosthenes sieve, cancelling multiples from p*p;
  returns 41538 primes. Reference: ``Benchstones/BenchI/CSieve.cs`` (upstream uses
  8190 and 200 inner repetitions).
* ``matmul(64)``: row-major integer matrices A[i,j]=i, B[i,j]=2*j;
  one i/j/k multiplication, sum of every output element is 520224768.
  Reference: ``Benchstones/BenchI/MulMatrix.cs`` (upstream uses jagged arrays,
  size 75, six loop permutations and 100 repetitions).
* ``mandel(128,96,64)``: scalar double-precision escape test starting at z=0,
  real coordinates 2*x/width-1.5, imaginary coordinates 2*y/height-1,
  escape when |z| squared exceeds 4 within 64 updates. Inside pixels are packed
  MSB first, then hashed with 32-bit FNV-1a; checksum 424823747.
  Reference: ``src/benchmarks/micro/runtime/BenchmarksGame/mandelbrot-7.cs``
  (upstream is square, vectorized, unsafe and parallel).
* ``crc32(65536,4)``: reflected IEEE polynomial 0xEDB88320, initial value
  0xFFFFFFFF and final complement. Append a 65536-byte buffer containing
  byte(i modulo 256) four times to one CRC state; returns 3348152310.
  Reference: ``src/benchmarks/micro/libraries/System.IO.Hashing/Crc32_AppendPerf.cs``
  (upstream delegates to System.IO.Hashing and uses other buffer sizes).

Buffers and the CRC table are allocated once before warmup. Sieve clearing,
matrix initialization and output checksumming are included in each operation;
CRC buffer/table preparation is excluded. Calls remain observable through a
non-inlined dispatch boundary and an atomic result sink. Inner algorithms remain
eligible for normal compiler optimization.

Running in TestWorld (x86)
--------------------------

TestWorld runs the suite automatically when serial debug output is enabled, then
continues its normal boot. This also applies to other images using the shared
bare-metal kernel. Without debug output enabled, no benchmark runs. For an
automated comparison, run from the repository root with PowerShell::

   .\Tests\RunBenchmarks.ps1 -Optimization 0,1,2,3,4,5,6,7,89 -Boots 1

The script builds an isolated benchmark image, boots QEMU three times per level,
checks all 25 samples in each boot, and writes raw serial logs, ``samples.csv``
and ``summary.csv`` under the gitignored ``artifacts\benchmarks`` folder. The
summary reports normalized min/max/mean milliseconds per operation and speedup
against the first requested optimization level. Use ``-OutputRoot`` to isolate
another experiment and ``-QemuPath`` if automatic QEMU discovery fails. Levels
0 through 9 are accepted; ``-Boots 1`` is a quick correctness smoke run.
No benchmark build overwrites the normal TestWorld binary in ``bin``.

Alternatively, build and launch TestWorld manually::

   dotnet build Source\Mosa.BareMetal.TestWorld.x86\Mosa.BareMetal.TestWorld.x86.csproj
   dotnet build Source\Mosa.Tool.Launcher.Console\Mosa.Tool.Launcher.Console.csproj
   dotnet build Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj
   dotnet build Source\Mosa.Plug.Korlib.x86\Mosa.Plug.Korlib.x86.csproj
   dotnet bin\Mosa.Tool.Launcher.Console.dll bin\Mosa.BareMetal.TestWorld.x86.dll -o0 -check -test -s Emulator.Cores=1

Repeat the final command with ``-o1`` through ``-o9``. The launcher recompiles the
image with the selected MOSA optimization level; MSBuild's Debug/Release switch
is not that level. QEMU must be installed/discoverable by the launcher. Boot with
one virtual CPU, fixed RAM and the same QEMU version, accelerator and host load.

The suite runs before interrupts and the scheduler are started, then returns to
normal boot. Validated firmware discovery locates the x86 ACPI FADT I/O performance
timer, a free-running 3579545 Hz counter independent of interrupt delivery. A
bounded startup check rejects a timer that does not advance; an absent or unsupported
timer emits ``BENCHMARKS,SKIP,performance timer unavailable`` and boot continues.
No PIT interrupt counting, RTC or stub Stopwatch is used. x64 and ARM require a
validated platform timer adapter before benchmarks can execute there. Experimental
secondary processors and unrelated hardware or hypervisor activity can affect timing.

Each workload gets two checked warmups, then untimed calibration doubling the
batch size until at least 357955 ticks (100 ms) elapse (maximum 1024 operations).
Five fixed-batch samples follow. Calibration and validation/output are outside
the sample interval; workload calls, dispatch, checksum accumulation and two timer
reads are inside it. Every measured batch checksum must equal the independent
reference multiplied by its operation count modulo 2**32. Failures throw instead
of emitting PASS. A zero-duration sample or insufficient duration at the batch cap
also fails. The adapter extends the hardware counter to 32-bit logical ticks.
Consecutive reads must be less than one hardware period apart: approximately
4.69 seconds for a 24-bit timer, or 1200 seconds for a 32-bit timer. Avoid pausing
the VM/debugger during a run; the timer cannot detect multiple intervening wraps.

Results go to serial debug output. ``SAMPLE`` lines are CSV:
``kind,name,sample,operations,ticks,checksum``. ``SUMMARY`` lines give min/max/total
ticks, operations per sample, and sample count. The clock header supplies the
conversion::

   milliseconds_per_operation = ticks * 1000 / (3579545 * operations)
   mean_ms = total_ticks * 1000 / (3579545 * samples * operations)
   speedup = baseline_ms_per_operation / optimized_ms_per_operation

Use normalized time, not raw batch ticks: calibration may choose different batch
sizes at different optimization levels. Keep all samples and repeat complete boots
to assess spread. Timer reads and dispatch add fixed overhead. QEMU TCG results
measure emulated execution and host scheduling, not physical CPU cycles; do not
report them as native hardware speedups. Avoid QEMU deterministic instruction-count
timing for elapsed-time comparisons.

Host verification
-----------------

The existing Framework xUnit project compiles the exact portable benchmark sources
against host .NET, avoiding a Korlib/host framework reference conflict::

   dotnet test Source\Mosa.Compiler.Framework.xUnit\Mosa.Compiler.Framework.xUnit.csproj --filter FullyQualifiedName~BenchmarkTests

These tests verify reference checksums, buffer reuse, boundary inputs, repeated
sampling, calibration and timer wrap. They are correctness tests, not bare-metal
performance measurements.
