Serial diagnostic records
=========================

This page describes a readable, line-oriented format for MOSA serial
diagnostics. The bare-metal compiler benchmark and selected Kernel and Nova
paths emit ``M1`` records. This is a staged migration: other diagnostics and
device-driver output remain in their existing formats until deliberately
updated. ``serialdebug`` remains the explicit opt-in for kernel serial output;
no filtering behavior is available merely because it appears here.

The same text should be useful in a terminal, a QEMU serial capture, or a
physical serial bridge. Humans should be able to read it without a decoder;
tools should be able to select a subsystem, severity, or event without relying
on message wording.

Existing diagnostic conventions
-------------------------------

Kernel diagnostics include both ``M1`` records and legacy text. The debug writer
emits ``M1 I serial debug.enabled component="kernel"`` at setup when enabled;
older captures contain ``[Serial Debug]``. Lines use LF. Some legacy callers
assemble lines with ``Write`` or include embedded newlines. Output depends on
the platform and execution path; a missing line does not prove that a path was
not reached. On x64 with GUI and ``serialdebug`` enabled, boot-console text is
retained for the graphical boot console instead of being mixed into serial M1
records. Structured boot milestones report service, partition, keyboard and
interrupt initialization; console mode and other platforms keep their existing
console behavior.

Several useful conventions already appear in the kernel:

* Older captures may contain method entry and exit: ``GCMemory:Setup()`` followed by
  ``GCMemory:Setup() [Exit]``. Other components use a dot instead of a colon,
  for example ``Startup.Initialize()`` and ``Startup.Initialize() [Exit]``.
* Older indented context: ``> Initial Stack @`` precedes a hexadecimal stack
  address. Other lines beginning with ``>`` describe available memory or page ranges.
* Older allocation information: ``+ Allocating Memory: size =`` is followed by a
  size and ``@`` with an address. ``+ Allocated New Heap: size =`` reports a
  heap size and address.
* Failure and termination markers: messages such as
  ``VirtualMemoryAllocator: heap size overflow`` may be followed by
  ``***Fatal***`` and ``##KILL##`` from the kernel debug helper. Their presence
  must not be interpreted as a guaranteed complete crash report.
* Older multi-line dumps, such as ``BootMemoryMap - Dump:``, contain headings and
  ``Start:``, ``Size:`` and ``Type:`` fields. Older benchmark captures contain
  ``SAMPLE`` and ``SUMMARY`` lines; see :doc:`baremetal-benchmarks` for the
  current benchmark format.
* x86 secondary-processor startup emits ``M1`` SMP records when ``serialdebug``
  is enabled. Trampoline assignments report decimal ``apic_id`` and hexadecimal
  ``address``, padded to eight digits for 32-bit values or sixteen for larger
  values. Startup and parked counts use ``x86_startup.processors_attempted``
  and ``x86_startup.processors_parked``. Older captures may use decimal addresses
  or contain ``x86.AP:`` lines.
* ARM32 Raspberry Pi 2/3 and ARM64 Limine processor startup emit ``M1`` records
  when ``serialdebug`` is enabled. ARM32 emits debug phase records for
  ``trampoline.installed``, ``mailbox.sent`` and ``release.event.sent``.
  ``M1 I smp processors.online arch=<arch> count=<n>`` is reported only after
  every requested AP acknowledges startup. The APs remain parked; this count
  does not mean the ARM scheduler is running on them. Startup failures use
  ``M1 E smp`` events.
* ARM32 Raspberry Pi 2/3 VideoCore framebuffer setup emits
  ``M1 I framebuffer videocore.ready arch=arm32`` after a supported 32-bit RGB
  framebuffer is allocated. Unsupported boards, timeouts, or invalid responses
  emit ``M1 W framebuffer`` records and leave the optional framebuffer unavailable.
* The shared kernel debug writer emits ``M1 I serial debug.enabled`` when
  ``serialdebug`` is enabled and ``M1 E kernel fatal`` before preserving the
  existing ``***Fatal***`` and ``##KILL##`` markers. HAL abort and FailFast
  emit M1 records as well as their legacy markers. Memory, scheduler, interrupt,
  SMP and startup paths emit M1 records; host-dependent probe lines remain in
  their legacy form as compatibility markers, often alongside M1 records.
* Nova emits ``M1`` boot, desktop, display, terminal and benchmark diagnostics.
  Its opt-in ``network-probe=1`` path reports network configuration, probe
  outcomes and counters; IPv4 values use dotted-decimal notation. It also keeps
  the legacy ``NETWORK-PROBE: DNS address`` and ``NETWORK-PROBE: done`` lines
  for existing smoke-test consumers. Human-facing console and desktop status
  text remains readable legacy output.

These are conventions, not a fully consistent grammar: naming and spacing vary,
not every entry has an exit, and output can be disabled or truncated. Hex
formatting is call-site dependent, so do not assume every number has a ``0x``
prefix. Treat legacy lines as raw text; any heuristic classification should be
optional and should retain the original line.

Current Kernel and Nova records
-------------------------------

Kernel memory records describe allocator setup, page ranges, heap creation,
boot-map dumps and selected failures. Some startup and probe diagnostics remain
legacy text for compatibility. Nova lifecycle and UI records are separate from
its user-facing console text. Detailed network records are emitted
only by the opt-in network probe. These records are written through the kernel
debug writer and therefore remain disabled unless ``serialdebug`` is enabled.

Boot inventory records and monitor compatibility
~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~

The initial stack and lifecycle use ``M1 D boot initialize.begin``,
``initialize.complete``, ``entrypoint.begin`` and ``entrypoint.complete``, and
``M1 I boot initial_stack address=<decimal>``. The Multiboot physical memory
end is ``M1 I memory boot_map.physical_end address=<decimal>``. The value is an
address limit in bytes, not a sum of usable ranges.

With ``serialdebug`` enabled, ``M1 I boot framebuffer.resolution width=<pixels>
height=<pixels>`` reports the graphics resolution supplied by Multiboot or
Limine; ``framebuffer.unavailable`` means no graphics dimensions were supplied.
Nova additionally reports its selected initial desktop size as ``M1 I nova
display.resolution width=<pixels> height=<pixels>``. This may differ from the
boot framebuffer when a graphics device selects another mode.

When Limine supplies a revision 1 or newer mode list, each framebuffer emits
``M1 I boot framebuffer.modes_begin framebuffer=<index> count=<count>`` followed
by ``M1 I boot framebuffer.mode framebuffer=<index> index=<index> width=<pixels>
height=<pixels> bpp=<bits>`` records. These are the modes Limine exposes after
filtering firmware results, not necessarily every hardware or monitor mode.
Older Limine and Multiboot handoffs report ``framebuffer.modes_unavailable``;
invalid lists or entries emit warning records instead of being silently omitted.

On x86 and x64, serial debugging also reports the PC CMOS clock as
``M1 I firmware cmos.date year2_month_day="<year>-<month>-<day>"`` and
``M1 I firmware cmos.time hour_minute_second="<hour>:<minute>:<second>"``.
The year is only the two-digit year within its century, and time is normalized
to 24-hour format. ``cmos.clock_mode binary=<0|1> hour24=<0|1>`` describes
the RTC's original encoding. ``M1 W firmware cmos.clock_unavailable`` means
the RTC was not trusted or could not be read consistently; PVH skips the probe.
When available, ``cmos.legacy_equipment raw=0x...`` and
``cmos.legacy_memory base_kib=<n> extended_kib=<n>`` expose legacy CMOS values
for interest only; firmware can leave them stale or use different conventions.
The clock can also be configured by a virtual machine and is not necessarily
an authoritative wall clock. The previous x64-only ``clock.date`` and
``clock.time`` records are replaced by the shared CMOS records.

A boot-map dump starts with ``M1 D memory boot_map.dump.begin entries=<n>`` and
ends with ``M1 D memory boot_map.dump.complete``. Each slot has three records:
``boot_map.entry.start slot=<n> address=<decimal>``,
``boot_map.entry.size slot=<n> bytes=<decimal>`` and
``boot_map.entry.type slot=<n> type=<n>``. The serial monitor counts distinct
slots observed in valid entry records, rather than counting all three records;
a missing or partial dump is not proof of a complete inventory. It also accepts
the legacy ``Available Memory:``, ``BootMemoryMap - Dump:``, ``Entries:`` and
``Start:`` lines. The monitor recognizes the new serial and first-frame M1
milestones as well as legacy boot milestones when disarming reboot recovery.
Malformed and truncated records remain visible as raw serial output.

Device service startup emits ``M1 I device generic.registered name="..."`` and
``M1 I isa device.registered name="..."``. PCI inventory emits one
``M1 I pci device.discovered`` per device, with hexadecimal ``bus``, ``slot``,
``function``, ``vendor``, ``device``, ``class``, ``subclass``, ``progif``,
``revision``, ``subsystem_vendor``, ``subsystem`` and ``irq`` fields. Each
``M1 I pci bar.discovered`` record includes the same location, hexadecimal
``index``, ``kind`` (``memory``, ``io`` or ``undefined``), hexadecimal ``address``
and ``size``, and ``prefetchable`` (0x0 or 0x1). Matched driver records include a
quoted ``name`` and hexadecimal ``bdf`` (bus * 256 + slot * 8 + function). The
monitor counts device records, not BAR records, and also recognizes older decimal
M1 and legacy ``PCI:`` inventory lines.

The M1 IPv4 writer emits address fields as unquoted dotted-decimal values, for
example ``ipv4=192.0.2.1``. The network probe also emits several records for ARP
sender and target data, separating each IPv4 address from its numeric MAC value.

Benchmark output and result markers today
-----------------------------------------

The bare-metal compiler benchmark writes ``M1`` data and outcome records to
serial debug output when it runs::

    M1 I bench clock hz=3579545 mask=16777215
    M1 I bench config warmups=2 samples=5 minimum_ticks=357955
    M1 I bench sample name="fib(27)" sample=0 ops=1 ticks=357955 checksum=196418
    M1 I bench summary name="fib(27)" ops=1 min=357955 max=357955 total=1789775 samples=5 unit=ticks
    M1 I bench completed result=pass

The numeric sample and summary values above illustrate the format, not a
measured result. Older captures use ``BENCHMARKS,CLOCK``, CSV ``SAMPLE`` and
``SUMMARY`` lines. The clock header gives the tick frequency and counter mask.
Preserve the raw lines, sample index,
operation count, elapsed ticks, checksum and summary fields. Convert ticks to
time only with the reported frequency and normalize by operation count when
comparing results. Keep warmup and calibration outside the measured interval;
serial output occurs after each sample's measurement. See
:doc:`baremetal-benchmarks` for execution conditions, clock limitations and
interpretation.

``M1 I bench completed result=pass`` means the benchmark runner completed its
validated workloads; it does not mean that unrelated tests passed. An unavailable
timer reports ``M1 W bench skipped reason=performance_timer_unavailable`` instead.
A checksum, timer or sampling failure throws without reporting completion; the
runner does not promise a failure record. Missing completion is an incomplete or
unknown outcome, not proof of success or a specific failure. Older captures use
``BENCHMARKS,PASS`` and ``BENCHMARKS,SKIP,performance timer unavailable``.

Other markers remain in use and have different scopes:

* ``##PASS##`` (two ``#`` characters on each side) is a success marker. The
  launcher's test monitor treats a received line containing it as success and
  stops the guest. What it proves depends on the emitting program; it does not
  imply that unrelated tests passed.
* ``##FAIL##`` marks failure where emitted, but is not a universal launcher
  failure signal. The GC object extent test also calls the fatal helper on failure.
* ``##KILL##`` is recognized by the launcher as a kill signal.
* The optional TestWorld hardware smoke test emits ``MOSA-HW-START <run-id>``,
  ``MOSA-HW-ARCH <architecture>``, ``MOSA-HW-PASS arithmetic-memory`` or
  ``MOSA-HW-FAIL arithmetic-memory``; its success path also emits
  ``MOSA-HW-END <run-id>``. The hardware result covers that check, not the
  entire machine.

These markers are meaningful to existing consumers. Preserve their exact spelling
and handling until those consumers are deliberately migrated. Disabled or lost
serial output, a disconnect, timeout, or missing completion marker must not be
reported as PASS.

Proposed record shape
---------------------

A proposed record is one ASCII line::

	M1 I boot stage.begin stage=memory
	M1 I boot stage.end stage=memory
	M1 W memory allocation.failed pages=4
	M1 I smp processors.online arch=arm32 count=4
	M1 E smp startup.timeout arch=arm64 started=1 expected=3

``M1`` identifies this format and version. The first four space-separated
items are fixed-position: prefix, severity, component and event. The severity is
``E`` (error), ``W`` (warning), ``I`` (information), ``D`` (debug) or ``T``
(trace). The component is a stable subsystem name such as ``boot``, ``memory``
or ``scheduler``. The event is a stable lowercase dotted name describing what
happened. Component and event names use lowercase ASCII letters, digits,
underscores, hyphens and dots, and start with a letter.

Optional context follows as space-separated ``key=value`` pairs. The fixed
header is always present so each complete line can be filtered independently,
without requiring a preceding session header or a lookup table.

Keys use lowercase ASCII letters, digits, underscores and dots, and start with a
letter. Bare values use ASCII letters and digits plus ``_``, ``-``, ``.`` and
``/``; other values use double quotes. Quoted values escape ``\`` as ``\\``,
``"`` as ``\"``, carriage return as ``\r`` and line feed as ``\n``. Encode
other bytes outside printable ASCII as ``\xHH`` (two uppercase hexadecimal
digits); strings containing non-ASCII text are represented as escaped UTF-8
bytes. A literal line feed terminates a record; accept either LF or CRLF.
Optional fields may appear in any order after the event and must not be
duplicated. Numbers are decimal unless explicitly prefixed with ``0x`` for hexadecimal;
units are indicated by the field name or a separate ``unit`` field. A parser
must not infer a type merely from the value's spelling unless the event schema
defines it.

Additional fields provide context. Unknown fields and event names must be
preserved or ignored, not treated as errors by otherwise compatible readers.
Unrecognized versions, malformed lines, partial lines and existing unstructured
output should remain visible as raw text rather than being silently discarded.
A field named ``message`` may contain readable detail, but tools should filter
on stable fields rather than parsing its prose::

	M1 E storage read.failed device=0 block=42 message="request timed out"

The boot, memory and storage examples are illustrative only; they do not imply
that those events or fields are emitted today. For example, the legacy ``GCMemory:Setup()`` and
``GCMemory:Setup() [Exit]`` pair could eventually become::

    M1 T memory method.enter method=GCMemory.Setup
    M1 T memory method.exit method=GCMemory.Setup

A future converter must not assume these lines are a uniquely matched call pair:
legacy output does not provide call identifiers and may be filtered, interleaved
or incomplete. Existing output stays unchanged until deliberately migrated.

Methods and data points
-----------------------

When method tracing is explicitly enabled, use matching ``method.enter`` and
``method.exit`` events, a stable method name, and a call identifier when one is
available::

	M1 T memory method.enter method=PageAllocator.Allocate call=17 pages=4
	M1 T memory method.exit method=PageAllocator.Allocate call=17 result=0x1000

The identifier should distinguish simultaneously active calls within a boot;
``cpu`` and ``thread`` fields can supply additional context when known. A
``method.exit`` may include an outcome such as ``status=error`` rather than a
result. Missing exits can mean dropped output, filtering, a crash or a method
that has not returned; they do not prove a specific failure. Do not invent call
identifiers or thread context when they are unavailable.

For measurements, identify the value and unit explicitly::

	M1 D memory metric name=free_pages value=128 unit=pages
	M1 D storage metric name=read_duration value=240 unit=us

Optional elapsed-time fields must name their unit, for example ``elapsed_us``.
They describe time since a documented origin and must not be interpreted as wall
clock time. Omit a timestamp or duration if no reliable clock is available. If a
counter wraps, its width and frequency must be documented for that event.

Future benchmark data and existing outcomes
-------------------------------------------

The compiler benchmark uses the ``M1`` data and outcome records shown above.
Other benchmark producers can migrate individually, with their consumers and
event schemas updated together. Readers should continue accepting the older
``BENCHMARKS,PASS`` completion marker in existing captures.

Retain ``##PASS##``, ``##FAIL##``, ``##KILL##`` and the hardware smoke markers;
they have different scopes and must not be interpreted interchangeably. The
benchmark runner does not guarantee a failure record on exceptions.

Define benchmark names, units and field meanings as stable event schemas before
use. Preserve raw timing and operation counts rather than transmitting only
rounded rates; include enough clock and run context to interpret captured data,
including when records are separated or lost. A future host may associate
samples with a run using a boot or run identifier when available, but must not
assume a missing identifier or terminal result. Report PASS only after validation
and completion; FAIL and SKIP must be distinct from an incomplete or unknown
run. Do not equate an individual check's PASS with an overall boot, test-suite
or benchmark PASS.

Keep existing outcome markers visible when verbose trace or sample records are
filtered, and avoid per-sample allocation and serial writes inside the timed
interval. The current benchmark formats each line as an allocated string after
measurement; allocation-free output remains future work. Summary-only modes may
reduce traffic but should explicitly state when individual samples were omitted.

Serial bandwidth
----------------

Serial links are slow, so keep records short as well as readable. At 115200 baud
with 8N1 framing, the theoretical maximum is 11,520 bytes per second: a 100-byte
record takes about 8.7 ms on the wire, before software and device overhead. A
high rate of individual traces can dominate execution time.

Use the compact fixed header, short but recognizable stable names, and only the
fields needed for an event. Omit optional context rather than emitting empty
values; do not omit units or other context needed to interpret a measurement.
Filter before formatting or transmitting. Prefer summaries or counters over
per-operation records for high-frequency paths, and rate-limit deliberately with
drop counts where practical. Define per-event byte and rate budgets when adding
producers; measure actual bytes and execution impact on the intended transport.
Avoid opaque numeric dictionaries, compression or session-dependent abbreviations
that make a captured line unreadable or impossible to interpret independently.

Compatibility and operational safety
------------------------------------

* ``serialdebug`` remains off by default. Enabling or filtering future records
  must be explicit; method traces and frequent metrics should be opt-in because
  serial output can substantially slow execution.
* Do not mix text records into a serial channel carrying the host-driven binary
  unit-test request/result protocol. A separate transport or an explicitly
  designed and negotiated protocol change would be needed. See
  :doc:`unit-tests`.
* Keep existing plain-text diagnostics and historical benchmark CSV captures
  readable during migration. Do not reinterpret a legacy line as a record
  merely because it contains similar words.
* Serial output is not authenticated or encrypted. Do not emit credentials,
  tokens, webhook URLs, private data, or sensitive parameter values. Treat
  addresses and other diagnostic data as potentially sensitive.
* Avoid OS memory allocations when producing diagnostic records wherever
  possible, not just in timing-sensitive paths. Prefer writing existing strings
  and scalar values directly or using bounded, preallocated buffers rather than
  building formatted strings or allocating per record. Keep disabled diagnostics
  from allocating or formatting their arguments. Any unavoidable allocation must
  be explicit and appropriate for the execution context.
* Avoid blocking or expensive formatting in interrupt, early-boot and other
  timing-sensitive paths. Diagnostics must not depend on services that are not
  initialized there. Rate-limit or suppress repetitive events deliberately, and
  expose any drops when practical.
* A future implementation needs a defined strategy for concurrent writers,
  bounded record size, partial writes and crashes. Readers must tolerate
  interleaved or truncated data; a prefix alone cannot guarantee record
  integrity. Do not claim atomic records until the transport enforces them.

Migration
---------

First agree on a small set of useful events and their fields. Implement and test
writers and readers together on an isolated diagnostic stream, including quoting,
unknown fields, malformed and truncated lines, concurrency and filtering. Add
individual producers only when their existing consumers and performance impact
are understood. Keep legacy output available until its users have migrated;
avoid a repository-wide rewrite. A future incompatible grammar should use a new
version prefix rather than silently changing the meaning of ``M1``.
