# TLB Shootdown and Deferred Page Free — Specification

## 1. Purpose

This spec defines how the MOSA BareMetal kernel (x86 and x64) invalidates
stale TLB entries across cores, and how page frees are deferred until that
invalidation is proven complete on every core.

The problem it solves: removing a page-table entry stops *new*
translations, but every core's TLB may still hold the old translation.
A frame whose translation survives anywhere can be written through the
stale entry after the frame has been reused. The mechanism here makes a
translation change — unmap, remap, protection change, free — *complete*
only when every online core has provably dropped the old translation,
and it batches those changes so the cross-core cost is paid once per
batch instead of once per page.

## 2. Model and assumptions

- **Single address space.** There is one page-table tree, shared by all
  cores. No per-process page tables exist.
- **Mappings are 1:1 today.** A frame is mapped at exactly one virtual
  address (outside the permanent kernel direct map). Reverse mapping
  does not exist and is not introduced by this spec.
- **Liveness is decided outside this mechanism.** The kernel frees a
  page only when the GC allocator reports no references to it. This
  mechanism executes frees safely; it does not decide them.
- **x86/x64 TLB semantics.** `INVLPG` invalidates one page's entry on
  the executing core only. There is no broadcast invalidation; reaching
  other cores is a software protocol built on IPIs (the shootdown).

## 3. Definitions

- **Translation change** — any modification to an existing page-table
  entry: unmap, remap to a different frame, or protection change.
- **Queue** — the dedicated shootdown page (§4) holding pending changes.
- **Round** — one execution of the shootdown protocol (§6) covering a
  snapshot of the queue.
- **Initiator** — the core running a round. **Handler** — the code each
  other core runs on receipt of the shootdown IPI.
- **Online core** — a core currently running and expected to respond to
  IPIs. Parked or removed cores are not online (§8).

## 4. The queue page

One dedicated page, at a fixed kernel address, structured as:

| Offset | Field | Meaning |
|---|---|---|
| 0 | `lock` | Spin lock guarding the header and the entry list. |
| 8 | `count` | Number of entries currently in the list. |
| 16 | `round_end` | Snapshot bound of the active round: entries `[0, round_end)` belong to it. 0 when no round is active. |
| 24 | `acks` | Cores that have not yet acknowledged the active round. |
| 32 | `active` | Non-zero while a round is in progress. |
| 64… | entries | 16 bytes each: `va` (8 bytes), `frame` (8 bytes). Capacity 252 entries. |

Each **entry** is a pair:

- `va` — the virtual address whose translation changed and must be
  invalidated on every core.
- `frame` — the physical frame address to release (mark available in
  the frame bitmap) when the round completes, or 0 when the change
  releases no frame.

A plain page free is the entry `(the frame's one VA, the frame)`. A pure
translation change is `(the VA, 0)`. The pair form is fixed by this
spec from the start, so later operations (§10) need no format change.

## 5. Operations

**What queues an entry:**

- **Free** — when the GC allocator releases a page (and, once page
  sharing exists, its mapping count is 0 — §10). Entry: `(VA, frame)`.
- **Unmap / remap / protection change** — including copy-on-write
  write-protect and COW break. Entry: `(VA, 0)`, or `(VA, old frame)`
  when the change also releases the previously mapped frame.

**What never queues:** a new mapping into a previously not-present
slot. No stale translation of it can exist on any core.

**Ordering rule:** the page table is changed *first*, the entry queued
*second* — never the reverse. If an entry were queued before its PTE
changed, a core could invalidate, re-walk the still-old PTE, and
re-cache the stale translation behind the round's back.

**The add path** (any core, thread context):

1. Take `lock`.
2. Scan `[0, count)`: if an entry for the same VA already exists, merge
   — keep one entry, and if either side carries a frame to release,
   the merged entry carries it. Do not append a duplicate.
3. Otherwise append the entry; `count++`.
4. Release `lock`.
5. If the append filled the page and no round is active, the adder
   initiates a round (§6). If a round is active, the entry simply waits
   for the next round. If the page is full *and* a round is active, the
   adder waits for the active round to complete, then retries the add.

Adding an entry never touches the frame bitmap. A queued frame is, to
the allocator, simply still allocated; there is no per-frame "freeing"
state anywhere in the system.

## 6. The round protocol

**Triggers.** A round starts when: (a) an add fills the page and no
round is active — the filling core initiates; (b) the frame allocator
cannot satisfy an allocation and forces a round to reclaim queued
frames; (c) an operation that requires its translation change to be
globally visible forces a round and waits for the round covering its
entry to complete (queue-and-wait).

**Steps.**

1. **Start.** The initiator takes `lock`, sets `round_end = count`,
   `acks = (online core count − 1)`, `active = 1`, and releases `lock`.
   All header writes of this step must be visible to other cores before
   any IPI of this round can be observed by them. Entries added after
   this moment have indices ≥ `round_end` and belong to the next round.
2. **Self-invalidate.** The initiator executes `INVLPG` for every VA in
   `[0, round_end)` on its own TLB. The initiator never IPIs itself.
3. **Notify.** The initiator sends the shootdown IPI — a dedicated
   interrupt vector reserved for this purpose, used by no device — to
   every other online core via the Local APIC.
4. **Handle.** Each receiving core runs the handler (§7).
5. **Wait.** The initiator spins reading `acks` until it reaches 0,
   subject to the removed-core forgiveness rule (§8). The initiator
   does not hold `lock` while waiting.
6. **Complete.** Only after `acks == 0`: for each entry in
   `[0, round_end)` with `frame != 0`, mark that frame available in
   the frame bitmap. Any other waiter on this round (trigger (c)) may
   proceed from this point, not before.
7. **Reset.** The initiator takes `lock`, moves the tail entries
   `[round_end, count)` down over the consumed range,
   `count −= round_end`, `round_end = 0`, `active = 0`, releases
   `lock`.

## 7. The handler protocol

On receipt of the shootdown IPI, a core:

1. If `active == 0`, does nothing and returns (a late IPI from a
   previous round is harmless by construction).
2. Otherwise executes `INVLPG` for every VA in `[0, round_end)`.
3. Then decrements `acks` by one, using a locked (atomic) operation.
4. Sends EOI to its Local APIC and returns.

Rules binding the handler:

- **Invalidate first, decrement second** — always, in that order. The
  decrement is the proof the invalidations happened; it must never be
  observable before them.
- **The handler never takes `lock`.** A core can be interrupted while
  holding `lock` in the add path; a handler that tried to acquire it
  would deadlock against itself. The handler only reads `active` and
  `round_end` — both immutable for the life of the round — and performs
  the atomic decrement.
- Because the handler always invalidates the *currently published*
  range before decrementing, no generation counter is needed: whichever
  round's IPI woke the core, it has done the active round's work before
  it acks anything.

## 8. Core lifecycle

- The ack target set is the online cores at round start, minus the
  initiator. Offline, parked, and removed cores are never counted and
  never sent the IPI.
- A core that comes online after a round starts is not owed an ack and
  cannot hold the round's stale translations: AP bring-up loads a fresh
  CR3 before the core joins the online set, flushing any prior TLB
  state.
- **Removed-core forgiveness.** If a core is removed by the failed-core
  machinery while a round is waiting on it, the initiator stops waiting
  for that core: its outstanding ack is deducted from `acks`. This is
  safe because a removed core is parked and will never execute another
  memory access, so its TLB contents are irrelevant. This is the only
  early exit from the wait in step 5; there is no timeout-based
  completion.
- A halted (idle) core is still online: the IPI wakes it, it runs the
  handler, and it may return to idle.

## 9. Rules (invariants)

1. **A translation change is not complete until its round completes.**
   The bitmap flip, a frame release, a scanner trusting page contents,
   code assuming a remap is globally visible — all wait for the last
   ack. Everything else in this spec hangs off this rule.
2. **The bitmap flips last** — at round completion (§6 step 6), never
   at queue time.
3. **Page table first, queue second** (§5).
4. **`acks` is set in full before the first IPI is sent** (§6 step 1).
5. **One round, one initiator.** `active` under `lock` enforces it;
   everyone else only queues.
6. **Handlers are lock-free** (§7).
7. **No duplicate VA in the queue** — adds merge (§5).
8. **Shared pages are always mapped read-only** (§10). A stale TLB
   entry for a shared page can then cause a stale *read* during the
   window before its round completes, but never a stale *write* —
   writes fault on the read-only entry and re-enter through the fault
   path. No exceptions.
9. **The free decision lives outside the queue.** GC-unreachable, and
   (with sharing) mapping count == 0. The queue tracks neither
   reachability nor counts.

## 10. Future operations

The queue is a batched TLB-invalidation mechanism with a completion
proof; freeing is its first customer. The following are designed to
fit it without changing the page format or the round protocol. They
are **not** part of the current implementation scope.

- **Shared zero page with copy-on-write.** The zero page is a single
  frame mapped read-only at many VAs. It is never freed and never
  queued. A write fault on one of its VAs allocates a fresh frame,
  remaps that VA to it (writable), and queues `(VA, 0)`. The sharing
  layer keeps a per-frame mapping count; the zero page's count is
  effectively infinite.
- **General copy-on-write (dedup).** When a scanner finds two frames
  with identical contents: write-protect the duplicate's VA and queue
  `(VA, 0)`; force a round and wait — after completion the contents
  are stable, because no core can still hold a writable translation;
  compare; remap the VA onto the canonical frame (read-only, COW) and
  increment the canonical frame's mapping count; queue
  `(VA, duplicate frame)` for release. A shared frame becomes freeable
  only when its mapping count reaches 0 and the GC reports it
  unreachable (§9 rule 9).
- **Compressed pages.** Compressing a page reads its contents, stores
  the compressed form, points the VA at a not-present marker, and
  queues `(VA, frame)`. Decompression on fault allocates a frame,
  fills it, and remaps the VA; the compression round has already
  flushed the old translation, so the fault path needs nothing from
  the queue. The compressed store's bookkeeping (indexed by VA) is a
  separate layer, like the mapping count.

## 11. Non-goals

- No per-frame state in the frame allocator (no owner records, no
  "freeing" state).
- No reverse mapping, and no alias search: mappings are 1:1, and §10's
  sharing is handled by explicit remap operations, not by discovering
  aliases at free time.
- No background reaper thread, no NMI-delivered shootdowns, no
  generation counters, no timeout-based round completion.
- No change to how liveness is decided (the GC allocator) or to the
  direct map.

## 12. Counters and verification

The implementation keeps, at minimum, these counters, readable from
diagnostics: rounds executed; entries processed; IPIs sent; acks
received; forced rounds (per trigger); frames released. A release is
counted only at §6 step 6, so the counters can prove no frame was
released before its round completed.

Verification expected of an implementation:

- **Host tests** for the queue logic: add, duplicate merge, snapshot
  isolation (entries added mid-round are not in the round), compaction,
  and the full-page / active-round add behavior.
- **Multicore QEMU runs** (x86 and x64; 1, 2, and 4 cores, plus the
  SMP opt-out) in which one core frees pages whose translations other
  cores have demonstrably cached, the frames are reallocated and
  rewritten, and no stale write or read of the old contents is
  observed; a targeted core holds interrupts off briefly during a
  round and the round still completes correctly once it responds.
- **Counter proof** in the same runs: frames-released never advances
  ahead of rounds-completed coverage — every released frame belonged
  to a round whose ack count reached 0.
