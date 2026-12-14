##########
Unit tests
##########

The MOSA project has an extensive set of unit tests to help validate that the MOSA compiler is emitting correct binary code.

The x86 bare-metal runner is the supported test target. The x64 runner is experimental: selected tests pass, but the complete suite still encounters guest crashes, and optimized x64 startup currently fails. Its all-threads script uses ``-o0`` and does not include fuzzy tests.

On Windows, execute ``Tests\RunUnitTests-x86.bat`` or ``Tests\RunUnitTests-AllThreads-x86.bat`` for x86. ``Tests\RunUnitTests-AllThreads-x64.bat`` runs the experimental non-fuzzy x64 suite. The scripts use paths relative to the ``Tests`` directory.

Both runners use the same host batch queue and crash recovery: outstanding tests are requeued after a guest failure and retried individually to identify a crashing test. The x86 guest receives requests through its interrupt-driven queue. The experimental x64 guest has no interrupt-driven receiver; it first receives a bounded batch in full, then executes it. The host buffers further x64 batches until the last response from the current batch, avoiding UART overrun while tests run. Diagnostic rates include compilation and startup; compare count and timestamp differences to measure execution throughput.

For ARM32, build ``Mosa.Tool.Launcher.Console`` and ``Mosa.BareMetal.TestWorld.ARM32``, then run ``Tests\RunUnitTests-ARM32.bat`` on Windows or ``bash Tests/RunUnitTests-ARM32.sh`` on Linux. These scripts require QEMU and execute four fixed call-order checks in ARM32 TestWorld at optimization level 0. They are smoke tests, not the host-driven unit-test suite or fuzzy tests, and return a nonzero exit code if the guest does not report success.

Experimental ARM32 host-driven tests
------------------------------------

The ARM32 host runner boots a separate guest on QEMU's Raspberry Pi 2 model. Build ``Mosa.UnitTests.BareMetal.ARM32``, ``Mosa.Utility.UnitTests``, and ``Mosa.Plug.Korlib.ARM32`` first. Run ``Tests\RunSelectedUnitTests-ARM32.bat`` or ``bash Tests/RunSelectedUnitTests-ARM32.sh``; with no arguments these select ``Arm32RunnerTests``. To select a different method, pass runner options, for example:

.. code-block:: text

    dotnet bin/Mosa.Utility.UnitTests.dll -arm32 -filter CallOrderTests.CallOrderI4I4_2 -o1 -check

A nonempty filter is required. The selected methods must be static and return a boolean, character, or integer of at most 32 bits, with at most four parameters of those same types. Unsupported signatures fail before image compilation; 64-bit and floating-point parameters or returns, void returns, and full-suite execution are not supported. The guest receives and executes one request at a time; the host computes expectations and reports mismatches as on x86. The synchronized serial handshake discards startup console output. Timeouts and crash recovery apply, but runtime and exception support remain experimental. Selected tests have been validated at ``-o0`` and ``-o1``; higher optimization levels are not validated. The separate TestWorld smoke scripts above remain available.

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

Developer guidance
------------------

Compiler xUnit tests
~~~~~~~~~~~~~~~~~~~~

Platform-specific compiler tests live in ``Mosa.Compiler.x86.xUnit``,
``Mosa.Compiler.x64.xUnit``, ``Mosa.Compiler.ARM32.xUnit``, and
``Mosa.Compiler.ARM64.xUnit``. Platform-independent compiler and linker tests
remain in ``Mosa.Compiler.Framework.xUnit``. The ARM64 extended multiply tests
are skipped until the corresponding backend instructions are available.

Quick validation
~~~~~~~~~~~~~~~~

The bare-metal runner computes expected results on the host. x86 is supported; x64 and selected ARM32 tests are experimental. The cross-architecture checks below compile methods but do not execute them. A filter selects tests to execute, but the runner still compiles a complete bootable test image. An unmatched filter fails rather than reporting a successful empty run.

Building ``Mosa.Utility.UnitTests`` also builds ``Mosa.UnitTests`` so host discovery and the bare-metal test assembly stay in sync. If the runner reports that a discovered method is missing from the compiled test assemblies, rebuild these projects together rather than mixing binaries from different builds. The platform-specific bare-metal runner and plug assemblies must also be built before execution; the script below builds all required projects.

From the repository root, with the .NET SDK, PowerShell and QEMU installed, run:

.. code-block:: powershell

    ./Tests/Test-Harness-Tools/DeveloperValidation/QuickValidation.ps1

By default this builds the required projects, checks ``CallOrderI4I4_2`` on x86 at optimization level 0, and executes its x86 tests in QEMU. Override ``-CompileFilter``, ``-TestFilter`` and ``-Optimization`` for another test. Method compilation uses MOSA names (``Type::Method``); unit-test discovery uses reflection names (``Type.Method``). Use ``-CompileOnly`` to omit QEMU execution. Output and errors are printed to the console and the script exits nonzero on failure.

Optionally include other architectures in the compile-only checks; execution remains x86:

.. code-block:: powershell

    ./Tests/Test-Harness-Tools/DeveloperValidation/QuickValidation.ps1 -Platforms x86,x64,ARM32

To isolate both .NET build artifacts and MOSA output from the shared ``bin`` and temporary folders:

.. code-block:: powershell

    ./Tests/Test-Harness-Tools/DeveloperValidation/QuickValidation.ps1 -OutputRoot /absolute/path/to/validation

The output root must be dedicated to the run; concurrent runs should use distinct roots. Builds can also specify absolute ``MosaOutputPath`` and ``MosaIntermediateRoot`` MSBuild properties directly. The latter is a root under which each project gets its own intermediate directory.

For a compile-only check without the script, build ``Mosa.Tool.Compiler`` and a bootable entry assembly, then run:

.. code-block:: bash

    dotnet bin/Mosa.Tool.Compiler.dll bin/Mosa.BareMetal.TestWorld.ARM32.dll -arm32 -o0 -check -compile-filter 'CallOrderTests::CallOrderI4I4_2'

``-compile-filter`` is a case-sensitive substring of the MOSA method's full name, including its type. Matching compilable methods are compiled individually; no image is linked or executed, dependencies are not compiled as a test, and no output binary is produced. No matches or a compilation error return a nonzero exit code. This check is not a substitute for whole-image compilation or execution. The entry assembly must have a valid startup method and its runtime and plug assemblies must be available.

Direct IR execution
~~~~~~~~~~~~~~~~~~~

The runner can inject a test-defined IR rewriting stage after CIL decoding, before optimization and platform lowering. Build a separate assembly referencing ``Mosa.Utility.UnitTests`` and implement a public, parameterless subclass of ``DirectIRTestStage``. Override ``Rewrite`` to modify ``BasicBlocks`` and return the number of replacements. Select exactly one unit-test method and provide the assembly and fully qualified stage name:

.. code-block:: bash

    dotnet bin/Mosa.Utility.UnitTests.dll -filter 'MyTests.MyMethod' -ir-stage path/to/Stages.dll MyNamespace.MyStage -o0 -check

The stage runs only for that selected method and must report at least one replacement. The runner fails if the method is not compiled or the stage reports no replacements. The test author must ensure the replacement has the intended types and semantics and that host expected results are appropriate; this interface does not verify equivalence. Generated code is executed by the bare-metal runner; ARM32 execution is subject to the selected-test restrictions above.

``QuickValidation.ps1`` also accepts ``-IRStageAssembly`` and ``-IRStageType`` together to inject a stage during its execution step; its compile-only checks do not use the stage.

To check the extension point itself, run ``./Tests/Test-Harness-Tools/DeveloperValidation/DirectIRValidation.ps1`` from the repository root. This builds a sample stage and checks successful execution, observable behavioral failures, and invalid stage and selection errors in x86 QEMU. Pass ``-Optimization`` to choose the optimization level.

Selective instruction generation
~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~

Run the generator from ``Source`` with ``--architecture IR``, ``x86``, ``x64``, ``ARM32`` or ``ARM64`` to update only that target's generated files. For example:

.. code-block:: bash

    cd Source
    dotnet run --project Mosa.Utility.SourceCodeGenerator -- --architecture ARM32

Without the option it generates all targets, as before. Invalid arguments return a nonzero exit code.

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
