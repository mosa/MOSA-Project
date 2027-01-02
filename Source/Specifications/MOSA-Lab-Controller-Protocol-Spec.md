# Lab Controller — Command & Response Protocol Specification

The complete client-facing protocol of `Mosa.Tool.Lab`, defined in full. This document is normative for the wire protocol;
`MOSA-Lab-Controller-Implementation-Spec.md` §7 states the framing rules and
this document enumerates every command, every response, and every
feedback event. The Lab is implemented against this
specification (Plan 99); this document remains the normative
contract for the wire protocol.

---

## 1. Conventions

### 1.1 Lines and encoding

- UTF-8, LF-terminated lines. Maximum line length 8192 bytes.
- A parser is always in one of two states: reading lines, or inside a
  counted data block (§6).
- Command names and keys are lowercase ASCII, case-sensitive. Values
  are case-sensitive.
- Outside a data block, a command line may carry a **comment**: a
  `#` preceded by whitespace (or at the start of the line) begins a
  comment that runs to the end of the line, and the lab ignores it —
  `run device=optiplex-790 image=mosa.bin  # first boot`. A line
  holding only a comment is an empty line. Two exceptions: a `#`
  inside a double-quoted value is data (§1.2), and the
  verbatim-tail commands (`send`, `boot-options`, `qmp`) take their
  tail as-is — no comment is recognized inside a tail.

### 1.2 Values and quoting

- Parameters are `key=value` pairs unless a command defines positional
  parameters.
- A value containing spaces (or empty) is double-quoted:
  `name="Bench 790"`. Inside quotes, `\"` and `\\` are escapes.
- Durations are seconds, integer or decimal (`timeout=90`,
  `timeout=41.5`). Sizes are bytes unless suffixed (`memory=2048M` in
  device config only, per the implementation spec §11.1).

### 1.3 Selectors

Where a command takes a device target, the target is one of:

- a device **name** (`optiplex-790`),
- a device **MAC** (`18-03-73-4b-8e-1f`, hyphens, lowercase).

**A target names exactly the devices the client lists**: there is no `all` and there are no groups. A lab may
hold more devices than a job wants — the bench lab has machines a
unit test must never touch — so no command ever acts on a device
the client did not name. Most commands name one device; `run` and
`stage` also accept an **explicit list** (§2.4). Concurrency comes
from `run` being asynchronous (§2.2), never from implicit
membership.

The exceptions, each deliberate: `unregister`'s category form
(§3.5); `device=all` on `power … off` and `on-disconnect`
(§5.4, §5.12) — a bench-wide timed power-off is exactly what those
forms exist for; and the power-switch bulk forms — `switch=all`
on `power` (§5.4), `device=all` on the mapping-clearing `config`,
and `unregister power-switch all` (§3.7) — which act on switch
definitions and mappings, never on devices themselves. No other
command accepts `all`.

### 1.4 Line classes (lab → client)

| Prefix | Class | Meaning |
| --- | --- | --- |
| `OK …` / `ERR …` | Final response | Exactly one per command; ends the command. |
| `# …` | Reply data | Synchronous data lines answering a query command; zero or more, always before that command's final response. |
| `* …` | Feedback | Asynchronous events (§7). May arrive at any time, including between a command and its final response — except inside a data block. |
| `--- data …` / `--- end data` | Data block | Counted binary/hex payload (§6). |

Client → lab lines are commands only. There is no client-side feedback
class.

### 1.5 The greeting

On connect, before any command, the lab sends one feedback line:

```
* lab ready tool=Mosa.Tool.Lab version=<v> instance=<id> home="<path>" port=<n>
```

`instance` is the lab instance ID (the same marker embedded in QEMU
`-name` for reconciliation). A client must tolerate other `*` lines
arriving before its first command (e.g. reconciliation findings at
startup are lab-log/console only, but run events from another client's
owned work are never sent — §7 routing).

---

## 2. Response grammar

### 2.1 Final responses

```
OK [<key=value> …] [<free text>]
ERR <code> <message>
```

- `OK` carries structured detail as key=value pairs first; free text,
  if any, follows and is for humans only (parsers stop at the first
  token that is not key=value).
- `ERR` always carries a code from §8 and a human-readable message.
- A command line that cannot be parsed at all returns
  `ERR bad-command <what was wrong>`; the connection stays open.

### 2.2 Asynchronous commands

`run` (and only `run`) is asynchronous:

1. Immediate final response acknowledging acceptance:
   `OK device=<name> run=<id> started` — one per target device.
2. Feedback for the run's stages and serial milestones (§7).
3. A **terminal response** when the run ends:

```
OK device=<name> run=<id> result=PASS duration=<s> serial-bytes=<n>
ERR device=<name> run=<id> result=FAIL stage=<stage> detail="<…>"
ERR device=<name> run=<id> result=TIMEOUT stage=<stage> detail="<…>"
ERR device=<name> run=<id> result=ABORTED stage=<stage>
ERR device=<name> run=<id> result=ERROR stage=<stage> detail="<…>"
```

`result=PASS` is an `OK`; every other result is an `ERR` whose code is
`run-failed` (the detail is in the structured fields). The terminal
response is sent to the client that issued the `run`, even if it has
since sent other commands. If that client has disconnected, the
terminal response is written to the run record only.

### 2.3 Runs and IDs

- Run IDs are integers, unique per lab instance, increasing from 1.
- A run belongs to exactly one device and one client (its owner).
- Every feedback line about a run carries `run=<id>`.

### 2.4 Explicit lists (`run` and `stage` only)

`run` and `stage` accept a parenthesized, comma-separated list of
selectors as their target value:

```
run device=(1,2,3,4) image=D:\build\unittests.img checks=D:\build\checks.txt timeout=120
```

- The list is a *value* of `device=` — the named-override rule
  (§2.5) is unchanged, and there is still no positional target. A
  list cannot be *selected* as a session target; it is per-command
  only.
- Each listed device gets its own run, started in list order (run
  IDs assigned in that order), proceeding concurrently. The command
  answers with one issuance line per device —
  `OK device=<name> run=<id> started`, or `ERR device=<name> code=<…>`
  for a device that cannot start (busy, absent, platform-mismatch) —
  and each run then lives its own life: own lease, token, verdict,
  and terminal response. Partial success is normal and visible; a
  device listed twice fails its second start `device-busy`, because
  its first run from the same command is already active.
- No other command takes a list. The target set of every operation
  remains exactly what the client wrote — a list is explicit in a
  way `all` and groups never were: it cannot grow because someone
  registered another device.

### 2.5 Session target

A client **selects a target once**, and commands on that connection
then know their target by context:

```
select [<selector> | none]
```

- `select <selector>` sets this connection's session target (a name,
  or a MAC — one device; a list cannot be selected, §2.4). Response:
  `OK selected=<selector-as-given>`.
- `select` alone reports it: `# selected=<selector>`, or
  `# selected=none`.
- `select none` clears it.
- **In every command grammar in this document, the target is
  optional** — omitted, the command applies to the session target.
  A command with no target available either way fails
  `ERR no-target`.
- **An explicit override is always named: `device=<selector>`** —
  the one and only key. It is accepted
  by every target-taking command, anywhere among its `key=value`
  arguments, and the override applies **for that command only** —
  the selection itself does not move. (The connect client's `t`
  shorthand, §11.2, is client-side typing relief only: it *sends*
  `select`; there is no `t=` on the wire.) **There are no
  positional targets in any grammar.** That is deliberate: a bare
  token in a command is always that command's own word (an action, a
  subcommand), never a device — so `power on` can only mean the
  action, and a device actually *named* `off` is reached
  unambiguously: select it (`select off`, then `power off`), or
  override by name (`power device=off off`). Device names that collide
  with command words are legal for the same reason: a name only ever
  appears as a *value* (`device=`, `name=`), never
  in a grammar slot.
- The selection is **per connection**: it is session state on the
  lab, held for that connection only, invisible to other clients,
  and gone when the connection closes. Scripts select once at the
  top; the connect client's `t` (§11.2) is simply shorthand that
  sends this command, so a human's selection and a script's follow
  exactly the same rule.
- **Selection never leases**: the selection is a pointer only. It
  takes no lease, holds none, and is always available — a device
  owned by another session (§5 preamble) can be selected, read,
  followed, and streamed like any other; only mutating commands
  against it fail `device-busy`. A monitoring session therefore
  observes freely without ever owning a device.

---

## 3. Configuration commands

### 3.1 `register`

```
register device mac=<mac> name=<name> [kind=physical|virtual-qemu]
         [platform=x86|x64|arm32|arm64|riscv64] [generation=…] … [-override|if-missing=true]
```

Creates the device folder and `device.txt`. Any `device.txt` key
(implementation spec §6.2, §11.1) may be given at registration.
`template=<name>[,<name> …]` may also be given: it is an operation
key, not a `device.txt` key — the named templates (implementation
spec §6.5) are expanded in order under the command's explicit keys
before validation, and a missing template returns
`ERR unknown-template <name>`.

- `OK device=<name> mac=<mac> registered`
- `ERR already-registered` — the MAC is already registered (use
  `config` to change it).
- **`mac=` may be omitted for `kind=virtual-qemu`**: the lab assigns a MAC from the QEMU `52:54:00` block,
  unused by any registered device, and returns it in the `OK` —
  throwaway test devices need no invented MAC bookkeeping. A
  physical device's real MAC is always required.

To recreate a device in a repeatable script, use `-override` with an
explicit `mac=`:

```
register device name=qemu-x86 mac=52-54-00-aa-00-01 kind=virtual-qemu platform=x86 -override
```

If no device has that MAC, Lab creates the device. If it is registered,
Lab validates the new registration, deletes the old device folder, and
registers a new device using the supplied settings. **This permanently
deletes the old configuration, filed image, staged instance, and run
history.** Runtime state, including boot options, is also discarded.
The response is `OK device=<name> mac=<mac> registered` in either case.
In either case the registering session owns the device from that
moment (§5 preamble).

Replacement requires ownership and is refused with `ERR device-busy`
if another session owns the device, a run is active, or QEMU is running.
A name already belonging to a different device returns
`ERR already-registered`. After replacement, sessions that selected the
old device must select the new one. `-override` is an operation flag,
not a `device.txt` key, and cannot be combined with `if-missing=true`.

To keep an existing matching device and its data instead, use
`if-missing=true`:

```
register device name=qemu-x86 mac=52-54-00-aa-00-01 kind=virtual-qemu platform=x86 if-missing=true
```

This form requires explicit `name`, `mac`, `kind`, and `platform`, and
accepts no other device keys; use `config` afterward for additional
settings. If no device matches, it creates one and replies `registered`.
If the MAC, name, kind, and platform match an existing device, the
registering session owns the device (a session that already owned
it keeps it) and replies
`OK device=<name> mac=<mac> existing` without changing the device.
A conflicting name or MAC, or a different or invalid identity, returns
`ERR already-registered`; a device owned by another session returns
`ERR device-busy`. `if-missing` is an operation flag, not a
`device.txt` key. Without `-override`, omitting it or setting it to
`false` retains ordinary registration behavior.

### 3.2 `config`

```
config [device=<sel>] <key>=<value> [<key>=<value> …]
```

Sets device metadata; rewrites `device.txt`. `template=` (§3.1) is
accepted here too, merging the named templates under the command's
explicit keys. Requires ownership if the device
has an active run (§5.1); otherwise the usual mutating-command
rules apply (§5 preamble).

- `OK device=<name> updated keys=<k1,k2>`
- `ERR unknown-key <key>` — a key not in the device schema.
- `ERR bad-value key=<k> value="<v>"` — value fails the key's format.

The same application is available as its own command:

```
template [device=<sel>] <name>[,<name> …]
```

Applies the named templates to the target device — the session's
selection by default — exactly as `config` with only a `template=`
key: the templates merge in list order (a later template wins a
conflict) into the device's existing configuration, overwriting
the keys they set, and the merged result is rewritten to
`device.txt`. Lease and error rules are `config`'s, including
`ERR unknown-template <name>`.

- `OK device=<name> updated keys=<k1,k2>`

### 3.3 `show`

```
show [device=<device>]
```

- One `#` line per metadata key; then, when the device has an image
  filed, its summary lines — `# device=<name> image=<filename>`
  (the filed image's full filename, extension included),
  `# device=<name> image-size=<bytes>`, `# device=<name> image-forms=<image|loose|image,loose>`,
  and `# device=<name> image-build=<id>` when the manifest carries a
  build identifier; and `# device=<name> power-stage=<starting|on|stopping>`
  and `# device=<name> power-since=<iso-time>` while a power
  episode is live (§5.4); and `# device=<name> options=<string>` when boot
  options are set (§5.1.1); and `# device=<name> on-disconnect=<shutdown|keep>`
  (§5.12) and `# device=<name> off-in=<seconds>` when a timed
  power-off is armed (§5.4); and `# device=<name> activity=<word>`
  and `# device=<name> activity-description="<text>"` when an
  activity is set on the device (§5.13) — then:
- `OK device=<name> keys=<n>`
- This is also where image information lives in the protocol: there are no `list images` / `show image`
  commands — they were store-era browsing for a library that no
  longer exists. A device has at most one image; `show` reports it,
  and the full manifest is the `manifest.txt` file in the device's
  `image/` folder, readable directly on the lab host.

```
# device=optiplex-790 mac=18-03-73-4b-8e-1f
# device=optiplex-790 kind=physical
# device=optiplex-790 power=wol+plug
…
OK device=optiplex-790 keys=9
```

### 3.4 `list devices`

```
list devices [state=any|free|leased|running|absent]
```

- One `#` line per device:
  `# device=<name> mac=<mac> kind=<k> state=<free|leased|running|absent|disabled> image=<filename>|none [run=<id>] [power-stage=<starting|on|stopping>] [power-since=<iso-time>] [activity=<word>]`
- `OK devices=<n>`

`image=` is the filed image's full filename, extension included
(e.g. `nova-x64-Default.img`), or `none`. `power-stage` and
`power-since` (§5.4) appear together while a power episode is
live — stage `starting`, `on`, or `stopping` — and are absent
when the device is off.

### 3.5 `unregister`, `enable`, `disable`

```
unregister [device=<device>]  -> OK device=<name> unregistered
enable [device=<device>]      -> OK device=<name> enabled=true
disable [device=<device>]     -> OK device=<name> enabled=false
```

`unregister` on a device owned by another session, or running:
`ERR device-busy …`. The owning session may unregister its own
idle device.

`unregister` also takes a category, unregistering every device in
it:

```
unregister all|virtual|qemu|physical
```

- `virtual` — every virtual device, of any virtual kind; `qemu` —
  only `virtual-qemu` devices; `physical` — only physical devices;
  `all` — every device.
- A device owned by another session, or running, is **ignored** —
  not unregistered, not reported, and never forced; the command
  unregisters the rest.
- One `#` line per device unregistered,
  `# device=<name> unregistered`, then the summary:
  `OK unregistered=<n>`
`unregister` removes the device folder — including the device's
filed image (§4) and its run records, which live in the folder too.
There is no separate run archive; unregistering a device ends its
history with it.

### 3.6 `config lab` / `show lab`

Lab-level configuration (the home's `lab.txt`, key=value like
`device.txt`). Currently defined keys: `keep-runs` (retention,
implementation spec §4.3; default 1).

```
config lab keep-runs=<n>   -> OK lab updated keys=keep-runs
show lab                   -> # lab keep-runs=1 … / OK lab keys=<n>
```

Here `lab` is a bare word naming the lab itself — the one place a
bare word follows `config`. A device actually named `lab` is
configured the named way, like everything else: `config device=lab …`.

### 3.7 Power switches

A power switch is defined by command and stored in the lab home
(implementation spec §6.3) — the only source of switch
definitions; the Windows registry plays no part.

```
register power-switch name=<name> kind=<kind> [fields…] [-override|if-missing=true]
config power-switch name=<name> <key>=<value> …
show power-switch name=<name>
list power-switches
unregister power-switch name=<name>
```

`kind=` is one of the switch kinds (implementation spec §6.3):
`ha-webhook`, `shelly-gen1`, `shelly-gen2`, `generic-webhook`,
`tasmota`. The fields are the ones the kind uses: `address=`
(ha-webhook, shelly-gen1, shelly-gen2, tasmota), `token-on=` /
`token-off=` (ha-webhook), `relay=` (shelly-gen1, shelly-gen2,
tasmota; optional, default the family's first channel),
`url-on=` / `url-off=` (generic-webhook), and `payload-name=`
(ha-webhook — the name the webhook payload carries; default the
switch's own name).

`register power-switch` creates the switch (`kind=` required).
Registering a name that already exists is not an error: the new
definition replaces the stored one, and the reply is the same
`OK` (`-override` is accepted, with no effect, for symmetry with
device `register`; `if-missing=true` instead keeps the existing
definition). Replacement never touches mappings — if the new
definition's kind disagrees with a mapped device's `power=`, the
§6.3 agreement check fails that device's power operations until
one side is corrected. `config power-switch` updates fields on an
existing switch — `kind=` included — and the whole definition is
re-validated. Replies follow the family pattern:
`OK power-switch=<name> registered` / `updated` / `removed`.
`show power-switch` returns the definition as `#` lines, with the
token fields reported as `token-on=set|unset` — token values are
never read back. `list power-switches` returns one `#` line per
switch with its kind and how many devices map to it.
`unregister power-switch` removes the definition and, with it,
every mapping to it: each mapped device's `power-device=` key is
dropped — one `# device=<name> power-device=none` line per
device unmapped, before the `OK` — and an unmapped device falls
back to its device.txt plug keys (implementation spec §6.3).
(Replacing a definition by re-registering is not an unregister:
the mappings survive it.) `unregister power-switch all` does
the same for every defined switch: one `# switch=<name>
removed` line per switch, plus the unmapping lines, then
`OK switches=<n>`. A defined switch is operated
directly — outside any device's scope — with the switch form of
`power` (§5.4).

**Mapping.** A device maps to a switch through its own
`power-device=` key, set at `register` or by `config` like any
device key — there is no separate mapping command.
`config device=<name> power-device=none` removes the mapping
(the key is dropped from device.txt); at `register`,
`power-device=none` is the same as omitting it. An unmapped
device whose `power=` names a plug method is governed by the
device.txt fallback keys (implementation spec §6.3). Every
mapping clears at once with `config device=all
power-device=none` — the only `device=all` form `config`
accepts: one `# device=<name> power-device=none` line per device
that had a mapping, then `OK devices=<n>`. Which devices
a switch feeds is derived by scanning the devices'
`power-device=` values, never stored, and that derived set is
what the shared-switch lock applies to (implementation spec
§6.3); `power-shared=` is not declared for a device whose switch
is defined.

### 3.8 `clone`

```
clone [device=<device>] name=<new-name> [mac=<mac>]
```

Creates a new device that is a copy of an existing one — the
caller's answer to registering the same configuration twice. The
source is the named device, or the session's selection. The clone
is a fresh registration in its own right:

- **Configuration**: the clone's `device.txt` is the source's,
  key for key — kind, platform, power mapping, serial and QEMU
  settings, `enabled=` state, all of it — except the identity
  keys: `name=` is the given new name, and `mac=` is the given
  MAC or, when none is given, one the lab assigns under §6.1 of
  the implementation spec (a `virtual-qemu` source; any other
  kind without `mac=` is refused the way `register` refuses a
  MAC-less registration of that kind).
- **A virtual clone gets a new MAC**: cloning a virtual device
  never carries the source's MAC over. With no `mac=` given, the
  lab assigns a fresh one from the QEMU `52:54:00` block, unused
  by any registered device — each clone of the same source gets a
  different MAC. An explicit `mac=` names the clone's MAC
  instead; the source's own MAC as the value is a collision and
  returns `ERR already-registered`, like any taken MAC.
- **Filed image**: the source's `image/` folder is copied whole —
  the clone is filed with the same image or kernel as the source.
- **Nothing instance-bound crosses**: no staged instance, no run
  history, no boot options, no runtime state. The clone has
  never run.
- **No lease**: cloning creates no lease and claims no
  ownership — the clone starts unowned, and the cloning session's
  first mutating command on it claims it like any unowned device
  (§5 preamble). (This is the one registration-shaped act that
  does not claim; `register` does.) The source is only read:
  cloning needs no ownership of it and is allowed while it
  runs — the filed image, not the running instance, is what
  copies.

- `OK device=<name> mac=<mac> cloned-from=<source>`
- `ERR already-registered` — the new name (or MAC) already
  belongs to a device.

---

## 4. Image commands

Images belong to devices (implementation spec §13.1): each device's
own folder (`<home>/<mac>/`) holds its one current image. There is
no image library.

### 4.1 `file`

Files an image, or composes an image from a kernel, into a **device's**
folder by path.

```
file image=<path> [manifest=<path>] [device=<device>]
file kernel=<path> [device=<device>]
-> OK device=<name> image=<osname>-<platform>-<profile> size=<bytes>
```

- `file kernel=` takes a bare compiler-produced kernel from the lab's
  filesystem and files the package the Composer creates from it
  (implementation spec §13.6): the package is what the device keeps,
  and the image is created from it at stage time. The kernel can have
  any filename. The response names the filed package's identity, and
  sizes the package.
- Specify exactly one of `image=` and `kernel=`. `kernel=` cannot be
  combined with `manifest=` and does not support `@upload`; use a
  local or shared path. The `Lab` and `LabClient` client surface exposes
  the same local-path operation as `FileKernel(device, kernelPath)`.
- For compatibility, `file image=` still recognizes a bare file named
  `mosa.bin` without an adjacent manifest and files it as a kernel,
  as with `file kernel=`.
- For `file image=`, the lab copies the image from `<path>` (on the
  lab's filesystem), reads the manifest (the one given, or the manifest
  beside the image), and files it as the device's current image
  (implementation spec §13.1). The source file is not modified or
  deleted.
- Filing **replaces** the device's previous image; the replaced
  binary is deleted (its identity — name and build, from the
  manifest — survives in the run records). Filing a package
  likewise **overwrites** the device's stored package whole:
  packages never merge, and nothing marks a package as an
  update — the next package replaces the previous one.
- Filing while the device has an active run is refused:
  `ERR device-busy device=<name> run=<id>`.
- `stage` and `run` (§5.1/§5.2) accept the same external path in
  their `image=` value: the lab files it to the device first, then
  stages/runs — one command from build output to boot. The value
  may name a package, a disk image, or a kernel: the lab works the
  form out from the file (implementation spec §13.6). With no
  `image=` value, they use the device's current filed artifact.
- **A path is always a path on the lab's filesystem.** The lab
  never reaches across the network for one; a path that does not
  exist there is a plain command error.

**Upload form (v2).** A remote client with no
shared filesystem pushes the bytes instead of naming a path: the
value **`@upload[-<compression>]`** announces that data blocks (§6)
follow the command. The suffix names the compression of the payload:
`@upload` is uncompressed, `@upload-gzip` is gzip — **gzip is the
one compression the lab supports**, chosen because it is built into
the runtime and disk images compress well; the suffix exists so a
second type *could* be named, not because one is planned. Any other
suffix is `ERR unsupported`.

```
file image=@upload-gzip name=nova.img
--- data kind=image bytes=81264640 name=nova.img
<bytes>
--- end data
-> OK device=<name> image=<osname>-<platform>-<profile> size=536870912
```

(`size=` in the response is the filed, decompressed size; the block's
`bytes=` is the transferred, compressed count.)

- **Uploads are two-phase.** After the command line, the lab answers
  `# ready` (proceed) or an immediate `ERR` (bad suffix, device busy,
  …) *before* any block is sent — a client never streams an image
  into a refused upload. Only then do the blocks follow, and the
  final `OK`/`ERR` closes the command.
- The lab streams the block to a temporary file (never buffering an
  image in memory), counts bytes as they land, decompresses into the
  filing temp, and files only when the block completes: **filing is
  atomic — a connection that dies mid-block leaves the previous
  image untouched** and the partial temp is deleted.
- A **loose set** uploads as a sequence: one `kind=manifest` block
  (the manifest bytes), then one `kind=file` block per payload file,
  each header carrying `name=<relative path>`. What lands is exactly
  what a local filing produces (implementation spec §13.1).
- The same form works for every path argument: `manifest=@upload`
  beside a local image, and `checks=@upload` on `stage`/`run` —
  one rule, implemented once. (Compression is a property of the
  upload as announced in the command, never of an individual block.)
- The connect client may hide all of this: given a path that exists
  on the *client's* machine while connected to a non-local lab, it
  performs the upload form itself. That is client convenience; the
  protocol rule stays as stated above.

A device whose image should go away entirely is `unregister`ed
(§3.5) — there is no separate "forget image" command: filing replaces, `unregister` removes the device and
its image together, and deleting the contents of a device's
`image/` folder by hand on the lab host is equally final, since the
home is human-managed and the lab re-reads it.

---

### 4.2 `get image` — image retrieval (v2)

```
get image [device=<sel>]
-> --- data kind=manifest … (the filed manifest.txt)
-> --- data kind=image name=<artifact> …        (disk form)
   or kind=file blocks                           (loose form)
-> OK device=<name> image=<identity> size=<total bytes sent>
```

The filed image leaves the lab in the same shape it was filed:
the manifest block first, then the artifact, then — for a loose
set — one `file` block per payload, named by its
image-root-relative path (the artifact's own name, or
`files/<path>`). A client that writes the blocks out under
those names has exactly a filing source again. With no image
filed: `ERR unknown-image`.

### 4.3 `package` — create a package from the image

```
package [device=<device>]
-> OK device=<name> package=<filename> size=<bytes>
```

Creates a zip **image package** from the device's current image
— for a device holding an image package already, from the image
inside it — and stores it in the device's folder, under the
image's name with a `.zip` extension. The package holds the image
and a `package-specification.txt` read back from it: the partition
pairs from the image's partition table, `kernel=` from the first
partition's root, and `platform=` from that kernel's ELF header
(implementation spec §13.6). The specification is descriptive only —
no build record is recoverable from a bare image. The filed
image itself is unchanged. With no image filed:
`ERR unknown-image`.


## 5. Execution commands

**Leases are ownership**: there are no `lease` /
`release` commands. A device is owned by at most one session, and
its lease is that ownership. A session comes to own a device by
**registering** it (§3.1), or by issuing a **mutating command** on
a device no session owns — activation. Cloning (§3.8) is the
exception: it creates its device unowned and claims nothing. Ownership lasts for the
session's whole connection: there is no inactivity lapse and no
renewal, and it ends only when the session disconnects, the owner
unregisters the device, or the lab stops (implementation spec
§15.2). Observation never owns: selecting (§2.5), reading,
`follow` (§5.8), and serial streaming (§5.9) claim nothing, on any
device. A mutating command on a device owned by **another**
session fails `ERR device-busy` — that is the only lease error a
client ever sees. A run holds its own lease, independent of its
session's ownership, until the run completes plus its grace
period (§5.1).

### 5.1 `stage`

```
stage [device=<sel>|(<sel>,<sel>,…)] [image=<path>] [checks=<path>]
```

Prepares the device for a run without powering it: builds the serve
root / staged image copy and the lab's `limine.conf` (implementation
spec §13). Acquires the device lease. The checks file, if given, is
validated now (malformed → error before anything is staged).
`image=`, when given, is an external path — it is filed to the
device first (§4.1), replacing its current image. Without it, the
device's current filed image is used (`ERR unknown-image` if none).

- `OK device=<name> staged image=<osname>-<platform>-<profile>`
- `ERR unknown-image`, `ERR bad-checks detail="<line>: <problem>"`

### 5.1.1 `boot-options`

```
boot-options [device=<sel>] <options string...>
```

Sets the device's boot parameters for its lab boots. Everything after
the `device=` pair is the options string, taken verbatim (the same
free-form tail shape as `qmp` and `send`); the lab never parses it.

The value is runtime state on the device, not device configuration:
nothing is written to `device.txt`, and it does not survive the lab
instance. The last set wins, and the command with no options string
clears it. It is read when a run stages, so it can be set or changed
any time before `run`. A mutating command: the usual target resolution
and lease rules apply.

- `OK device=<name> options="<the string as set>"` — `"` and `\` inside
  the string are escaped (§1.2).
- `show` reports the current value as an `options=` line (§3.3).

### 5.2 `run`

```
run [device=<sel>|(<sel>,<sel>,…)] [image=<path>] [checks=<path>] [timeout=<s>]
    [serial=milestones|hex|text]
```

Stages (if not already staged for this image) and executes the full
pipeline. Asynchronous (§2.2). Acquires the lease for the run's
duration. `serial=` sets this client's streaming mode for the run.

- Immediate: `OK device=<name> run=<id> started` (per target).
- Terminal: per §2.2.
- `ERR device-busy …` — leased by another session.
- `ERR absent device=<name>` — enabled but not present (§5.4 sweep).

### 5.3 `abort`

```
abort run=<id>  |  abort [device=<device>]
```

Stops a run at its current stage; power-down is still attempted;
the run's terminal response reports `result=ABORTED`. Aborting a run
owned by another client requires that client's session to have
ended; while the owner is connected, only the owner aborts it.

- `OK device=<name> run=<id> aborting`
- `ERR unknown-run run=<id>`

### 5.4 `power`

```
power [device=<sel>] on|off|cycle|status
power [device=<sel>|all] off [<seconds>|none]
power switch=<name|all> on|off|cycle|status
```

Direct power control via the device's configured method
(implementation spec §6.3), independent of runs. `cycle` = off, wait
for the method's settle time, on. Subject to the shared-switch lock:
`ERR power-busy device=<other>` when the switch serves another active
device.

**Power stages.** The lab tracks every device's power as a stage —
`off`, `starting`, `on`, `stopping` — and reports it everywhere
power is reported (`power status`, `show`, `list devices`,
`status`). A power-on the lab accepts moves the device to
`starting` **at acceptance**, before the method has finished its
work, and to `on` only when the method confirms: the QEMU child is
up and its QMP answers, a switch reports on, or the method's own
confirmation for the rest. A power-off passes through `stopping`
the same way. If confirmation fails, the stage returns to `off`
and the failure is reported in the completion event (§7) and to
the commanding client. Alongside the stage the lab records
`power-since`: the instant the current power-on was accepted,
kept while the stage is `starting`, `on`, or `stopping`, and
cleared when `off` is reached — clients derive the elapsed
power-on time from it; the lab does not report durations. The
stage is the lab's *driven* state, never a probe of the machine:
it says what the lab has done and what has confirmed, and a
device the lab has not driven since startup reports `off`.

**Switch-direct form.** `power switch=<name> …` operates a power
switch itself (§3.7), outside any device's scope: no device is
selected, no ownership is required, and the shared-switch lock does not
apply — the command is the operator's override, and it lands even
while a mapped device is running (that device's power is simply
cut or restored under it; the lab does not abort its run or
reconcile its state, and the device's own `power status` re-syncs
at its next power operation). This is also the only way to operate
a switch no device maps to. `cycle` is composed by the lab as for
devices (off, the kind's settle time, on). Replies:
`OK switch=<name> power=on|off`; for status, one
`# switch=<name> power=<on|off|unknown>` line then `OK` — the
state the lab last drove the switch to, `unknown` until it first
does (a switch that can report its own state, such as a Shelly,
reports that instead). An undefined name returns
`ERR unknown-switch`. With `switch=all` the operation applies to
every defined switch, in name order: one `# switch=<name>
power=<on|off|unknown>` line per switch, then `OK switches=<n>`;
a switch whose operation fails reports its line as
`# switch=<name> error=<code>` and does not stop the rest.

- `OK device=<name> power=on|off`
- `power status`:
  `# device=<name> power=<on|off|starting|stopping|unknown> source=<method>`
  then `OK devices=<n>`. `unknown` is a first-class answer — the lab
  never infers power state from network presence.

**Timed off.** `power off <seconds>` does not cut power now: it
arms a per-device countdown, and when the countdown expires the lab
performs the off — a run in progress is aborted first (§5.3), then
power is cut. The countdown is the service's, not the session's: it
survives the arming client disconnecting. The rules:

- Sending `power off <seconds>` again re-arms: the countdown
  restarts from that command. Last set wins.
- `power off none` disarms a pending countdown; power is not cut.
  No countdown armed is the default state.
- A bare `power off` cuts power immediately and clears any armed
  countdown.
- Arming replies `OK device=<name> off-in=<seconds>`; disarming
  replies `OK device=<name> off-in=none`. With `device=all`, one
  `# device=<name> off-in=<seconds|none>` line per device, then
  `OK devices=<n>`.
- `power status` reports an armed countdown in its `#` line as
  `off-in=<seconds>` (seconds remaining).
- The off remains subject to the shared-switch lock at the moment
  it fires; if the lock blocks it, the countdown lapses and the
  lab logs the skip.
- The countdown is runtime state: never persisted, and lab
  shutdown clears it (teardown powers devices down anyway).
- A device can also arm the countdown itself: at every
  lab-initiated power-on it is armed from the device's
  `power-off-after=` profile setting (implementation spec §6.2) —
  a number of seconds, `none` for no automatic countdown, and
  600 when the profile does not set it. A manual `power off`
  command overrides the armed value for that boot only.

For example, a Nova GUI built for the compiler's default `Modern` CPU
target can be filed and started on an x86 QEMU device with:

```
register device name=qemu-x86 mac=52-54-00-aa-00-01 kind=virtual-qemu platform=x86 -override
select 52-54-00-aa-00-01
config qemu-display=sdl qemu-memory=512M qemu-smp=1 qemu-cpu=Haswell,-pcid,-tsc-deadline,-hle,-invpcid,-rtm,-lm qemu-extra="-device virtio-vga -parallel none"
boot-options ui=gui virtio-dma=identity windowsdisplay=virtio wallpaper=mosa
file kernel="X:\Lab\mosa.bin"
power on
```

The `-override` registration deletes the existing device's image and
run history; use `if-missing=true` instead to retain a matching device.
The QEMU CPU must support the features targeted by the compiler;
its default CPU need not do so. `windowsdisplay=virtio` also requires
an attached VirtIO GPU. `power on` starts the VM without a run verdict
or run timeout; it stays running unless the guest or QEMU exits, the
VM is stopped, or the lab shuts down. A script that immediately issues
the lab `shutdown` command will stop it. Use `power off` to stop the
selected VM or `shutdown` to stop the lab.

### 5.5 `wake`

```
wake [device=<sel>]
```

The gentle way to bring a device up: a Wake-on-LAN magic packet
(sent three times) to the device's MAC — no power is switched.
Requires `wol=true` in the device's registration (implementation
spec §6.2). For a QEMU device, `wake` starts the VM if it is stopped
(the same effect as `power on`). Devices with neither WoL nor a VM
behind them answer `ERR unsupported`.

- `OK device=<name> wake=sent`
- Wake asserts nothing about the resulting state — it is a request
  to the device's firmware. `power status` is how you find
  out whether it worked.

### 5.6 `reboot` / `shutdown` — guest requests

```
reboot [device=<sel>] [timeout=<seconds>]
shutdown [device=<sel>] [timeout=<seconds>]
```

Cooperative requests to a **living guest** — the
less harsh alternative to `power cycle` when the guest has not
crashed. Delivery, by device:

- A guest with an active connect-back (§5.2's channel) receives the
  request on that stream; acting on it is the OS's part.
- A QEMU device: `shutdown` → QMP `system_powerdown` (the ACPI
  power button — the guest decides); `reboot` → QMP `system_reset`
  (the reset an OS reboot ends in anyway; no power is cut).
- A physical device with no connect-back has no way to be asked:
  `ERR unsupported` — use `reset` or `power cycle`.

The command waits (default `timeout=30`) for evidence the guest
complied — for `shutdown`: power reports off, the QEMU process
exits, or the connect-back drops and stays down; for `reboot`: the
guest goes away and returns (token re-presented, or fresh boot
activity on serial). Then:

- `OK device=<name> rebooted|shutdown`
- `ERR guest-unresponsive device=<name>` — the guest did not comply
  in time. **The lab never escalates on its own**: no automatic
  power cycle follows. Going harsh is the commander's decision.

During a run owned by this client: `reboot` is allowed and the run
continues (the serial capture may gap; the gap is noted in the run
record). `shutdown` ends the run: its terminal response is
`ERR device=<name> run=<id> result=ERROR stage=<stage> detail=guest-shutdown`.

### 5.7 `reset`

```
reset [device=<sel>]
```

Equivalent to `power cycle` for physical devices and QMP
`system_reset` for QEMU devices that are running (a stopped QEMU
device is started instead).

- `OK device=<name> reset`

### 5.8 `follow` / `unfollow`

```
follow [device=<device>]  |  unfollow [device=<device>]
```

Subscribes this client to a device's feedback (§7) without owning a
run on it — the one sanctioned way to watch another run's device; the
*events* are the device's, and no information about the owning client
is included. `follow` does not require or grant ownership.

- `OK device=<name> following=true|false`

### 5.9 `serial`

```
serial [device=<device>] mode=milestones|hex|text
```

Sets this client's streaming mode for the device (implementation spec
§7.4). Default `milestones`. Affects only the channel; capture to file
is always raw. In `hex` and `text` modes alike, streamed serial
crosses the channel **only** as `kind=serial` data blocks (§6.2)
whose headers carry `device=` and `run=` — never as bare lines, so
five devices streaming at once stay attributable, and guest output
that happens to look like a protocol line can never be mistaken for
one.

- `OK device=<name> serial-mode=<mode>`

### 5.10 `send`

```
send [device=<device>] <text>
```

Writes to the device's serial input (physical/TTL/TCP-bridge devices;
for `udp` devices, queued until the OS connects back, then delivered).
Text escapes: `\n`, `\r`, `\t`, `\\`, `\xNN`. A mutating command:
on an unowned device it claims ownership (§5 preamble); on a device
owned by another session it fails `device-busy`.

- `OK device=<name> sent bytes=<n>`
- `ERR no-serial device=<name>` — the device has no serial channel.

---

### 5.11 `qmp` — QEMU monitor passthrough (v1)

```
qmp [device=<sel>] <monitor command…>
```

Forwards the text as-is as a human-monitor command over the lab's
QMP connection to a running QEMU device and returns the monitor's
reply as `#` lines. This is the interactive-debugging surface
(spec §11.5): registers, memory examination, stop/cont. The lab
does not parse the command or the reply. A device that is not a
running QEMU device → `ERR unsupported`.

The second debug connection, QEMU's **GDB stub**, is not a
command: when a device is configured with `qemu-gdb` (spec
§11.1), QEMU is launched with the stub listening and `show`
reports its endpoint as `gdb=tcp://<host>:<port>`; a debugger
connects to it directly. The lab coordinates the connectivity —
launch and endpoint — and carries none of the GDB traffic.

### 5.12 `on-disconnect`

```
on-disconnect [device=<sel>|all] shutdown|keep
```

Sets what the lab does with a device when the client session
holding it disconnects. Per-device runtime state — never persisted —
with default `keep`. Setting it is a mutating command (lease rules
apply, §15.2 of the implementation spec).

- `keep`: nothing happens. This is the standing behavior: the
  session's leases drop, and a run in progress continues under its
  own lease.
- `shutdown`: when the session holding the device disconnects, the
  lab shuts the device down: a run in progress is aborted, the
  guest is asked to shut down (§5.6's delivery, with its timeout),
  and a guest that does not comply is powered off by its power
  method — the teardown sequence of implementation spec §4.2,
  applied to one device. A QEMU device's process is simply ended.
  A disconnect by a session that does not hold the device has no
  effect on it.

- `OK device=<name> on-disconnect=shutdown|keep`
- With `device=all`: one `# device=<name> on-disconnect=<policy>`
  line per device, then `OK devices=<n>`.

### 5.13 `activity`

```
activity [device=<sel>] status=<word> [description="<text>"]
activity [device=<sel>] clear
```

Sets the device's **current activity**: a caller-provided account
of what the work on this device *is* — a status word and a short
description — so that other clients watching the lab (above all
the interactive console, which displays it under the device) can
see what a busy device is busy *doing*, not just that it is busy.

- `status=<word>` is a single token (letters, digits, `-`),
  given and displayed as written: `Debugging`, `Testing`, and
  `Building` are the well-known values; the set is open — the
  protocol does not enumerate it, and a client must display a
  word it does not know as-is. The description is free text
  (`description="Narrowing down why SchedulerInit crashed here"`),
  quoted per §1.2, and may be omitted.
- **Per-device runtime state, owned by the setting session.** It
  is never persisted (not a `device.txt` key) and is not part of
  any run record. Setting or clearing it is a mutating command:
  lease rules apply (§15.2 of the implementation spec), so only
  the session holding the device can set its activity; another
  session's attempt fails `device-busy`.
- **Updatable at any time.** The holding session may issue
  `activity` again whenever its focus changes; the new values
  replace the old wholesale. A caller doing extended work is
  expected to update the description as the work narrows, not
  set it once at the start.
- **Lifetime.** The activity clears automatically when the
  holding session disconnects, and on lab
  teardown. It does *not* clear when a run completes — a
  debugging session spans many runs, and the activity describes
  the session's work, not one run. `activity … clear` clears it
  explicitly; clearing an unset activity is not an error.
- **Published on purpose.** Unlike a run's internals (§9.1's
  `owner=other` rule), the activity is meant to be seen: it is
  reported to every client in `show` (§3.3), `list devices`
  (§3.4), and `status` (§9.1), and every set/clear raises a
  feedback event (§7) delivered to the owner and to `follow`
  subscribers of the device.
- The target is the explicit `device=` or the session target
  (§2.5); with neither, `ERR no-target`. A malformed status word
  is `ERR bad-value`.

- Set: `OK device=<name> activity=<word>`
- Clear: `OK device=<name> activity=none`

## 6. Data blocks

### 6.1 Grammar

```
--- data <key=value>… bytes=<n>
<exactly n payload bytes>
<one newline byte>
--- end data
```

Payload is opaque; receivers sync on `bytes`, never on content.
Exactly one newline byte separates the payload from the end
marker, whatever the payload's last byte is — the payload's own
trailing newline, when it has one, is part of the counted bytes,
never the separator. A trailer mismatch or early EOF is
`ERR bad-block` and closes the connection (framing is never
guessed). *(The separator rule was pinned down during the v2
build: an earlier sender wrote the newline only when the payload
lacked one, which made the boundary depend on content.)*

### 6.2 Block kinds (lab → client)

| kind | Produced by | Payload |
| --- | --- | --- |
| `serial` | live streaming in `hex` or `text` mode | hex text (`format=hex`) or escaped text (`format=text`); header carries `device=`, `run=` |
| `log` | `log` command (§9.4) | raw bytes of the run's `serial.log`, `format=binary` |
| `manifest` | `get image` (§4.2) | the filed image's `manifest.txt` bytes |
| `image` | `get image` (§4.2) | a disk-image artifact; header carries `name=<filename>` |
| `file` | `get image` (§4.2) | one file of a loose set; header carries `name=<image-root-relative path>` (the artifact's own name, or `files/<path>` for payload) |

### 6.3 Block kinds (client → lab)

Client → lab blocks appear **only** where a command announced them
with an `@upload[-<compression>]` value (§4.1) and the lab answered
`# ready` — never unsolicited.

| kind | Status | Payload |
| --- | --- | --- |
| `image` | **v2** | one disk-image artifact; header carries `name=<filename>`; integrity is the counted framing — no hash (the lab computes none) |
| `manifest` | **v2** | the manifest bytes; always the first block of an image upload |
| `file` | **v2** | one file of a loose set (or of a build manifest's payload); header carries `name=<source-root-relative path>` — the artifact under its own name, payload under `files/<path>` |
| `checks` | **v2** | a checks file's bytes, for `checks=@upload` on `stage`/`run` |

An image upload's block sequence is: one `manifest` block, then
what the manifest announces — one `image` block (disk form), the
artifact and payload `file` blocks (loose form), or the payload
`file` blocks named by a build manifest (build form, §13.3 of
the spec). Names are relative paths under the upload's assembly
root; a name that escapes it is refused.

---

## 7. Feedback events (`*` lines)

Feedback goes to the run/device **owner**; `follow` subscribers receive
device events for devices they follow; unowned events go to the lab
log only. Event catalogue (all lines carry the fields shown; `run=`
appears on every run-scoped event):

| Event | Line |
| --- | --- |
| Run stage change | `* device=<name> run=<id> stage=<stage>` |
| PXE request seen | `* device=<name> run=<id> pxe-request mac=<mac> arch=<a>` |
| File served | `* device=<name> run=<id> tftp-served file=<name> bytes=<n>` |
| Serial milestone | `* device=<name> run=<id> serial-milestone text="<matched check text>"` |
| Check failed early | `* device=<name> run=<id> check-failed text="<forbidden text>"` |
| Power action | `* device=<name> power=<starting|on|stopping|off> method=<m> [run=<id>] [error=<code>]` |
| Activity set | `* device=<name> activity status=<word> description="<text>"` (description omitted when unset) |
| Activity cleared | `* device=<name> activity=cleared` |
| Device changed | `* device=<name> device-changed change=<registered\|unregistered\|enabled\|disabled\|config>` |
| Lease granted | `* device=<name> lease=granted` (to the holder) |
| Device absent | `* device=<name> absent reason="<…>"` |
| Connect-back bound | `* device=<name> run=<id> talkback=bound transport=<tcp|udp>` |
| Unknown token | *(lab log only — never sent to a client)* |
| Child exited | `* device=<name> child-exited code=<n> [run=<id>]` |
| Reconciliation | *(console + lab log only)* `* lab reconcile orphan=<desc> action=<shutdown|ignored> reason="<…>"` |

The **device-changed** event is the one lab-wide event: it goes to
**every connected session**, owner and follower alike — it is not
follow-gated, because a client cannot follow a device that does not
exist yet, or one that has just ceased to. It is emitted when the
registry itself changes: a `register` that creates a device
(including the creation path of `if-missing=true` and an `-override`
replacement, both reported as `registered`), a `config` that writes
a device (`config`), an `enable` or `disable`, and an `unregister`
— the bulk form emitting one event per device actually
unregistered. A `register if-missing=true` that finds the device
already present emits nothing; nothing changed. The event is a
nudge, not a state transfer: it carries no device state beyond the
name and the kind of change, and a client that tracks the device
set answers it by re-reading `status` and `list devices` (§9.1,
§3.4), following devices it has not seen and dropping devices that
are gone.

The **power action** event fires twice per transition (§5.4):
`starting` (or `stopping`) at acceptance, then `on` (or `off`) at
confirmation — so a watching client sees a start the moment it
begins, not when it lands. A confirmation that fails completes the
pair with `power=off` and `error=<code>` instead of `power=on`.

Serial streaming in `hex`/`text` modes is delivered as data blocks
(§6), not feedback lines.

**A crash is reported, never repaired**. When a
child process (a QEMU device) exits unexpectedly, the lab sends the
`child-exited` event to the device's owner — during a run, the run
also ends `ERR … detail=child-exited`; outside a run, the event is
the whole report. The device is left off and commandable, and **the
lab never restarts it on its own**: whether to restart it (resend
`run`, or `power on`) or do something else is the client's decision,
made with the serial log and run record in hand.

---

## 8. Error codes

| Code | Meaning |
| --- | --- |
| `bad-command` | Unparseable line, unknown command, or missing required parameter. |
| `bad-value` | A parameter value fails its format (MAC, duration, enum…). |
| `unknown-device` | Selector matches no registered device. |
| `unknown-switch` | `power switch=` or a power-switch command naming no defined switch. |
| `unknown-image` | The device has no image filed (and none was given to file). |
| `unknown-run` | Run ID not known (or already finished and forgotten by this session). |
| `unknown-key` | `config` key not in the device schema. |
| `unknown-template` | `register`/`config` naming a template file that does not exist. |
| `already-registered` | A `register` or `clone` whose MAC or name already belongs to a device. |
| `device-busy` | Device is owned by another live session. Message includes `run=<id>` when a run is active. |
| `power-busy` | The device's (shared) power switch serves another active device. |
| `absent` | Device enabled but not present (no PXE/serial/power response). |
| `not-staged` | Operation needs a staged device (e.g. `run` re-entry rules, `send` before boot where applicable). |
| `bad-checks` | Checks file malformed or empty. Detail names the line and problem. |
| `bad-block` | Data-block framing violation; connection is closed after this error. |
| `unsupported` | Known command/kind not supported in this version (e.g. image push in v1), or the device has no such capability (e.g. `wake` without WoL). |
| `platform-mismatch` | The image's platform is not runnable on the device (implementation spec §13.4). |
| `no-target` | A command needing a device target got none — no explicit target and no session target set (§2.5). |
| `guest-unresponsive` | A guest `reboot`/`shutdown` request (§5.6) was not complied with within the timeout. The lab does not escalate. |
| `no-serial` | Device has no serial channel for `send`/streaming. |
| `run-failed` | Terminal run response wrapper (§2.2); the structured fields carry the verdict. |
| `internal` | Lab-side error; message carries a short detail, full trace in the lab log. The lab process survives. |

---

## 9. Lab commands

### 9.1 `status`

```
status
```

`#` lines: lab line first, then one per device, then one per active
run.

```
# lab instance=<id> home="<path>" port=<n> uptime=<s> devices=<n> runs=<n>
# device=<name> state=<…> [power=<on|off|starting|stopping>] [power-since=<iso-time>] [run=<id>] [activity=<word>] [activity-description="<text>"]
# device=<name> run=<id> stage=<stage> started=<iso-time> owner=<this|other>
OK
```

(`owner=other` is the only information ever given about another
client's run — with one deliberate exception: a device's activity
(§5.13) is published to every client, because announcing what
the work is *for* is its entire purpose.)

The `power` field reports the device's tracked power stage
(§5.4) — `starting` and `stopping` included — with `power-since`
beside it while an episode is live. It is the stage the lab last
drove and saw confirmed; it does not query physical power
hardware.

### 9.2 `list runs`

```
list runs [device=<name>] [owner=any]
```

Default: this client's runs (active and finished this session).
`owner=any`: every client's runs, with `owner=` as in `status`.
(For the few forms that accept `all`, see §1.3.)

- `# device=<name> run=<id> state=<active|done> [result=<…>] stage=<stage>`
- `OK runs=<n>`

### 9.3 `show run`

```
show run [device=<sel>] [run=<id>]
```

The run record (implementation spec §10.5) as `#` lines, then `OK`.
**The client does not need to have captured the run ID**: without
`run=`, the target device's active run is meant, or its most recent
retained run if none is active — runs live under the device's folder,
so the device is the natural key and the ID is only needed to reach
an older retained run. Another client's finished run may be shown
(records are results, not session state); its live serial stream
may not.

### 9.4 `log`

```
log [device=<sel>] [run=<id>]
```

Returns the serial log of the target device's run — the active run,
or the most recent retained run, or the specific `run=<id>` when
given (same defaulting as `show run`, §9.3) — as one `kind=log` data
block (§6.2), then `OK device=<name> run=<id> bytes=<n>`. Works
during the run (contents so far) and after it. In the connect client,
bare `log` in the connect client relies on the session target —
retrieving the log of what you just ran is one word.

### 9.5 `help`

```
help [<command>]
```

Server-side help, for manual (telnet/client) users and for clients
that want to discover the surface at runtime.

- Without an argument: `#` lines, one per command —
  `# help <command> <one-line summary>` — then `OK commands=<n>`.
- With a command name: `#` lines giving its syntax and a short
  description, then `OK`.
- `ERR unknown-command <name>` for an unknown argument.

### 9.6 `version`

```
version
```

- `OK tool=Mosa.Tool.Lab version=<v> protocol=1`

### 9.8 `prune`

```
prune [dry-run]
```

Runs the retention policy (implementation spec §4.3) on demand.

- `#` lines, one per item: `# prune run=<folder> action=delete|keep`
  (runs only — device images are not pruned; a
  filed image is replaced, §4.1, not aged out. The lab's single
  `lab.log` is recreated at each startup, never pruned.)
- `OK pruned runs=<a> bytes=<n>` — with `dry-run`,
  `OK pruned runs=0 bytes=0 would-free=<n>` and the `#` lines carry
  `action=would-delete`.

### 9.7 `shutdown`

```
shutdown
```

Begins total teardown (implementation spec §4.2): active runs are
aborted (their owners receive `result=ABORTED` terminal responses),
devices powered down, children ended, ports released. There are no
`quit`/`exit` commands in the protocol: in the console client they
are client-local and close only the console (implementation spec
§15.3).

- `OK lab shutting-down` — sent to the requesting client; other
  clients receive `* lab shutting-down` before their connections
  close.

### 9.9 `cleanup`

```
cleanup
```

Removes device folders in the home that the service does not have
registered — residue from crashes, partial unregisters, or folders
copied in by hand. A registered device's folder is never touched,
whatever its state.

- `#` lines, one per removed folder:
  `# cleanup folder=<folder> action=delete`
- `OK cleaned folders=<n>`

---

## 10. Worked example (one full run)

```
* lab ready tool=Mosa.Tool.Lab version=0.1.0 instance=K7Q-3XD home="C:\LabHome" port=4100
register device mac=18-03-73-4b-8e-1f name=optiplex-790 kind=physical platform=x64 power=wol+plug serial=com5
OK device=optiplex-790 mac=18-03-73-4b-8e-1f registered
select optiplex-790
OK selected=optiplex-790
file image="D:\build\nova.img"
OK device=optiplex-790 image=nova-x64-sandybridge size=536870912
run checks="C:\tests\nova.txt" timeout=120
OK device=optiplex-790 run=1 started
* device=optiplex-790 run=1 stage=capturing
* device=optiplex-790 power=on method=wol+plug run=1
* device=optiplex-790 run=1 stage=powered
* device=optiplex-790 run=1 pxe-request mac=18-03-73-4b-8e-1f arch=0
* device=optiplex-790 run=1 tftp-served file=mosa.bin bytes=4128768
* device=optiplex-790 run=1 stage=booting
* device=optiplex-790 run=1 serial-milestone text="##PASS##"
* device=optiplex-790 run=1 stage=validating
OK device=optiplex-790 run=1 result=PASS duration=41.2 serial-bytes=18342
* device=optiplex-790 power=off method=wol+plug run=1
```

---

## 11. Manual interaction — telnet and the trivial client

The protocol is deliberately usable raw: a human can **telnet to the
port** and type the commands in §3–§9. To make that tolerable, the lab:

- accepts CRLF as well as LF line endings,
- silently strips telnet IAC negotiation sequences (bytes `0xFF …`)
  from the input stream,
- answers `help` (§9.5).

The rest of what a manual user wants — **line editing, history,
one-letter commands — is client-side**, in the trivial client: the
lab never sees an alias or a history recall. **Targeting is the one
exception**: selecting a target is a protocol
command (§2.5) holding per-connection session state in the lab, so
scripts, AI clients, and humans all select and omit targets by the
same rule — and two humans can still drive the same lab with
different targets, because the selection belongs to the connection,
not the lab.

### 11.1 The trivial client

A `connect` mode of the tool itself:

```
Mosa.Tool.Lab connect [--host <host>] [--port <n>]
```

The client needs only a port: **host defaults to localhost** (matching
the lab's binding rule) and **port defaults to 4100 — the general
lab** (implementation spec §4.1). `--port 4101` targets the isolated
automated lab if one is running. The client is a line editor and a
macro expander over one protocol connection:

- **Editing:** backspace/delete, ←/→ cursor movement, Home/End —
  standard line editing before anything is sent.
- **History:** ↑/↓ recall previous commands (to re-run as-is or edit
  first). History is the client's own, kept per user, optionally in a
  file beside the client — never in the lab's home.
- **Prompt:** shows the current target: `lab[optiplex-790]> `, or
  `lab> ` with no target set.
- **Responses** are printed as received (`OK`/`ERR`/`#`/`*`, blocks
  summarized as `[data: serial 96 bytes]` unless the mode streams
  them as text).

### 11.2 Targeting and minimal commands (client-side aliases)

`t` selects the session target (a protocol command, §2.5); the
short forms expand against the selected target before sending:

| Typed | Expands to |
| --- | --- |
| `t <target>` | sends `select <selector>` (§2.5 — the selection is lab-side session state, not a client macro) |
| `t` | sends `select` (shows the current selection) |
| `t -` | sends `select none` |
| `on` / `o` | `power on` |
| `off` / `f` | `power off` |
| `cycle` / `c` | `power cycle` |
| `wake` / `w` | `wake [device=<sel>]` |
| `reboot` / `b` | `reboot` |
| `shutdown` / `d` | `shutdown` |
| `run` / `r` | repeats the last `run` this client issued for the selected target (image, checks, timeout remembered by the client); with no remembered run, a bare `run` against the device's filed image |
| `st` | `status`, filtered by the client to the target's lines |
| `q` | *(disconnects and exits the client; the lab keeps running)* |

Rules: with no target selected, the short forms fail in the lab
with `ERR no-target` (§2.5) — the client sends them bare and lets
the one rule apply to humans and scripts alike. Anything that is not an alias is sent verbatim — the full
protocol is always one line away. Alias definitions are the client's
fixed table (this section); user-defined aliases are out of scope.

### 11.3 The interactive console

The executable's `-interactive` mode is a full-screen console
client — a live view of every registered device and its activity
(§5.13), with the serial and lab logs, driven by arrow keys and
single keys and a `/` command line. It is a client of this
protocol like any other: it introduces no protocol commands, and
everything it shows arrives over the surfaces defined here
(`status`, `list devices`, `show`, `follow`, serial modes,
feedback events). Its screen, keys, and colors are its own
concern and are specified separately
(`MOSA-Lab-Interactive-Console-Spec.md`), so that document can
change without touching this one.

## 12. Versioning

- `protocol=1` (this document). The greeting and `version` report it.
- A future incompatible protocol increments the number; a v1 client
  talking to a higher-protocol lab gets `ERR unsupported protocol`
  in response to its first command and may disconnect cleanly.
- Additive changes (new commands, new optional keys, new feedback
  events) do not increment the number; clients must ignore unknown
  `#`/`*` lines and unknown key=value pairs in `OK` lines.
