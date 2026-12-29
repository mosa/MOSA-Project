#####################
Exception dispatch
#####################

MOSA uses a shared two-phase dispatcher for catch, filter, finally, and fault
handlers. Architecture-specific code calls and returns from funclets, while
``Mosa.Runtime.ExceptionDispatcher`` searches for a handler and unwinds protected
regions.

.. graphviz:: mosa-exception-dispatch.dot

Search phase
------------

The dispatcher walks from the throwing frame towards older frames. It subtracts
the platform call-site offset from each return address before method lookup and
protected-region matching. This also handles a call instruction at the end of a
method, where the raw return address can equal the method end.

A typed catch is accepted when its exception type matches. A filter funclet is
called with the dispatch context marked ``FilterActive``; a false result continues
the search and a true result accepts that clause. If a filter throws, the owning
dispatcher resumes and continues the original search with the replacement
exception. The CIL decoder computes reachability before creating blocks, so an
``endfilter`` following a direct ``throw`` is not decoded as a reachable filter
return. A direct-throw fixture retains an unreachable filter result before
``endfilter`` so later metadata writers can validate its evaluation stack. Prefix
state is cleared across skipped unreachable instructions and at block boundaries.

No ordinary cleanup funclets run during the search phase.

Unwind phase
------------

After a handler is accepted, the dispatcher walks the same frames again and runs
required finally/fault funclets in nesting order. Normal funclet return continues
the unwind. A replacement exception starts a new dispatch while the suspended
context and exception-object slots preserve the previous dispatch.

A handler inside the active cleanup funclet uses ``LocalHandlerJump`` and retains
the current nested-dispatch stack pointer. An escaping handler restores the
previous hidden context/object slots, marks the abandoned cleanup so it is not run
again, and uses the ordinary frame jump. An exception escaping an active filter
instead resumes that filter's owning dispatcher at its recorded boundary.

Exception metadata
------------------

Each method can reference a protected-region table and, after its parameter
definitions, an exception-funclet range table. Protected-region field 11 is the
append-only funclet-parent clause index; ``uint.MaxValue`` means no parent. The
separate parent clause index describes try-region nesting and is not interchangeable
with funclet ownership.

Filter ownership is recorded from IL intervals on basic blocks and preserved when
critical edges are split. Blocks copied by method inlining inherit the explicit
ownership of their call-site block because they execute in that caller's filter
activation. Transform-generated blocks inherit ownership from the active transform's
source block, with an explicit source override available for special cases. Generated
blocks without explicit ownership are excluded from native funclet ranges rather than
admitted by guessing from their labels. Funclet entry and return boundaries retain instruction identity, so later block splits cannot
invalidate them. Native funclet ranges let the dispatcher verify that the actual
call site belongs to the active filter clause. See :doc:`runtime-tables` for the
binary layouts.

Frame-walk validation
---------------------

Every dispatcher walk reads a two-native-word frame header through the shared
validator. Frame addresses must be aligned and at least ``0x1000``; non-null
previous-frame links must be aligned and strictly increasing on the downward-
growing stacks. This rejects self-links and multi-frame cycles without imposing a
frame-count limit. A malformed header or link raises runtime fault ``0xBAD00003``
rather than silently ending dispatch. Null return addresses and null previous
links retain their existing termination behavior. A null initial dispatcher frame
also follows the platform's unhandled-exception path rather than being treated as
a malformed link.

The validator supports overflow-safe stack bounds. The bare-metal kernel supplies
bounds when the current frame belongs to the scheduler's current thread stack.
Boot, interrupt, test-runner, and other stack owners do not yet register their
ranges, so dispatch retains unknown bounds on those paths rather than inferring
limits from the current stack pointer.

Current limitations
-------------------

The implementation is not yet complete CLR exception support:

* Forced or moving GC during suspended filter/cleanup dispatch is not implemented
  or validated, and all raw dispatch pointers are not comprehensively rooted.
* Arbitrary shared or discontiguous CFG ownership and protected-region membership
  are not proven complete for every compiler transformation.
* Only the first discovered active cleanup context is restored; chains of
  simultaneously active cleanup contexts need further work.
* Stack bounds are registered only for the scheduler's current thread stack;
  alignment and monotonic-link checks do not prove that every header on boot,
  interrupt, or test-runner stacks is mapped.
* Direct observation of cleanup execution before an unhandled-exception crash is
  not implemented in the test runner.
* x64, ARM32, and ARM64 test runners remain experimental. Passing focused QEMU
  fixtures does not imply complete runtime or exception support on those targets.
