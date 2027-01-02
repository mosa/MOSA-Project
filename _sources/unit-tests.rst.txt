##########
Unit tests
##########

The MOSA project has an extensive set of unit tests to help validate that the MOSA compiler is emitting correct binary code.

The x86 bare-metal runner is the supported test target. The x64 runner is experimental; its full non-fuzzy suite is also run in CI across optimization levels 0 through 9. Its standard script uses ``-oMax`` and does not include fuzzy tests. The ARM32 and ARM64 runners are experimental.

Run ``Tests\RunUnitTests-x86.bat`` on Windows or ``Tests/RunUnitTests-x86.sh`` on Linux for x86. The standard runner uses all available threads. The experimental non-fuzzy x64 suite is available through ``Tests\RunUnitTests-x64.bat`` on Windows and ``Tests/RunUnitTests-x64.sh`` on Linux; it runs at ``-oMax``. These scripts resolve paths relative to their own location and accept additional runner arguments.

Integer division by zero can be caught as ``DivideByZeroException``. The x86 and x64 kernels translate faults from compiler-generated register-form division instructions into managed exceptions; unsupported instruction encodings remain fatal. The ``DivideFaultTests`` filter exercises these paths and the software-division helpers, including exception propagation and cleanup.

The x86 and x64 runners use the same host batch queue and crash recovery: outstanding tests are requeued after a guest failure and retried individually to identify a crashing test. The x86 guest receives requests through its interrupt-driven queue. The experimental x64 guest has no interrupt-driven receiver; it first receives a bounded batch in full, then executes it. The host buffers further x64 batches until the last response from the current batch, avoiding UART overrun while tests run. Diagnostic rates include VM startup; compare count and timestamp differences to measure execution throughput.

Tests may request a longer no-response timeout with ``[MosaUnitTest(TimeoutMilliseconds = ...)]``. The runner uses the longest requested timeout among outstanding tests, or the configured default if longer. A slow test in a batch can therefore delay crash detection for other outstanding tests; recovery still retries them individually.

The x86 startup handshake scans for a distinct ready marker, discarding preceding serial bytes rather than assuming response alignment. The guest repeats this marker until the host acknowledges it; acknowledgment frames are not queued as tests. Rebuild both ``Mosa.Utility.UnitTests`` and ``Mosa.UnitTests.BareMetal.x86`` together when updating this protocol. After connecting, x86 workers allow at least 60 seconds for guest boot; the x64 minimum remains 120 seconds. A larger configured connection timeout also extends the boot allowance. The connection and test-execution timeouts are unchanged. This separate boot allowance prevents restarting healthy guests whose full-image initialization exceeds the default 15-second connection timeout on CPU-constrained hosts.

An unexpected test response ID (including a duplicate response or guest console bytes misread as a response) is reported with its decimal and hexadecimal value and serial receive diagnostics. The host disconnects and uses normal guest crash recovery without accepting that frame or completing an outstanding test; it does not terminate with an unhandled dictionary lookup exception. This recovery does not make an experimental guest runtime failure a passing test.

A ready timeout reports the received serial byte count and any receive error, distinguishing a silent guest from a disconnected transport. For x86, it also queries QEMU's status, CPU registers, and VGA text console over a separate loopback monitor connection before terminating the guest. This exposes kernel boot progress even when the guest has not initialized serial output; if VGA text is unavailable, that is reported explicitly. A successful serial connection alone does not prove that the guest booted. With ``-diag``, an execution timeout also reports the first outstanding test, serial diagnostics, and x86 QEMU state; the first outstanding test is not necessarily the one currently executing.

Physical x86 unit tests
-----------------------

For a coordinated BIOS PXE session, see :doc:`hardware-services`. Alternatively,
the runner can connect to a loopback serial-to-TCP bridge instead of launching
QEMU. Build the runner, x86 unit-test guest and x86 plugs, start the serial
bridge, then run for example::

    dotnet bin/Mosa.Utility.UnitTests.dll -x86 -o0 -check -filter CallOrderTests.CallOrderI4I4_2 -image <new-image-path> -physical-tcp 127.0.0.1 4000 -s UnitTest.Connection.TimeOut=300000

The runner builds the BIOS disk image and prints its path. Stage that exact
image for the target, then start its BIOS boot after the bridge connects. The
runner waits for the guest's ready handshake and sends one test at a time; it
prints the normal text results. The COM1 test protocol itself is binary, so do
not mix serial diagnostic text into the same stream. A lost connection or test
timeout aborts the run with incomplete tests; the runner never restarts or
power-cycles physical hardware. Physical serial execution and PXE unit tests
have not yet been verified on hardware.

Parallel QEMU workers
---------------------

The default ``-test-workers`` value is ``0``, which selects the available logical processor count, up to eight workers. ``-test-workers auto`` uses the same setting; an explicit value from 1 through the available logical processor count sets the worker limit. To amortize QEMU startup, the runner uses at most one worker per 1,000 queued tests, so fewer than 2,000 tests always use one instance. For example:

.. code-block:: text

    dotnet bin/Mosa.Utility.UnitTests.dll -x86 -o0 -check -test-workers 2

The image is compiled once. Workers share the pending test queue, use separate loopback serial connections and QEMU snapshot disks. A guest failure restarts the VM and retries that worker's outstanding tests individually. A test that crashes again in isolation is reported as a failure, and execution continues unless fail-fast or the run's error limit is reached. If a worker exhausts its VM startup attempts, its outstanding work is transferred to an available worker; the whole run aborts only if no workers remain available or a run-wide limit is reached. Guest process state is not shared between workers, so tests must not depend on execution order or state left by another test. The workload limit reduces per-VM startup and memory costs on small filtered runs.

Parallel execution supports x86, x64, ARM32, and ARM64 with the default TCP serial transport and loopback host; debugger and launcher monitor modes are not supported. The runner allocates serial ports itself for parallel workers. Automatic selection falls back to one worker on unsupported configurations; explicitly requesting multiple workers for an unsupported configuration fails. Routine worker connection and readiness messages are suppressed; failures and final results remain visible. Add ``-diag`` to report test progress.

The unit test engine starts QEMU under a small supervisor that terminates the VM when the runner exits, including on Ctrl-C or forced termination. The supervisor also exits when QEMU exits. If the supervisor itself is forcibly terminated independently, it cannot clean up its child.

Experimental ARM32 host-driven tests
------------------------------------

The ARM32 host runner boots a separate guest on QEMU's Raspberry Pi 2 model. Build ``Mosa.UnitTests.BareMetal.ARM32``, ``Mosa.Utility.UnitTests``, and ``Mosa.Plug.Korlib.ARM32`` first. Run ``Tests\RunUnitTests-ARM32.bat`` or ``bash Tests/RunUnitTests-ARM32.sh`` to run the non-fuzzy suite at ``-oMax``. The unfiltered suite has been run successfully at ``-oMax``, with tests that throw during host expected-result discovery reported as skipped. ARM32 execution remains experimental. The ``RunSelectedUnitTests-ARM32`` scripts default to ``ARM32RunnerTests``. To select a different method, pass runner options, for example:

.. code-block:: text

    dotnet bin/Mosa.Utility.UnitTests.dll -arm32 -filter CallOrderTests.CallOrderI4I4_2 -o1 -check

Methods must be static and return void or a scalar numeric, boolean or character value, with at most five scalar parameters. Unsupported signatures fail before image compilation. The guest buffers batches of up to 1,000 requests before executing them, avoiding a serial round trip per test and UART overrun during execution. The host waits for the final response before sending another batch and wakes the dispatcher on responses instead of polling a sleep timer. The host computes expectations and reports mismatches as on x86. The synchronized serial handshake discards startup console output. After a guest failure, outstanding tests are requeued and retried individually to identify the crashing test. Runtime and exception support remain experimental.

Fuzzy tests are opt-in: add ``-fuzzy`` explicitly to either ARM32 script. They are not part of the standard non-fuzzy validation.

A ready timeout reports serial receive diagnostics and queries QEMU's status and CPU registers before terminating the ARM32 guest. This distinguishes a guest boot fault from a serial connection failure; ARM32 has no PC VGA text console. The runner also reports QEMU's standard error, an early emulator exit, or the last connection error when available.

For the separate TestWorld smoke checks, build ``Mosa.Tool.Launcher.Console`` and ``Mosa.BareMetal.TestWorld.ARM32``, then run ``Tests\RunTestWorldSmoke-ARM32.bat`` or ``bash Tests/RunTestWorldSmoke-ARM32.sh``. These execute four fixed call-order checks at ``-o0``, not the host-driven unit-test suite. TestWorld at ``-oMax`` currently fails to report completion.

Experimental ARM64 host-driven tests
------------------------------------

Build ``Mosa.UnitTests.BareMetal.ARM64``, ``Mosa.Utility.UnitTests``, and ``Mosa.Plug.Korlib.ARM64`` first. Run ``Tests\RunUnitTests-ARM64.bat`` on Windows or ``bash Tests/RunUnitTests-ARM64.sh`` on Linux. The guest boots under QEMU with UEFI firmware. The non-fuzzy suite has passed at ``-o0`` and ``-oMax``; tests that throw during host expected-result discovery are reported as skipped. ARM64 compiler, runtime, and exception support remain experimental and are not yet at ARM32 parity. The compiler does not currently support C# ``throw;`` rethrows.

As with ARM32, test methods must be static and return void or a scalar numeric, boolean or character value, with at most five scalar parameters. Use ``-filter`` to select tests, ``-threads`` to limit compiler threads, and ``-test-workers`` to limit QEMU instances. Filtering limits execution but still compiles the full test image. Fuzzy tests are opt-in and can take substantially longer to compile.

On Linux, execute the following to run the x86 unit tests:

.. code-block:: bash

	dotnet bin/Mosa.Utility.UnitTests.dll -oMax -check

The unit tests take a few minutes to execute on a modern PC. The results will be automatically displayed on the screen. The last line shows the total number of tests and failed tests, and the total time. Similar to the following:

.. code-block:: text

  Total Elapsed: 95.3 secs

  Unit Test Results:
     Passed:   68164
     Skipped:  4
     Failures: 0
     Total:    68168

  All unit tests passed successfully!

Bisector
--------

Use ``Mosa.Utility.UnitTestBisector`` to run bisector plans that can resume after interruption.

.. code-block:: bash

	dotnet bin/Mosa.Utility.UnitTestBisector.dll -bisect -bisect-state artifact/bisect-state.json

``-bisect`` is an alias for ``-bisect-plan disable-one``.

The ``-bisect-stage`` option specifies which compiler stage to bisect. There is no default stage: omitting it bisects the transforms of all stages that report transforms together. The value matches the stage's short name: a bare name such as ``OptimizationStage`` matches every stage whose name ends with it (the framework stage and the platform stage), while a prefixed name such as ``x86.OptimizationStage`` selects only that one stage. Only stages that report transforms participate — in practice the ``OptimizationStage`` classes and ``BitTrackerStage`` (whose entries are IR instruction names).

Supported plans:

- ``-bisect-plan disable-one``: disable one transform at a time
- ``-bisect-plan enable-one``: enable one transform at a time
- ``-bisect-plan random``: randomly enable/disable all transforms each iteration (resumable)
- ``-bisect-plan failure-inducing``: bisect to identify transforms that induce failing runs
- ``-bisect-plan masking``: bisect to identify transforms whose removal induces failures

Failure-inducing and masking analysis first verify that the failure/pass changes when all transforms are disabled. They then check individual transforms and, when enabled, every remaining pair. This catches interactions that cross the initial reduction partitions. Pairwise checking is quadratic in the number of unresolved transforms. Failure-inducing analysis can enable it with ``-bisect-pairwise`` (it is off by default); masking analysis always enables it. If the all-disabled configuration still fails, the session completes with no transforms confirmed and the result is inconclusive — the failure is not attributable to a transform.

Scoping with ``-filter``:

- ``-filter`` is a case-sensitive substring match on the full unit test name. It defines which tests run in each iteration — the oracle every iteration is judged by.
- It does not limit which transforms are registered: transforms are registered when the transform stages initialize, so the bisected transform list is the stages' full catalog regardless of the filter.
- The filter is part of the session's identity: a state file can only be resumed with the same filter.

``-bisect-state`` is required when running the worker directly (the supervisor supplies a default when it is omitted). ``-bisect-masking`` is an alias for ``-bisect-plan masking``. ``-bisect-disabled-file <path>`` names a text file (one transform name per line, ``#`` comments allowed) whose transforms are disabled in every iteration, including the baseline.

Quick usage examples for the new plans:

.. code-block:: bash

	# Failure-inducing analysis (all stages)
	dotnet bin/Mosa.Utility.UnitTestBisector.exe -bisect-plan failure-inducing -filter <UnitTestFilter>

	# Failure-inducing analysis with an explicit stage
	dotnet bin/Mosa.Utility.UnitTestBisector.exe -bisect-plan failure-inducing -bisect-stage OptimizationStage -filter <UnitTestFilter>

	# Masking analysis
	dotnet bin/Mosa.Utility.UnitTestBisector.exe -bisect-plan masking -bisect-stage OptimizationStage -filter <UnitTestFilter>

Optional ordering for deterministic plans:

- ``-bisect-order original``: sorted by transform name (default)
- ``-bisect-order random``: randomized order (seeded via ``-bisect-seed``)

For ``random``, use ``-bisect-iterations <N>`` (default 20) to control the total number of iterations in the session.

Supervisor
----------

Use ``Mosa.Utility.UnitTestBisector.Supervisor`` to run one bisector worker iteration per child process and automatically restart until completion. ``-bisect-timeout-minutes <N>`` sets a per-iteration wall-clock limit for the worker (default 0 = no timeout); on timeout the supervisor kills the worker's whole process tree and counts the launch as an abnormal exit under ``-bisect-max-restarts``. ``-bisect-working-dir <path>`` sets the worker's working directory. The supervisor's exit code 0 means the state file reports the session completed — verify completion in the state file itself.

.. code-block:: bash

	dotnet bin/Mosa.Utility.UnitTestBisector.Supervisor.exe -bisect -bisect-state artifact/bisect-state.json -bisect-worker-iteration
