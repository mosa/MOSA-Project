Serial diagnostic records
=========================

This page proposes a readable, line-oriented format for future MOSA serial
diagnostics. It is a direction for new or deliberately migrated output, not a
description of a format already implemented. Existing diagnostics, benchmark
output, device drivers and host tools remain unchanged until they are explicitly
updated. No boot option or filtering behavior described here is available merely
because it appears in this proposal.

The same text should be useful in a terminal, a QEMU serial capture, or a
physical serial bridge. Humans should be able to read it without a decoder;
tools should be able to select a subsystem, severity, or event without relying
on message wording.

Existing diagnostic conventions
-------------------------------

Current kernel diagnostics are human-readable text, not ``M1`` records.
When enabled, the kernel debug writer emits ``[Serial Debug]`` at setup and uses
line feeds for ``WriteLine``. Callers also use ``Write`` to assemble lines, and
some messages contain embedded newlines. Output depends on the platform and
which paths execute; a missing line does not prove that a path was not reached.

Several useful conventions already appear in the kernel:

* Method entry and exit: ``GCMemory:Setup()`` followed by
  ``GCMemory:Setup() [Exit]``. Other components use a dot instead of a colon,
  for example ``Startup.Initialize()`` and ``Startup.Initialize() [Exit]``.
* Indented context: ``> Initial Stack @`` precedes a hexadecimal stack
  address. Other lines beginning with ``>`` describe available memory or page ranges.
* Allocation information: ``+ Allocating Memory: size =`` is followed by a
  size and ``@`` with an address. ``+ Allocated New Heap: size =`` reports a
  heap size and address.
* Failure and termination markers: messages such as
  ``VirtualMemoryAllocator: heap size overflow`` may be followed by
  ``***Fatal***`` and ``##KILL##`` from the kernel debug helper. Their presence
  must not be interpreted as a guaranteed complete crash report.
* Multi-line dumps, such as ``BootMemoryMap - Dump:``, contain headings and
  ``Start:``, ``Size:`` and ``Type:`` fields. Benchmark ``SAMPLE`` and
  ``SUMMARY`` lines have their own documented format; see
  :doc:`baremetal-benchmarks`.

These are conventions, not a fully consistent grammar: naming and spacing vary,
not every entry has an exit, and output can be disabled or truncated. Hex
formatting is call-site dependent, so do not assume every number has a ``0x``
prefix. Treat legacy lines as raw text; any heuristic classification should be
optional and should retain the original line.

Proposed record shape
---------------------

A proposed record is one ASCII line::

	M1 I boot stage.begin stage=memory
	M1 I boot stage.end stage=memory
	M1 W memory allocation.failed pages=4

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

Examples are illustrative only; they do not imply that these events or fields
are emitted today. For example, the legacy ``GCMemory:Setup()`` and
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
* Keep existing plain-text diagnostics and existing formats such as benchmark
  CSV readable during migration. Do not reinterpret a legacy line as a record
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
