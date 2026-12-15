##########
Unit tests
##########

The MOSA project has an extensive set of unit tests to help validate that the MOSA compiler is emitting correct binary code.

The x86 bare-metal runner is the supported test target. The x64 runner is experimental: selected tests pass, but the complete suite still encounters guest crashes, and optimized x64 startup has not been validated. Its standard script uses ``-oMax`` and does not include fuzzy tests.

Run ``Tests\RunUnitTests-x86.bat`` on Windows or ``Tests/RunUnitTests-x86.sh`` on Linux for x86. The standard runner uses all available threads. The experimental non-fuzzy x64 suite is available through ``Tests\RunUnitTests-x64.bat`` on Windows and ``Tests/RunUnitTests-x64.sh`` on Linux; it runs at ``-oMax``. These scripts resolve paths relative to their own location and accept additional runner arguments.

The x86 and x64 runners use the same host batch queue and crash recovery: outstanding tests are requeued after a guest failure and retried individually to identify a crashing test. The x86 guest receives requests through its interrupt-driven queue. The experimental x64 guest has no interrupt-driven receiver; it first receives a bounded batch in full, then executes it. The host buffers further x64 batches until the last response from the current batch, avoiding UART overrun while tests run. Diagnostic rates include compilation and startup; compare count and timestamp differences to measure execution throughput.

For ARM32, build ``Mosa.Tool.Launcher.Console`` and ``Mosa.BareMetal.TestWorld.ARM32``, then run ``Tests\RunUnitTests-ARM32.bat`` on Windows or ``bash Tests/RunUnitTests-ARM32.sh`` on Linux. These scripts require QEMU and execute four fixed call-order checks in ARM32 TestWorld at ``-oMax``. They are smoke tests, not the host-driven unit-test suite or fuzzy tests, and return a nonzero exit code if the guest does not report success.

Experimental ARM32 host-driven tests
------------------------------------

The ARM32 host runner boots a separate guest on QEMU's Raspberry Pi 2 model. Build ``Mosa.UnitTests.BareMetal.ARM32``, ``Mosa.Utility.UnitTests``, and ``Mosa.Plug.Korlib.ARM32`` first. Run ``Tests\RunSelectedUnitTests-ARM32.bat`` or ``bash Tests/RunSelectedUnitTests-ARM32.sh``; with no arguments these select ``Arm32RunnerTests`` at ``-oMax``. To select a different method, pass runner options, for example:

.. code-block:: text

    dotnet bin/Mosa.Utility.UnitTests.dll -arm32 -filter CallOrderTests.CallOrderI4I4_2 -o1 -check

A nonempty filter is required. The selected methods must be static and return a boolean, character, or integer of at most 32 bits, with at most four parameters of those same types. Unsupported signatures fail before image compilation; 64-bit and floating-point parameters or returns, void returns, and full-suite execution are not supported. The guest receives and executes one request at a time; the host computes expectations and reports mismatches as on x86. The synchronized serial handshake discards startup console output. Timeouts and crash recovery apply, but runtime and exception support remain experimental. Selected tests have been validated at ``-o0`` and ``-o1``; the script default ``-oMax`` has not yet been validated. The separate TestWorld smoke scripts above remain available.

Run ``Tests/Test-Harness-Tools/DeveloperValidation/ARM32UnitTestValidation.ps1`` in PowerShell to check zero-to-four-argument calls, a deliberately wrong guest result, unsupported signatures and unmatched filters. It also checks full ARM32 TestWorld image compilation at ``-o8`` without booting that image. It requires QEMU; ``-OutputRoot`` changes the dedicated runtime-output directory.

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

The ``-bisect-stage`` option specifies which compiler stage to bisect. The most common stage — and the default — is ``OptimizationStage``. You can override it with any ``BaseTransformStage`` subclass name (short or fully qualified).

Supported plans:

- ``-bisect-plan disable-one``: disable one transform at a time
- ``-bisect-plan enable-one``: enable one transform at a time
- ``-bisect-plan random``: randomly enable/disable all transforms each iteration (resumable)
- ``-bisect-plan failure-inducing``: bisect to identify transforms that induce failing runs
- ``-bisect-plan masking``: bisect to identify transforms whose removal induces failures

Failure-inducing and masking analysis first verify that the failure/pass changes when all transforms are disabled. They then check individual transforms and, when enabled, every remaining pair. This catches interactions that cross the initial reduction partitions. Pairwise checking is quadratic in the number of unresolved transforms. Failure-inducing analysis can enable it with ``-bisect-pairwise`` (it is off by default); masking analysis always enables it. If the all-disabled configuration still fails, the session reports the result as inconclusive rather than attributing the failure to a transform.

Observation scoping with ``-filter``:

- when ``-filter`` is provided, observed transforms are limited to methods selected by that filter
- without ``-filter``, observed transforms come from all compiled methods

With ``-filter``, continued passes can still surface additional transforms from the same filtered methods as optimization state changes across iterations.

Quick usage examples for the new plans:

.. code-block:: bash

	# Failure-inducing analysis (uses default OptimizationStage)
	dotnet bin/Mosa.Utility.UnitTestBisector.exe -bisect-plan failure-inducing -filter <UnitTestFilter>

	# Failure-inducing analysis with an explicit stage
	dotnet bin/Mosa.Utility.UnitTestBisector.exe -bisect-plan failure-inducing -bisect-stage OptimizationStage -filter <UnitTestFilter>

	# Masking analysis
	dotnet bin/Mosa.Utility.UnitTestBisector.exe -bisect-plan masking -bisect-stage OptimizationStage -filter <UnitTestFilter>

Optional ordering for deterministic plans:

- ``-bisect-order original``: discovery order (default)
- ``-bisect-order count``: prioritize lower-observed transforms first
- ``-bisect-order random``: randomized order (seeded via ``-bisect-seed``)

For ``random``, use ``-bisect-iterations <N>`` (default 20) to control how many iterations are run per invocation.

Supervisor
----------

Use ``Mosa.Utility.UnitTestBisector.Supervisor`` to run one bisector worker iteration per child process and automatically restart until completion.

.. code-block:: bash

	dotnet bin/Mosa.Utility.UnitTestBisector.Supervisor.exe -bisect -bisect-state artifact/bisect-state.json -bisect-worker-iteration
