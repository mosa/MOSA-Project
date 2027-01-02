# Using the Lab — a guide for Copilot

How to use `Mosa.Tool.Lab` to run MOSA builds on devices and debug
them: powering devices up and down, staging and running images,
reading serial output and verdicts, and the debugging surfaces
(serial, QMP, GDB). The authoritative references are the two Lab
specifications — `MOSA-Lab-Controller-Protocol-Spec.md` (the command
surface) and `MOSA-Lab-Controller-Implementation-Spec.md` (the
behavior). This guide is the working summary; where it and a
specification disagree, the specification wins.

## What the lab is

One long-lived **service** owns a *home* folder, a set of registered
**devices**, and the listeners (command port, PXE/TFTP, connect-back).
**Consoles** connect to the service and drive it with the text
commands below. A device is a QEMU virtual machine
(`kind=virtual-qemu`) or a physical machine on the bench
(`kind=physical`) — the commands are the same for both, and this
guide says "device" for both. Only one service can own a home at a
time.

## Ground rules

- **Use the lab as it is.** Do not modify the compiler, the
  Launcher, the existing image builder, or the lab itself to get a
  test to run. If the lab cannot do something, say so — do not work
  around it by editing another tool.
- **Images are built by the Composer.** The lab files what it is
  given (a kernel, a package, a finished image) and composes images
  from kernels through `Mosa.Utility.Composer` only.
- **The bench is shared.** A human may be watching, and other
  clients may be connected. Check `status` before you touch a
  device, respect ownership (below), and never power off a device
  you did not start unless the task requires it.
- **A virtual PASS is not a physical PASS.** Records and verdicts
  always distinguish `kind=virtual-qemu` from `kind=physical`;
  never report one as the other.
- **Announce your activity.** When you take a device for work
  beyond a single quick run, set its activity (protocol §5.13):
  `activity status=Debugging description="<what you are doing>"`
  (or `status=Testing`). The human watches the lab in the
  interactive console, and the activity is how they know what a
  busy device is busy doing. Update the description as your focus
  narrows — it should always describe the *current* step, not
  the session's original errand. It clears by itself when you
  disconnect; clear it explicitly (`activity clear`) when you
  finish with the device but stay connected.

## Starting and stopping

```
Mosa.Tool.Lab -service [--home <folder>] [--port <n>]   the lab itself
Mosa.Tool.Lab [-console] [--host <host>] [--port <n>] [--script <file>]
Mosa.Tool.Lab -shutdown [--host <host>] [--port <n>]    one-shot stop
```

- The **general lab** defaults to port **4100** and home `~/MosaLab`.
  Starting `-service` when one is already running on that home and
  port is a no-op — it exits quietly. So: just start it; if it was
  already up, nothing changed.
- **Prefer your own isolated instance for automated work:** start a
  service on port **4101** with a temporary `--home`, drive it with
  a console, and `-shutdown` it when done. You get a clean device
  registry and never collide with the bench service's devices.
- The console is the default mode. It waits for the service to
  answer at startup. `quit` / `exit` at the console are local: they
  close your console, never the service.
- The service ends only on the `shutdown` command, Ctrl+C, or its
  parent ending — never because a client disconnected.

## Talking to the lab

Every command answers `OK …` or `ERR <code> <message>`. Lines
starting with `#` are information; lines starting with `*` are
feedback events (run stages, serial milestones); serial payloads and
logs arrive as labeled data blocks, never as bare lines. Trailing
`#` comments on a command line are ignored.

- **Targeting.** `select <name-or-mac>` sets your session's target
  once; later commands omit the target. Any command can override
  for that one call with `device=<selector>`. There are no
  positional targets. `select` alone reports the current target.
- **Ownership.** Selecting a device is only a pointer — it claims
  nothing, and neither do reading, `follow`, or watching serial.
  You own a device by registering it, or by issuing a mutating
  command against an unowned one. Ownership lasts for your
  connection — there is no lapse and no renewal — and ends when
  you disconnect, unregister the device, or the lab stops. A
  mutating command against a device another session owns fails
  `ERR device-busy` (the reply names the active run when there is
  one) — wait, or work on another device; do not try to seize it.
  A run's device belongs to the run until the run completes.
- **`help`** lists every command; `help <command>` gives its syntax.
  Use it instead of guessing.
- **`status`** is the lab at a glance: one line for the lab, one per
  device (state, active run), one per active run — including
  `owner=other` for runs that are not yours, which is all you will
  ever be told about them. A device line also carries
  `power=<stage>` and `power-since=` while a power episode is
  live — the stage the lab last drove and saw confirmed; the lab
  never queries physical power hardware for it.

## Devices

```
list devices                          what is registered
show [device=<sel>]                   one device's full configuration
register device name=<n> mac=<mac> kind=<virtual-qemu|physical> platform=<p> [settings…]
config <key>=<value> …                change the selected device's settings
clone [device=<sel>] name=<new> [mac=<mac>]   copy a registration (config + image) under a new name
unregister [device=<sel>]             remove a device (also: unregister all|virtual|qemu|physical)
enable / disable [device=<sel>]       a disabled device is skipped by sweeps and runs
```

`clone` copies the source's configuration and its image, key for
key, except identity: the new name is given, and the MAC is given
or lab-assigned — a virtual clone never inherits the source's MAC
(a fresh `52:54:00` address per clone). Nothing instance-bound
crosses: no staged instance, no run history, no runtime state. The
clone starts unowned, and cloning needs no ownership of the
source — it is allowed while the source runs.

Registering a QEMU device and booting a kernel on it manually (from
the protocol specification's own example):

```
register device name=qemu-x86 mac=52-54-00-aa-00-01 kind=virtual-qemu platform=x86 -override
select 52-54-00-aa-00-01
config qemu-display=sdl qemu-memory=512M qemu-smp=1 qemu-cpu=Haswell,-pcid,-tsc-deadline,-hle,-invpcid,-rtm,-lm qemu-extra="-device virtio-vga -parallel none"
boot-options ui=gui virtio-dma=identity windowsdisplay=virtio wallpaper=mosa
file kernel="X:\Lab\mosa.bin"
power on
```

Notes: `-override` on `register` replaces an existing device and
deletes its image and run history — use `if-missing=true` to keep a
matching device. The QEMU CPU must support the features the
compiler targeted; QEMU's default CPU need not. `power on` here
starts the device *without* a run — no verdict, no timeout — for
manual work; `power off` stops it.

## The test loop: file, stage, run, read the verdict

```
file image=<path>        file a finished disk image as the device's current image
file kernel=<path>       file a kernel (or kernel/system package); the lab stores
                         the Composer package and creates the image at stage time
stage [image=<path>] [checks=<path>]     prepare without powering
run [image=<path>] [checks=<path>] [timeout=<s>] [serial=milestones|hex|text]
```

- `run` stages first if needed, then executes. It is asynchronous:
  first `OK device=<name> run=<id> started`, then feedback, then
  exactly one terminal response:

  ```
  OK  device=<name> run=<id> result=PASS duration=<s> serial-bytes=<n>
  ERR device=<name> run=<id> result=FAIL|TIMEOUT|ABORTED|ERROR stage=<stage> detail="<…>"
  ```

- **Checks** are how a run is judged. A checks file is lines of
  `contains <text>`, `not-contains <text>`, `count == <n> <text>`,
  `count >= <n> <text>`, `regex <pattern>`, matched against the
  serial stream. Malformed checks are rejected before anything
  stages; an empty checks file is an error, never a pass. No checks
  file means the run is judged on completing its stages — say so
  when you report such a result.
- **Reading a run afterwards** (yours or a finished one):

  ```
  show run [run=<id>]     the run record; without run=, the device's active
                          or most recent retained run
  log [run=<id>]          that run's serial log, during or after the run
  list runs               this session's runs (owner=any for everyone's)
  ```

  On disk, everything is under `<home>/<mac>/runs/<timestamp>-<runid>/`:
  `run.txt` (the record), `serial.log` (raw capture, exact bytes),
  `limine.conf` (the config that run booted with), `checks.txt`,
  `result.txt`. Retention keeps the newest run by default
  (`keep-runs` in `lab.txt`, default 1) — read or copy what you
  need before the next run on that device replaces it.
- `run device=(1,2,3,4) …` runs one image on several devices at
  once — one run per device, each with its own verdict. Partial
  success is normal and reported per device.
- `abort run=<id>` stops a run at its current stage; power-down is
  still attempted and the verdict is `ABORTED`.

## Running devices in parallel

The lab runs many devices at once — that is normal operation, not
a special mode. Every device can carry its own active run
simultaneously, and **the lab manages all of them**: separate
power control, serial capture, connect-back token, checks, timed
off countdown, and verdict per device. Every feedback line and
serial block is labeled with its `device=` and `run=`, so
concurrent streams never mix.

- **One image, every platform at once.** `run device=(qemu-x86,qemu-x64,optiplex-790) image=… checks=…`
  starts one run per device, in list order, proceeding
  concurrently — one terminal response and one verdict per device.
  Partial success is normal: a device that cannot start (busy,
  absent, platform mismatch) reports its own `ERR` line and the
  others still run.
- **Separate consoles and scripts run in parallel too.** Leases
  keep clients out of each other's way, and one session can work
  several devices by naming `device=` per command.
- **Use it.** Test a change on x86, x64, and ARM in one pass
  instead of three serial ones; keep a long physical run going
  while you iterate on QEMU; run the same image on a VM and on
  hardware side by side — but report those verdicts separately,
  because a virtual PASS never satisfies a physical requirement.
- **Be a good citizen.** Parallel runs are parallel power draw and
  parallel bench noise. Check `status` first, and do not occupy
  every device for a check one device could answer.

## Power and lifecycle

```
power [device=<sel>] on|off|cycle|status
power [device=<sel>|all] off [<seconds>|none]   timed off: a service-side countdown
wake [device=<sel>]                             Wake-on-LAN (or start a stopped VM)
reboot [device=<sel>] [timeout=<s>]             ask the guest to reboot
shutdown [device=<sel>] [timeout=<s>]           ask the guest to shut down
reset [device=<sel>]                            power cycle (physical) / system_reset (QEMU)
on-disconnect [device=<sel>|all] shutdown|keep  what happens to your devices if you drop
```

- `power status` answers the device's driven stage: `on`, `off`,
  `starting`, `stopping`, or `unknown`. `starting` and `stopping`
  are real stages while a power method confirms — a device is
  `starting` from the moment the lab accepts the power-on, and
  `on` only when the method confirms (QMP answers, a switch
  reports on). `unknown` is a first-class answer; never infer
  power from network presence. `status`, `show`, and
  `list devices` carry the stage plus `power-since=` while a
  power episode is live.
- A timed off (`power off 600`) is armed on the service, survives
  your disconnect, and re-arming restarts the countdown;
  `power off none` disarms. Devices also arm it themselves at
  power-on from their `power-off-after=` profile setting (default
  600 seconds when unset) — a device you powered on may power
  itself off ten minutes later. Set `power off none` on your
  target if your work cannot tolerate that.
- `reboot` / `shutdown` are *requests to a living guest* (connect-back,
  or QMP `system_powerdown` / `system_reset` for QEMU). If the
  guest does not comply in time you get `ERR guest-unresponsive`
  and **the lab never escalates on its own** — deciding to
  `power cycle` is yours, and should be a deliberate step, not a
  reflex.
- Set `on-disconnect shutdown` for devices a script or batch job
  starts, so a crashed driver does not leave hardware running.
  The default is `keep`.

### Power switches

Physical devices are powered through named **power switches**
defined in the lab home — the only source of switch definitions;
there is no registry or other external source.

```
register power-switch name=<n> kind=<kind> [fields…]   define (or replace) a switch
config power-switch name=<n> <key>=<value> …           change a switch
show power-switch name=<n>                             one switch (tokens report set/unset, never values)
list power-switches                                    all defined switches
unregister power-switch name=<n>|all                   remove switch(es) and their mappings
power switch=<name|all> on|off|cycle|status            drive a switch directly, outside any device
```

Kinds: `ha-webhook` (address, token-on, token-off, payload-name),
`shelly-gen1` / `shelly-gen2` / `tasmota` (address, relay),
`generic-webhook` (url-on, url-off). A device maps to a switch
with its own `power-device=` key (at `register` or `config`;
`power-device=none` unmaps it). Registering an existing name
replaces the definition and returns OK — never an error — and
never touches mappings. Unregistering a switch removes its
mappings with it; the devices fall back to their device.txt plug
keys. Switch-direct `power` needs no device and no ownership: it
lands even while a mapped device is running.

## Debugging

### Serial — the primary surface

```
follow [device=<sel>]                    watch a device's feedback without owning a run
serial [device=<sel>] mode=milestones|hex|text   how serial streams to you
send [device=<sel>] <text>               type into the guest (\n \r \t \\ \xNN escapes)
```

- `milestones` (the default) streams only the lines the lab's
  milestone matcher picks out; `text` and `hex` stream everything,
  as labeled blocks. Capture to the run's `serial.log` is always
  raw and complete regardless of your streaming mode — when in
  doubt, `log` after the run has the whole story.
- `follow` is the sanctioned way to watch a device another client
  is running: you get its events, never its owner's details, and
  you own nothing by watching.
- For a manual session (no run): `power on` the device, `follow`
  it, and `send` to interact. There is no capture file outside
  runs — if you need the transcript kept, use `run`.

### QMP passthrough — inspecting a live or hung guest

```
qmp [device=<sel>] <monitor command…>
```

The text is forwarded as-is over the lab's QMP connection to a
running QEMU device and the monitor's reply comes back as `#`
lines; the lab parses neither side. This is the surface for a hung
guest: `qmp info registers`, `qmp x /32i $pc` (examine memory as
instructions), `qmp stop` to freeze the guest, `qmp cont` to resume
it. A device that is not a running QEMU device answers
`ERR unsupported`.

### GDB stub

A device configured with `qemu-gdb` (a device setting; `auto` takes
a lab-assigned port) launches QEMU with its GDB stub listening.
`show` reports the endpoint as `gdb=tcp://<host>:<port>`. The lab
launches the stub and publishes the endpoint only — it carries none
of the GDB traffic: connect gdb (or Mosa.Tool.Debugger) directly to
the endpoint. Typical flow: register/config the device with
`qemu-gdb=auto`, `power on` (or `run`), read the endpoint from
`show`, attach the debugger, and use QMP `stop`/`cont` alongside
if the guest needs freezing outside the debugger.

## Scripting

- A console handed `--script <file>` runs the file and exits with
  the batch verdict as its exit code: **0** every requested run
  passed, **1** any run failed validation, **2** script or
  connection errors. CI reads the exit code and the run records —
  never lab internals.
- Scripts use the same commands as the console, plus script-only
  facilities: `template` (device-config templates from the home's
  library), variables and globals (`@name`), and `delay`.
  Scripts select their target once at the top.
- A `lab.script` in the home auto-runs at service startup (unless
  `--no-autorun`) — it exists to establish defaults, not to run
  tests.
- The service's own exit code is only about the service: 0 on a
  commanded or signalled shutdown, 2 for lab-level errors.

## Troubleshooting

| Symptom | Meaning and move |
| --- | --- |
| `ERR device-busy` | Another session owns the device. `status` shows its run; wait, `follow` it, or use another device. |
| `ERR unknown-image` | Nothing filed for the device. `file` an image or kernel first, or pass `image=` to `stage`/`run`. |
| `ERR absent` | The device is enabled but not present (the power sweep did not find it). Check the bench/power before retrying. |
| `platform-mismatch` | The image's platform cannot run on this device (checked before staging; it is a refusal, not a run). Pick a matching device. |
| `ERR power-busy` | The device's power switch is shared and serves another active device. Wait for that device to finish. |
| `ERR guest-unresponsive` | A `reboot`/`shutdown` request was ignored. The lab will not escalate — decide yourself whether `reset` or `power cycle` is warranted. |
| `ERR no-serial` | The device has no serial channel configured; `send` cannot work. Check its registration. |
| `ERR unsupported` | That operation does not exist for this device kind (e.g. `qmp` on physical hardware, `wake` with no WoL and no VM). |
| Console will not connect | No service is answering on that port. Start one (`-service`), or check you have the right `--port` — 4100 general, 4101 isolated. |
| A run's evidence is gone | Retention keeps the newest run per device by default. Raise `keep-runs` (`config lab`) before a long session if you need history. |

## Quick reference

```
status | list devices | show | register | config | clone | unregister | enable | disable
file image= | file kernel= | package | stage | run | abort
power on|off|cycle|status | power switch= | register/config/show/list/unregister power-switch
wake | reboot | shutdown (guest) | reset
select | follow | unfollow | serial mode= | send | qmp | boot-options | activity
on-disconnect | show run | list runs | log | prune | cleanup | version | help
shutdown (the lab itself, §9.7 of the protocol specification)
```
