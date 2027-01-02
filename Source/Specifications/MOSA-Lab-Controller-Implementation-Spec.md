# Lab Controller — Implementation Specification

Status: implementation specification derived from the design discussion in
`lab-controller-design.md`. Version references
(v1/v2) are to the lab controller's own versions as defined in §2.

**Form: the lab ships as a MOSA repo tool —
`Mosa.Tool.Lab`.** §21 defines the repo form; where §21 and the earlier
sections differ, §21 governs.

---

## 1. Purpose

The Lab Controller ("the lab") is a process that, for the duration of one
job or session, owns a set of test devices (physical machines and QEMU
virtual machines), boots MOSA images on them, captures and validates
their serial output, and returns verdicts and logs to its callers. It is
the runtime half of the pipeline:

```
compiler+linker → builder → LAB → results ──backedge──► caller
```

The lab creates no part of the artifact under test. It creates staging
(serve roots, staged images, its instance of `limine.conf`) and results
(logs, verdicts, run records).

## 2. Scope

### 2.1 Version 1 (required)

- Single lab process, spun up per job/session, torn down at the end (§4.2).
- Command channel over one TCP connection per client (§7, §8).
- Device registration and configuration by commands or by script
  (§6, §17).
- Physical x86/x64 devices booted via PXE (Limine, proxyDHCP + TFTP) and
  powered via configured power methods (§6.3).
- QEMU virtual devices, disk-booted and PXE-booted (§11).
- Serial capture from RS-232, TTL, serial-over-TCP, and UDP pseudo-serial
  (§12), with validation against checks files (§10.4).
- In-place update of `limine.conf` inside a staged copy of a disk image
  (§13.2).
- Per-run token, lab IP, and lab port passed to the OS via `limine.conf`
  `cmdline:`; OS connect-back presenting the token (§14).
- Client isolation, device ownership (§15).
- Process supervision and crash reconciliation (§16).

### 2.2 Version 2 (designed, not required for v1)

- Manifest-driven image composition: the lab creates the specific image
  from a build manifest (text) via the image-builder side job (§13.3).
  In v2 the lab may lay out the image's file system itself and drop in
  additional files.
- Image push over the command connection (§7.5, protocol §4.1): a
  file argument may be `@upload[-<compression>]` instead of a lab-side
  path; gzip is the one supported compression.

### 2.3 Non-goals

- Compiling MOSA or building OS artifacts. The lab has **no build
  command**; building is always the caller's job (§14 of the design doc).
- Internet-facing operation. The design target is a trusted LAN; the
  command port binds local-only by default (§4.4).
- Replacing the builder's non-lab image creation (USB media etc.).

## 3. Terminology

- **Lab** — one controller process instance, identified by its
  (home folder, command port) pair.
- **Home** — the folder the lab manages (§5.2); may be persistent or
  ephemeral.
- **Device** — a registered test target, physical or virtual.
- **Client** — a process connected to the command port (human console,
  script, CI driver, AI agent, a future Launcher UI).
- **Run** — one execution of the pipeline on one device with one image.
- **Stage** (verb) — preparing a device + image for a run (serve root,
  staged image, generated `limine.conf`).
- **Lease** — a connection's ownership of a device: claimed by registering it or by first mutating use, held for the connection's lifetime (§15).
- **Token** — the per-run identification value (§14.2).
- **Checks file** — the serial-validation grammar already used by the
  MOSA Launcher (contains / not-contains / count / regex).
- **Manifest** — (v2) the build text file describing an image's files (§13.3).

## 4. Process model

### 4.1 Two modes: service and console

One executable, two modes:

```
lab -service [--home <folder>] [--port <tcp-port>] [--no-autorun]
             [--power-registry]
lab [-console] [--host <host>] [--port <tcp-port>] [--script <file>]
lab -interactive [--host <host>] [--port <tcp-port>]
lab -shutdown [--host <host>] [--port <tcp-port>]
```

- **`-service` is the lab itself**: a long-lived service that owns
  the home, the devices, and the listeners. It is meant to be
  always running. Starting it when an instance already holds the
  home and port is a **no-op** — the second start sees the live
  instance (the port is already being listened to) and exits
  quietly, changing nothing.
- **`-console` is the client**, and the default when no mode is
  given. It connects to the service and is how work is driven —
  interactively, or by a script it is handed (§15.3).
- **`-interactive` is the full-screen console client** (§15.5):
  a live view of every registered device, its status and its
  caller-set activity (protocol §5.13), and the serial and lab
  logs, driven from the keyboard. It is a client only — it never
  starts or stops the service — and it is specified in its own
  document (`MOSA-Lab-Interactive-Console-Spec.md`), which is
  expected to change more often than this one.
- **`-shutdown` is a one-shot control**: it connects to the
  service if one is running, issues the `shutdown` command, and
  exits. If no service answers, it does nothing and exits — it
  makes a single immediate connection attempt, with none of the
  console's startup wait (§15.3). It exits 0 either way: like
  `-service`'s no-op start, stopping is idempotent.
- `--home` and `--port` are the service's entire identity. There
  is no settings file and no MosaSettings (§21.2).
- **Default ports:** the **general lab** — the persistent bench
  service — defaults to port **4100** and a fixed per-user home
  (`~/MosaLab` unless `--home` says otherwise). It is long-lived
  and *leaves its mess behind*: run records, logs, and images
  accumulate in its home until the retention policy (§4.3) says
  otherwise. **Isolated automated runs** use their own service on
  port **4101** with an ephemeral temp home, driven by a console;
  the driving job deletes the temp home at the end. Explicit
  `--home`/`--port` always override the defaults, and two services
  that must coexist beyond these two conventions are given
  distinct ports explicitly.
- **The service does not run devices on its own.** Apart from the
  home's setup script at startup (§17.2) — which exists to
  establish defaults — nothing boots, powers, or runs until a
  client asks.
- Service startup sequence, in order:
  1. Open/create the home folder structure (§5.2).
  2. **Reconcile orphans** from any previous lab on this home (§16.3).
  3. Emit the embedded PXE statics into `<home>/pxe/` if absent or
     version-mismatched (§11.3).
  4. Bind the command port (local-only, §4.4) and the device-facing
     services (proxyDHCP UDP 67, TFTP UDP 69, BINL UDP 4011,
     connect-back listeners, §14.3).
  5. If a setup script is present in the home, auto-run it (§17.2),
     unless `--no-autorun`.
  6. Report readiness and accept client connections.

### 4.2 Lifetime and teardown

- The service runs until: the `shutdown` command (protocol §9.7),
  SIGINT/Ctrl+C, or its parent job ending. A client disconnecting —
  including a console whose script has finished — never ends the
  service.
- **Teardown is total on every exit path** (finally-style): all runs
  stopped, all devices shut down (below), all ports released, all
  leases dropped, run records flushed to the home.
- **Device shutdown at teardown:** the lab attempts an orderly stop
  of every running device. A physical device is asked to shut down
  as a guest first — the guest request (protocol §5.6), with its
  acknowledgment, within the timeout; a device that cannot be asked
  or does not comply is powered off by its power method (§6.3). A
  QEMU device's process is simply ended (§16.2).
- The service's exit code reports only its own fate: 0 on a commanded
  or signalled shutdown, 2 for lab-level errors (startup failure,
  teardown incomplete). Run verdicts ride the console that drove
  them (§15.3) and live in the run records regardless.

### 4.3 Retention — auto-prune

The general lab's home is pruned automatically; nothing else about
teardown (§4.2) changes. Isolated automated runs are exempt (their
home is deleted whole by the driving job).

- **Runs:** per device, keep the newest **N** run folders under
  that device's `runs/` folder; older ones are deleted. **N defaults to 1** (`keep-runs`
  in `<home>/lab.txt`; settable via `config lab`, protocol §3.6).
  Pruning runs after each run completes and at startup. The count is
  by recency regardless of result — with N=1, a passing run replaces
  the record of an earlier failure on that device; that is the chosen
  trade.
- **Images:** a device's `image/` holds exactly one current image;
  filing a replacement deletes the replaced binary at filing time
  (its identity — name and build, from the manifest — survives in the run records). There is no store to
  prune. `instance/` copies are runtime state, deleted at teardown.
- **Lab log:** a single `lab.log` at the home root, recreated at
  each startup — there are no per-instance logs to retain or prune.
- **`prune` command** (protocol §9.8): runs the same policy on demand;
  `prune dry-run` reports what would be deleted without deleting.
  Auto-prune events are written to the lab log — pruning is automatic,
  never silent.

### 4.4 Binding

- Command port: **local-only (loopback) by default**. A non-loopback
  bind is accepted only when explicitly requested at startup
  (`--bind <address>`); it is never a stored default.
- Device-facing services bind the lab LAN interface(s) by nature:
  proxyDHCP/TFTP serve the lab network, and the OS connect-back arrives
  from devices on that network.
- No authentication on the command channel in v1 (loopback + trusted
  LAN scope). The token is identification, not a credential (§14.2).

## 5. Home folder

### 5.1 Persistence

- Persistent home (bench): state written by the lab (device folders,
  device images, run records) survives restarts; a later lab on the same
  home resumes from it after reconciliation.
- Ephemeral home (CI/local one-shot): a temp folder; the surrounding job
  destroys it. The lab's behavior is identical in both cases.

### 5.2 Layout

```
<home>/
  lab.script                  (optional; auto-run at startup, §17.2)
  pxe/                        (emitted statics + shared serve material)
    limine-bios-pxe.bin
    BOOTX64.EFI
    BOOTAA64.EFI
  lab.txt                     (lab-level config, key=value — §4.3)
  templates/                  (device-config templates, §6.5; seeded
                               with the standard library at startup
                               unless --no-template-library)
  <mac>[-<name>]/             (one folder per registered device, at
                               the home root — no devices/ level; the
                               folder name is the MAC, lowercase hex
                               with dashes, optionally followed by
                               "-<name>": 18-03-73-4b-8e-1f-optiplex-790/)
    device.txt                (key=value metadata, §6.2)
    image/                    (the device's current image, §13.1:
                               original artifact + manifest.txt +
                               files/ — the manifest's payload, loose
                               form; absent for pure disk images)
    instance/                 (the working copy the lab boots, §13.2)
    runs/
      <yyyymmdd-hhmmss>-<runid>/
        run.txt               (run record, §10.5)
        serial.log            (raw serial capture, exact bytes)
        limine.conf           (the config instance used for this run)
        checks.txt            (the checks file used, if any)
        result.txt            (verdict + validation detail)
  instance.txt                (runtime record of the live instance —
                               §16.3; instance + child table; doubles
                               as the home lock; deleted at clean
                               teardown)
  lab.log                     (the lab's own log, at the home root
                               — §19; recreated at each startup)
```

The tree holds three kinds of state, with different rules: **configuration** (`lab.script`,
`lab.txt`, the `<mac>/` folders) — human-legible, survives everything;
**evidence** (the root `lab.log`, and each device's
`image/` and `runs/`) —
append-only, pruned by policy (§4.3); **runtime state**
(`instance.txt`, `pxe/`, and each device's `instance/`) — the live
lab's scratch, safe to delete wholesale and never part of "copying
a lab".

- `pxe/` content is lab-generated and disposable.
- A device's `image/` content is pristine: never modified in place
  (§13.1). The lab boots only the `instance/` copy.
- Images are filed **per device, only by command**: the `file` command
  (protocol §4.1), or a `stage`/`run` naming an external path, copies
  the image into that device's `image/` folder — synchronously, with
  the result returned to the commander. There is no watched folder
  and no cross-device image library; the same build on three devices
  is three filings.

## 6. Devices

### 6.1 Registration

A device exists when the lab knows its identity and how to reach it.
Registration sources, all equivalent in effect: `register` commands
(§8) or a script (§17). A device is keyed by
its MAC address (physical and QEMU-assigned alike); the folder name
at the home root is the MAC in lowercase hex with dashes, optionally
followed by `-<name>`: `18-03-73-4b-8e-1f` for a
MAC-only registration, `18-03-73-4b-8e-1f-optiplex-790` once the
device has a name. A folder in the home whose name *begins with* a
MAC address (the first 17 characters, then end-of-name or `-`) is a
device folder; nothing else lives at the root except the named
entries above.

- **Lab-assigned MACs for virtual devices**: a
  `virtual-qemu` device may be registered without a MAC; the lab
  assigns one from the QEMU `52:54:00` block, unused by any
  registered device, records it in `device.txt`, and returns it in
  the registration response. Ephemeral unit-test devices — registered
  by a generated script into a throwaway home — need no MAC
  bookkeeping of their own. Physical devices always register with
  their real MAC.
- **Lookup by MAC is a scan:** the MAC alone is the expected input
  (a PXE request, a connect-back), so the lab finds the device by
  scanning the root folders for the 17-character MAC prefix — a
  handful of folders, no index file.
- **The suffix is derived, not authoritative:** `device.txt`'s
  `name=` is the device's name; the folder suffix reflects it. When
  a name is set or changed, the lab renames the folder to match —
  when the device is idle (a rename during an active run waits for
  the run to end; the run's paths never move under it). A folder
  suffix that disagrees with `device.txt` is corrected the same way
  at the next idle moment, and the correction is logged.
- **Cloning (protocol §3.8):** `clone` creates the new device's
  folder the way `register` does, writes a `device.txt` copied
  from the source's with `name=` and `mac=` replaced, and copies
  the source's `image/` folder. `instance/` and `runs/` are not
  created — the clone starts with no staged instance and no
  history. The copy is a snapshot: later changes to the source do
  not reach the clone. A virtual clone's MAC is new: with no
  `mac=` given it is assigned from the QEMU `52:54:00` block by
  the MAC-assignment rule above, so repeated clones of one source
  all differ; the source's MAC is never inherited.

### 6.2 Device metadata (`device.txt`, key=value text)

```
name=optiplex-780
mac=84-2b-2b-ad-30-b0
kind=physical            ; physical | virtual-qemu
platform=x64                 ; the device's capability ceiling:
                         ; x86 | x64 | arm32 | arm64 | riscv64 (§13.4)
generation=base          ; base | sandybridge | modern (compiler gen)
enabled=true
power=wol+plug           ; see 6.3
power-device=power-1-ha
power-shared=true
power-off-after=600      ; auto timed power-off at boot:
                         ; seconds | none; default 600 if absent
wol=true                 ; bare Wake-on-LAN available (protocol `wake`)
serial=com5              ; com<n> | tcp:<host>:<port> | udp | none
serial-kind=rs232        ; rs232 | ttl | udp
```

Unknown keys are ignored (forward compatibility).

- **`power-off-after=`** — the device's automatic timed power-off.
  At every lab-initiated power-on — a run start, a `power on`, or
  the on-phase of a cycle or reset — the lab arms the timed
  power-off (protocol §5.4) with this value: a number of seconds,
  or `none` for no automatic countdown. **When the key is absent,
  the default is 600 (10 minutes).** A manual `power off
  [<seconds>|none]` command overrides the armed countdown for that
  boot only (last set wins); the profile value is unchanged and
  applies again at the next boot. The client updates the setting
  with `config power-off-after=<seconds>|none`, like any other
  profile key; the change takes effect at the next power-on.

The `register` command's optional operation flags are not stored in
this file (protocol §3.1):

- `if-missing=true` creates a device when absent or reuses a matching
  name, MAC, kind, and platform without changing its metadata;
  conflicting identities are refused. Apply additional settings with
  `config`.
- `-override` requires an explicit MAC. It creates a device when absent
  or deletes and recreates the device registered to that MAC. The old
  device folder, including its image, staged instance, and run history,
  and its runtime state are lost. Replacement requires ownership of
  the device, is refused during an active run or while QEMU is running, and rejects
  a name belonging to a different device. The removal is logged, and
  sessions selecting the removed device must select the new one.
  `-override` cannot be combined with `if-missing=true`.

**Ownership while the lab runs:** the
file stays human-editable at all times. The lab **re-reads a device's
file when its modification time changes**, so a hand edit takes
effect without a restart (an edit that fails to parse is logged and
the previous values kept — a bad edit never deregisters a device).
The lab's own writes (configuration changes via commands) are
**atomic** — write to a temp file, then rename — so a hand edit never
meets a half-written file. A change to a device with an active run
applies to the *next* run; the running one keeps the values it
started with.

**Example — the bench OptiPlex 790** (format approved,
2026-12-28):

```
# 18-03-73-4b-8e-1f-optiplex-790/device.txt
name=optiplex-790
mac=18-03-73-4b-8e-1f
kind=physical
platform=x64
generation=sandybridge
enabled=true
power=wol+plug
power-device=power-1-ha
power-shared=false
wol=true
serial=com3
serial-kind=rs232
```

**Example — a QEMU device:**

```
# 52-54-00-aa-10-01-qemu-bench-1/device.txt
name=qemu-bench-1
mac=52-54-00-aa-10-01
kind=virtual-qemu
platform=x64
generation=modern
enabled=true
qemu-exe=C:\Program Files\qemu\qemu-system-x86_64.exe
qemu-machine=q35
qemu-cpu=Haswell
qemu-smp=4
qemu-memory=2048
qemu-nic=e1000e
qemu-firmware=bios
```

### 6.3 Power methods

The `power` value names a method; the lab implements these drivers:

| Method | On | Off | Notes |
| --- | --- | --- | --- |
| `ha-webhook` | POST the constructed on-hook URL | POST the constructed off-hook URL | The lab constructs each URL from the switch's definition: `http://<address>:8123/api/webhook/<token-on>` / `<token-off>`. Separate hooks per direction, no cycle hook: the lab composes a cycle itself (off, wait, on). The payload carries only the switch name. `power-device` names the switch. |
| `shelly-gen1` | GET `http://<address>/relay/<relay>?turn=on` | GET `http://<address>/relay/<relay>?turn=off` | First-generation Shelly HTTP API. Only the address (and optionally the relay channel, default 0) is stored; the lab constructs the URL. State and watts are read back from the device itself. |
| `shelly-gen2` | RPC `Switch.Set` with `on=true` | RPC `Switch.Set` with `on=false` | Gen2+ Shelly RPC over HTTP at `http://<address>/rpc`. Only the address (and optionally the relay channel, default 0) is stored. State and watts are confirmed by `Switch.GetStatus`. |
| `generic-webhook` | POST the stored on URL | POST the stored off URL | Full URLs stored per direction and used exactly as given; the payload carries only the switch name, as with `ha-webhook`. No cycle hook; the lab composes it. |
| `tasmota` | GET `http://<address>/cm?cmnd=Power<relay> ON` | GET `http://<address>/cm?cmnd=Power<relay> OFF` | Tasmota-flashed plugs and relays (e.g. a Sonoff S31 running Tasmota). Only the address (and optionally the relay, 1-based as Tasmota numbers them, default 1) is stored. State and watts are read back from the device (`StatusSTS`, `Status 8`). |

The shelly kinds cover each generation's relay devices.
`shelly-gen1`: the first-generation Plug and Plug S, Shelly 1 and
1PM, and the 2.5 (Relay selects the channel on multi-relay units).
`shelly-gen2`: the Gen2 (Plus), Gen3, and Gen4 relay devices — the
Plug S and Plug US lines, Plus 1 / 1PM / 2PM, the Pro 1 / 2 / 4PM
DIN units, and their Gen3 and Gen4 successors; Relay is the
device's Switch component id. Metering-only devices (the EM line)
are not power switches and are not covered. On every kind, Relay
uses the family's own channel numbering.
| `wol+plug` | plug on, then Wake-on-LAN magic packet | plug off | For machines that don't power on with AC restore. |
| `plug` | plug on (AC-restore BIOS setting does the rest) | plug off | |
| `qmp` | launch the QEMU process | QMP `system_powerdown`; `quit`/kill as last resort | Virtual devices only; §11, §16. |
| `none` | — | — | No power control (e.g. laptops on battery: partial control is stated, not hidden). |

- Switches are shared resources: if `power-shared=true`, a power action
  on the switch is **locked** while any *other* device on the same
  switch has an active run. A conflicting power request fails
  with `ERR power-busy` rather than cycling a busy machine.
- Power state is never inferred from network presence (ARP answers do
  not prove power state — existing MOSA tooling lesson); drivers report
  only what the method itself confirms.

**Power-switch definitions.** A switch is defined by command
(protocol §3.7) and stored in the lab home:
`<home>/switches/<name>.txt`, key=value in the same style as
`device.txt` (`kind=`, `address=`, `token-on=`, `token-off=`,
`relay=`, `url-on=`, `url-off=`, `payload-name=`). The files are
human-editable under the same ownership rules as `device.txt`
(§6.2): the lab re-reads one when its modification time changes,
and its own writes are atomic. Definitions load at startup; a
definition that fails validation is logged and the switch is
unusable until fixed.

**The power-switch registry (legacy, opt-in).** The service does
**not** read the Windows registry by default. Started with
`--power-registry`, it also loads, at startup:

```
HKCU\Software\MOSA\Lab
  PowerSwitches\<name>     Kind    = ha-webhook | shelly-gen1 |
                                      shelly-gen2 | generic-webhook |
                                      tasmota
                            Address = <IP address or DNS name>
                                      (ha-webhook, shelly-gen1,
                                      shelly-gen2, tasmota)
                            TokenOn  = <on-hook webhook ID>
                                      (ha-webhook)
                            TokenOff = <off-hook webhook ID>
                                      (ha-webhook)
                            Relay    = <relay channel>
                                      (shelly-gen1, shelly-gen2,
                                      tasmota; optional, default
                                      the family's first channel)
                            UrlOn    = <full power-on URL>
                                      (generic-webhook)
                            UrlOff   = <full power-off URL>
                                      (generic-webhook)
                            Name     = <name the webhook payload
                                      carries>
  Devices\<mac>            PowerSwitch = <switch name>
```

- The fields a switch entry carries depend on its `Kind`. The lab
  constructs the final URL for `ha-webhook` (address + per-direction
  token) and for both shelly kinds (address + the generation's API
  shape), so no stored value is a complete ha or shelly URL;
  `generic-webhook` stores complete URLs, used as given.

- The association is stored in exactly one direction: each device
  names its switch. A device is plugged into one switch, so the
  forward mapping is single-valued by construction.
- The reverse — every device a switch feeds — is **derived** by
  scanning the devices' associations, never stored, so it cannot
  disagree with the forward mapping. For a device whose switch
  is defined (home or registry), sharing is that derived set:
  the shared-switch lock above applies to it, and
  `power-shared=` is not declared for such a device.
- A device gets its switch from the first source that defines
  it: a home definition (protocol §3.7) wins over a registry
  entry of the same name. The device's association is its own
  `power-device=` key; a registry `Devices\<mac>` entry
  associates a device only when the device declares no
  `power-device=` (and only when the registry is read at all).
  The device's `power=` and the switch's `kind=` must agree; a
  mismatch is a configuration error, reported at startup or at
  the command that creates it. A device whose switch is defined
  nowhere uses its device.txt `power-device=`/`power-shared=`
  as before — the pre-registry fallback, unchanged.

### 6.4 Presence and enablement

- `enabled=false` devices reject commands with `ERR` (they are
  listed, with their state, by `list devices`).
- There are **no device groups and no `all` selector**`, whose membership is exactly what the client wrote
  (protocol §2.4). `kind`/`platform` remain descriptive metadata only).
  The one bulk form is `unregister`'s category parameter (protocol
  §3.5) — a filter on unregistering only, not a selector other
  commands can target.
- Registry mutations — a `register` that creates (including an
  `-override` replacement), a `config` write, `enable`, `disable`,
  and `unregister` — emit the `device-changed` feedback event
  (protocol §7) to every connected session. Watching clients (the
  interactive console above all) re-read the device set on it; the
  event itself carries no state.
- At the start of a multi-device operation, the lab sweeps for presence
  (PXE/DHCP history, serial liveness, QMP response, power-method
  query where available). An enabled-but-absent device is reported as
  `absent` and skipped; it does not fail the operation.

### 6.5 Templates

A template is a partial device configuration kept as a file, so a
device definition can be assembled from named, reusable pieces
instead of retyping the full key set at every registration.

- **Storage:** `<home>/templates/<name>.txt`, one file per template,
  in the same key=value text format as `device.txt` (§6.2), read by
  the same parser. The name is the file stem; template names use the
  device-name character set.
- **Content:** any `device.txt` key except the identity keys — a
  template carrying `name=` or `mac=` is rejected when applied, with
  the error naming the template and the key. `kind=` is allowed;
  templates are naturally per-kind.
- **Use:** the `template=` key on `register` and `config` (protocol
  §3.1, §3.2) takes a comma-separated list of template names, e.g.
  `template=qemu-base-x86,sdl-display`. The listed templates are
  applied in order — on a conflicting key the later template wins —
  and the command's own explicit keys are applied last and win over
  all templates. On `register` the merged result is validated as a
  registration; on `config` it merges into the device's existing
  configuration. What is written to `device.txt` is the merged
  result; the templates applied leave no trace in it.
- **The `template` command:** the same application as its own
  command (protocol §3.2) — `template [device=<sel>]
  <name>[,<name> …]`, aimed at the session's selection by default.
  It carries no explicit keys of its own, so the templates' keys
  overwrite the device's existing values for those keys; lease,
  validation, and error behavior are `config`'s. The client surface
  gains a `Template` method beside `Config`.
- **Errors:** a missing template file is `ERR unknown-template
  <name>`; an unknown key inside a template is `ERR unknown-key`,
  naming the template and the key. Templates are read and validated
  when applied, not at startup.
- **The standard library:** the lab carries a standard set of
  templates linked into the assembly as embedded resources, and
  seeds them into `<home>/templates/` at startup, before any script
  runs. Seeding is write-if-missing: a standard template is written
  only when its file does not already exist in the home, so an
  edited file is never overwritten — and a deleted standard template
  is restored at the next startup. Seeding failures are logged and
  never fatal. The command-line flag `--no-template-library` skips
  seeding entirely. The standard set is:

  - `qemu-base-x86` — `platform=x86`, `qemu-machine=q35`,
    `qemu-cpu=Haswell`, `qemu-smp=4`, `qemu-memory=2048`,
    `qemu-nic=e1000e`, `qemu-firmware=bios`, one key per line.
  - `qemu-base-x64` — the same, with `platform=x64`.
  - `sdl-display` — `qemu-display=sdl`.
  - `gtk-display` — `qemu-display=gtk`.
  - `uefi` — `qemu-firmware=uefi`. A layer: the registering command
    must still supply `qemu-firmware-file=` (§11.1).

## 7. Command channel protocol

### 7.1 Transport and framing

- One TCP connection per client to the command port.
- The channel is **text lines** (UTF-8, LF-terminated), except inside
  data blocks (§7.5), which are length-counted.
- A client sends one command per line. The lab replies on the same
  connection with response lines and, asynchronously, feedback lines
  (§7.3). Data blocks may be interleaved between lines; a parser is
  always in exactly one of two states — reading lines, or inside a
  counted block.
- Maximum line length: 8192 bytes (commands with long values use data
  blocks or files, not giant lines).

### 7.2 Responses

Every command gets exactly one final response line:

```
OK [<detail>]
ERR <code> <message>
```

Long-running commands (notably `run`) first return an immediate
acknowledgement carrying the run ID:

```
OK device=optiplex-790 run=12 started
```

…then feedback (§7.3), then a terminal response for that run:

```
OK device=optiplex-790 run=12 result=PASS duration=41.2s
ERR device=optiplex-790 run=12 result=FAIL stage=validating detail="missing: ##PASS##"
```

### 7.3 Feedback (unprompted responses)

Feedback lines report progress and events. Grammar:

```
* <scope> <text>
```

where `<scope>` identifies what the feedback is about — a device, a run,
a stage (`device=optiplex-790 run=12 stage=pxe-served`), or `lab` for
lab-level events. Feedback is routed **only** to the client that owns
the thing it describes (§15.1); unowned events are written to the lab's
log in the home and to no client.

Established feedback events (non-exhaustive): run stage transitions,
PXE request received, TFTP transfer completed, serial milestones
(checks matched/missed as they happen), power actions taken, lease
granted, orphan-reconciliation findings (§16.3).

### 7.4 Serial streaming modes

Per client, per device, set by the `serial` command (§8):

- `mode=milestones` (default): no raw serial on the channel; only
  feedback about the serial. The full raw stream is always captured to
  the run's `serial.log`.
- `mode=hex`: raw serial streamed live as hex data blocks (§7.5).
- `mode=text`: escaped text (printable bytes as-is, others as `\xNN`),
  delivered — like `hex` — as `kind=serial` data blocks whose headers
  carry `device=` and `run=` (protocol §6.2). Streamed serial never
  crosses the channel as bare lines: attribution is in the header of
  every block, and guest bytes cannot impersonate protocol lines.

Modes affect only what crosses the channel; capture to file is always
raw and complete, in every mode.

### 7.5 Data blocks

For any non-text payload (streamed serial in hex mode; image push in
v2; log retrieval):

```
--- data <key=value metadata> bytes=<n>
<exactly n bytes of payload>
--- end data
```

- The header and trailer are text lines. The payload is opaque: the
  receiver syncs on the byte count, never on delimiters. Payload content
  may contain any bytes, including text resembling protocol lines.
- Serial hex blocks: `kind=serial device=<name> format=hex`, payload =
  hex text (two characters per byte, wrapped at 64 bytes per line
  *within* the counted payload; the count is of the hex text bytes).
- Image blocks (v2): `kind=image name=<name> format=binary`,
  `bytes` = transferred length. Compression, when any, is announced
  by the command's `@upload-<compression>` value (protocol §4.1;
  gzip is the one supported type), not carried in the block.
  Integrity is the counted framing itself (§13.1: the lab computes
  no hashes); a short or overlong transfer breaks the count and is
  a protocol error, never a silently filed image.
- A block with a mismatched trailer count is a protocol error: the
  connection is closed and the event logged (framing is never guessed).

## 8. Command set (v1)

**The full normative definition of every command, response, feedback
event, and error code is in `MOSA-Lab-Controller-Protocol-Spec.md`**. The sketch below is retained as an index; where the two
differ, the protocol document governs.

Configuration:

```
register device mac=<mac> name=<name> [kind=…] [platform=…] [generation=…] [-override|if-missing=true]
config [device=<sel>] <key>=<value> [<key>=<value> …]
unregister [device=<device>] | unregister all|virtual|qemu|physical
list devices [state=…]
show [device=<device>]
enable [device=<device>] | disable [device=<device>]
clone [device=<device>] name=<name> [mac=<mac>]
```

Images:

```
stage [device=<sel>|(<sel>,<sel>,…)] [image=<path>] [checks=<file>]
```

Execution (targets are optional — session target, §15.2/protocol
§2.5; the override key is `device=`):

```
select [<sel>|none]             (select this session's target)
run [device=<sel>|(<sel>,<sel>,…)] [image=<path>] [checks=<file>] [timeout=<s>]
        -> async; terminal response carries the verdict
stage [device=<sel>|(<sel>,<sel>,…)] [image=<path>] [checks=<file>]
follow [device=<device>] | unfollow [device=<device>]
serial [device=<device>] mode=milestones|hex|text
send [device=<device>] <text>   (write text to the device's serial)
power [device=<sel>] on|off|cycle|status
power [device=<sel>|all] off [<seconds>|none]
        (timed off: a service-held countdown, protocol §5.4)
on-disconnect [device=<sel>|all] shutdown|keep
        (per-device disconnect policy, protocol §5.12)
activity [device=<sel>] status=<word> [description="<text>"] | activity [device=<sel>] clear
        (caller-set current activity, protocol §5.13)
wake [device=<sel>] | reboot [device=<sel>] [timeout=<s>]
shutdown [device=<sel>] [timeout=<s>]   (guest request, protocol §5.6)
reset [device=<sel>]            (power cycle via its method)
abort run=<id> | abort [device=<device>]
```

Lab:

```
status                          (devices, runs, leases, listeners)
list runs | show run [device=<sel>] [run=<id>]
log [device=<sel>] [run=<id>]   (the run's serial.log as a block)
prune [dry-run] | cleanup | help [command] | version
shutdown                        (lab teardown, §4.2)
```

Selectors: a device name or a MAC — exactly one device (protocol
§1.3). Leases are ownership (§15.2): registering a device claims
it, as does a mutating command on an unowned device; a mutating
command on another session's device fails `device-busy`.

## 9. Reserved

(Section numbering kept parallel with the design doc's topics; §9 is
intentionally merged into §10–§12.)

## 10. Runs

### 10.1 State machine

```
registered → staged → capturing → powered → pxe-served → booting
           → validating → done → powered-down
```

(Disk-booted QEMU runs pass through `staged → capturing → powered →
booting`, skipping `pxe-served` unless PXE-booted.)

### 10.2 Ordering rules

- Capture is armed **before** power-on; staging completes **before**
  power-on. No run may power a device with capture unarmed.
- **Runs on different devices are concurrent.** Runs issued
  back-to-back by one or several clients, or together in one
  command via `run`'s explicit list form, `device=(1,2,3,4)` (protocol
  §2.4), proceed in parallel: the multi-device unit-test case. Serialization exists only *within* a device:
  one run per device at a time, enforced by the lease. The lab
  imposes no lab-wide concurrency cap; the practical bound is the
  host's resources (e.g. QEMU memory × device count), which the
  driver controls by how many devices it registers.
- A failure is reported with the stage that stopped (`stage=…` in the
  terminal response); stages after it are not attempted, except
  `powered-down`, which is always attempted.
- Power-down of the run's device is attempted on **every** exit path —
  pass, fail, timeout, client disconnect, lab shutdown.

### 10.3 Timeouts

- Per-run overall timeout (default from the `run` command or device
  config; a run that exceeds it fails at its current stage).
- Stage guidance (defaults, configurable per device): PXE request
  expected within 30 s of power-on; boot-to-first-serial within 60 s;
  validation window per the checks file / run timeout.

### 10.4 Validation

- The checks-file grammar is the MOSA Launcher's: lines of
  `contains <text>`, `not-contains <text>`, `count == <n> <text>`,
  `count >= <n> <text>`, `regex <pattern>`; malformed lines are rejected
  before the run starts; an empty checks file is a failure to configure,
  never a pass.
- The image's platform must be runnable on the device (§13.4), checked
  before staging; a refusal is `platform-mismatch`, not a run.
- Verdicts: `PASS` (all checks satisfied within the window), `FAIL`
  (a check definitively missed or a forbidden pattern seen), `TIMEOUT`,
  `ERROR` (lab-side failure, with stage).
- Results distinguish `kind=physical` from `kind=virtual-qemu` in every
  record and response. A virtual PASS never satisfies a physical
  requirement anywhere in reporting.

### 10.5 Run record (`<mac>/runs/<…>/run.txt`, key=value)

```
run=12
device=optiplex-790
mac=18-03-73-4b-8e-1f
kind=physical
image=nova-x64-sandybridge
build=<the manifest's build identifier, when it carries one>
token=K7Q-3XD-00C
started=2026-12-28T23:58:01-08:00
finished=…
result=PASS
stage-reached=validating
duration-s=41.2
serial-bytes=18342
checks=nova-smp2.txt
limine-conf-differs-from-image=true   (staged copy, §13.2)
```

## 11. Virtual devices (QEMU)

### 11.1 Device definition

A `virtual-qemu` device's `device.txt` adds:

```
qemu-exe=<path>             ; optional explicit QEMU executable override;
                            ; default: automatically discover it
qemu-machine=q35            ; or pc, raspi3b, …
qemu-cpu=Haswell            ; matched to the MOSA generation
qemu-smp=4
qemu-memory=2048
qemu-nic=e1000e             ; model with a PXE ROM when PXE-booting
qemu-firmware=bios          ; bios (SeaBIOS) | uefi (OVMF)
qemu-firmware-file=<path>   ; the EDK2/OVMF image, required when
                            ; qemu-firmware=uefi: served to QEMU as
                            ; a read-only pflash drive (as the
                            ; Launcher's Starter does today)
qemu-gdb=off                ; off | auto | <port> — launch QEMU with
                            ; its GDB stub listening (§11.5); the
                            ; guest starts paused (-S), as in the
                            ; Launcher's GDB mode
qemu-display=none           ; QEMU display backend, e.g. gtk or sdl
qemu-extra=…                ; verbatim extra arguments, lab-agnostic
```

Without `qemu-exe`, Lab uses the same architecture-specific discovery as
MOSA's app locations: it searches bundled QEMU folders relative to the current
and application directories first, then installed locations and PATH. If no
file is found, the executable name is left for the operating system to resolve;
a launch failure is reported. An explicit `qemu-exe` takes precedence. QEMU
normally locates its own data files; `qemu-extra` need not specify `-L` for
the bundled QEMU distribution.

### 11.2 Power = process control

| Action | Implementation |
| --- | --- |
| on | Launch QEMU with the device's arguments, a lab-assigned MAC, its QMP socket and pidfile inside the device's `instance/` folder, and the lab instance ID in `-name` (§16.3). |
| off (graceful) | QMP `system_powerdown` (ACPI), wait, escalate. |
| guest shutdown / reboot (protocol §5.6) | The same `system_powerdown` / `system_reset` requests, but **no escalation**: if the guest does not comply within the timeout, the command fails `guest-unresponsive` and nothing harsher follows. For physical devices the request travels the connect-back stream instead; a physical device with no connect-back cannot be asked (`unsupported`). |
| reset | QMP `system_reset`. |
| off (hard) | QMP `quit`, then process kill if it survives. |
| present | Process alive **and** QMP answers. |

The QEMU `-name` is `mosa-lab-<instance>-<device>-<sequence>`: a
thread-safe sequence starts at 1 for each Lab instance and advances for each
launch. The instance prefix remains available to crash reconciliation.

On Windows, launching QEMU must not create a separate console window.
For a configured GTK or SDL display, x86 and x64 default VGA or VirtIO VGA
properties target approximately 80% of the primary display's work area;
explicit device properties take precedence. Lab initially moves the window's
upper-left corner to the expected centered position for that size, then uses
the launcher's positioning behavior to center the actual window once it reaches
the requested size, without forcing a resize. If the requested size is not
reached, the current window is centered and the failure is logged. QEMU and
the guest can still change display modes during boot. SDL with VirtIO VGA
matches the launcher's graphical configuration. QEMU's standard output and
error remain inherited by the lab process. Headless displays and other host
platforms retain their existing behavior.

### 11.3 Boot modes

- **Disk boot:** QEMU boots the staged image (§13.2) as its drive —
  the Launcher's existing mode, as a device type.
- **PXE boot:** QEMU boots from its NIC's PXE ROM with **no drive
  attached**; everything (Limine, config, kernel) comes over TFTP from
  the device's serve root, exactly as for a physical device. Networking
  is bridged/TAP onto the lab network so the lab's proxyDHCP dispatches
  by MAC identically for physical and virtual devices. (User-mode
  networking is not used for PXE: it bypasses the lab's proxyDHCP.)

### 11.4 Emulated-hardware fidelity

QEMU CPU models present the MOSA generations (Core2 = base,
SandyBridge, Haswell = modern). NIC/storage/firmware vary per §11.1.
QEMU devices are idealized spec models; there is no QEMU twin for the
82579LM or RTL8168. This is why §10.4 keeps virtual and physical
results distinct.

### 11.5 Debug connectivity (v1)

Two low-level debug connections exist for a QEMU guest, and both
exist only if QEMU is launched with them — so the lab formulates
the choice as part of the launch, from device configuration:

- **QMP** — QEMU's own VM-management protocol. The lab already
  holds this connection (it is how §11.2 drives the VM); v1 adds a
  **passthrough command** (protocol §5.11): the client sends a
  monitor command as-is, the lab forwards it over its QMP
  connection and returns the reply. This is how an AI inspects a
  hung guest: registers, memory, stop/cont.
- **GDB stub** — the GNU debugger protocol. With `qemu-gdb` set,
  QEMU is launched with `-gdb tcp::<port>` (`auto` = a
  lab-assigned port, recorded in `instance.txt` and reported by
  `show` as `gdb=tcp://<host>:<port>`). The lab does not proxy
  GDB traffic; it coordinates the connectivity — launches the
  stub, publishes the endpoint — and a debugger (gdb,
  Mosa.Tool.Debugger) connects directly.

The lab interprets neither protocol. It launches, connects,
forwards, and publishes; meaning stays with the client. This is
v1 scope.

Client-side, the streams are presented as separate objects by
`LabClient`, which multiplexes them over the one lab connection
(commands, per-device serial, and QMP demultiplexed by the
protocol's labels) and brokers the direct GDB connection
alongside, so a caller holds one stream per path and never learns
which route its bytes took (classes doc, client surface).

## 12. Serial

### 12.1 Channels

A device's serial source is one of:

- `rs232` / `ttl` — a host COM port (electrical kind recorded; the lab
  treats bytes identically).
- `tcp:<host>:<port>` — a serial-over-TCP bridge.
- `udp` — the UDP pseudo-serial (§14): the device has no serial port;
  its OS connects back and presents its token, and that stream *is* its
  serial for capture, streaming, and validation purposes.

### 12.2 Capture

- Capture is per device during a run, written raw to the run's
  `serial.log`. **There is no capture file outside runs**: serial observed while
  a device is worked by hand (manual power, `follow`, `send`) is
  live-streamed to the watching client only and filed nowhere. If
  it matters, it should have been a run.
- Capture survives client disconnect (it belongs to the run, not the
  client).
- MOSA serial is not guaranteed text (the unit-test protocol is binary;
  M1 diagnostics are text). Capture and validation operate on bytes;
  text rendering happens only at display time (§7.4).

## 13. Images

### 13.1 Per-device storage and the pristine rule

- An image belongs to a device. It lives in that device's folder:
  `<home>/<mac>/image/` holds the **original artifact** (disk image
  file, or the loose kernel), the builder's **manifest**, and a
  **`files/` subfolder** holding the payload the manifest lists, in
  loose form (present for loose-set images; absent for a pure disk
  image, whose files live inside the artifact and are never
  extracted by the lab).
- A device has **one current image**. Filing a new image replaces it:
  the replaced binary is deleted (run records keep its identity —
  the evidence outlives the binary, and the build output outside the
  lab can always be re-filed). There is no image library and no
  cross-device sharing.
- **No hashes.** The lab computes no content
  hashes anywhere — not for identity, not for verification. An
  image's identity is its manifest (name, platform, profile, and the
  builder's build identifier when present). Transfer integrity is
  the data blocks' counted framing (§8); copy fidelity is file name
  and size checked against the manifest's list.
- The filed image is **never modified in place** and never booted.
  The lab boots only the instance copy (§13.2).
- A device's current artifact may instead be a **package** (§13.6):
  a zip package stored in the device's folder. The package is what
  is kept; the image is created from it at stage time.

### 13.2 V1: instance copy + in-place `limine.conf` update

At stage time the lab builds the device's `instance/` folder:

1. Copies the device's `image/` content into `instance/`.
2. Generates the run's `limine.conf` (its own file, §14.1).
3. For a disk boot, updates `limine.conf` **inside the instance
   copy's image**, using the MOSA BootImage/FileSystem FAT tools.
   An existing VFAT long filename is retained while its contents are
   replaced. No other file is written.
4. Verifies: the instance image's file set differs from the filed
   image's only in `limine.conf` (file names and sizes checked
   against the manifest's list, recorded in the run record, §10.5),
   and files the generated config as the run's
   `limine.conf`.
5. Boots the instance copy (QEMU drive; the PXE serve root is the
   instance folder for physical devices). The instance is rebuilt
   from `image/` at every stage and discarded at teardown.

For a PXE boot there is no image to update: the serve root (the
device's `instance/` folder, §11/§14) holds the loose set — statics
emitted by the lab (the PXE boot programs are embedded in the lab
binary and emitted into `<home>/pxe/`), the kernel as **`mosa.bin`**
(v1 loose-set name), and the lab's `limine.conf`.

### 13.3 V2: build from scratch with the manifest

- The manifest is a **build text file** listing the image's files by
  **relative paths**, plus the image parameters (format, firmware,
  file system, blocks, volume label). It names a **home folder**; if
  absent, the manifest's own folder is the home.
- In v2 the lab hands the manifest and its generated `limine.conf`
  (not a manifest entry — the one file whose source is the lab) to
  the MOSA image builder (a `Generator.Create`-shaped side job: file
  list + options in, image out), which **builds the image from
  scratch** directly as the device's `image/` content — original
  artifact, manifest, and `files/` payload laid out by the builder.
- V2 additionally permits the lab to lay out the file system and drop
  in extra files (recorded in the run record). The instance copy is
  then made from the built image exactly as in §13.2.

**The build manifest schema, as built (v2, 2026-12-29):**

Every manifest is a plain text file with one `key=value` per
line; blank lines and `#` comments are ignored, keys are
case-insensitive, and `file=` repeats once per payload file.

```text
name=Nova
platform=x64
profile=SMP
build=b7
form=build
# folder the payload paths are relative to;
# default: the manifest's own folder
home=payload
# bios | uefi
firmware=bios
# FAT32 | FAT16 | FAT12
fileSystem=FAT32
volumeLabel=MOSA
blockCount=69632
file=kernel.bin
file=apps/test.dllx
```

The filed image's `manifest.txt` uses the same format, with
`form=image` or `form=loose`, `artifact=<file name>`, and for
loose sets `file=<path>,<size in bytes>`. An optional
`kernel=<path>` records the kernel path inside a disk image for
staging; it is distinct from the disk artifact name. If absent,
staging retains the existing fallback of using the artifact name.
Loose sets use `mosa.bin` as their staged kernel name.

`name` and `platform` are required; `profile` defaults to `Default`,
`build` to empty, the image settings to BIOS/FAT32/"MOSA"/69632
blocks. A payload path resolves against `home`; its in-image name
is its file name (the builder's `IncludeFile` shape today is
flat). Filing is `file image=<build manifest>` (or an upload
whose manifest block is a build manifest — its payload travels
as `file` blocks named by the same relative paths, and the
upload's assembly folder becomes the home). What lands in
`image/` is the composed disk image (`<name>.img`), the lab
manifest (`form=image`), and the build manifest kept alongside
as `build-manifest.txt` for provenance. The composed artifact's
own embedded `limine.conf` is generated at composition time
without a token; staging regenerates it per run, as always.
- **Composition format: a command script, not
  JSON.** When the lab lays out the file system itself, it does so
  from a line-oriented script of verb-first commands, one per line:
  `mkdir {path}` creates a folder; `file {path}\{filename} {source
  location}` places a file's contents from a source location;
  `attribute read-only {path}\{filename}` sets attributes as its
  own command (the attribute vocabulary is the FAT set — read-only,
  hidden, system, archive). `file` **auto-creates its parent
  folders**, so `mkdir` is needed only for empty folders and for
  setting attributes on a folder itself. Commands apply in order;
  later commands win, so an appended pass can override an earlier
  one. (Prior art reviewed: mtree specs, Buildroot device
  tables, SquashFS pseudo-files, and the Linux kernel's
  `gen_init_cpio` list — the verb-first shape is closest to the
  last. No existing JSON format covers this; that search is what
  prompted the ruling.)
- **Image specification: the same script opens
  with the image itself, then its partitions.** the lines:
  `size ##` (total image size), `set boot {mbr|gpt}` (partition
  table kind), `boot sector={file}` (boot code for the table's
  boot sector). Partitions, finished up by Muse in the same
  style: `partition {name}` begins a partition and scopes every
  command after it until the next `partition` line. A partition's
  settings: `size {bytes|suffix|rest}` (`rest` = all remaining
  space; required), `offset=` (optional; default is the next free
  offset, 1 MiB-aligned), `type` (a friendly name — `esp`, `fat` —
  or a raw GPT GUID / MBR hex type byte), `filesystem
  {fat12|fat16|fat32|none|swap}`, `label {text}`, `bootable` (MBR
  active flag / GPT legacy-boot attribute), and `image={file}`
  (fill the partition from a prebuilt image instead of composing
it from `file` commands). **Size semantics:**
  the image's `size` line follows `set boot`; a size is a fixed
  amount (`size 512M`), `auto`, or `+amount` (`size +1GB`). `auto`
  — and an omitted size — means the builder calculates the size
  so everything just fits; `+amount` means auto plus that much
  headroom. Partitions follow the same scheme: fixed, `auto`/omitted
  (fits the partition's content), or `+amount` (content plus
  headroom); `rest` remains for a partition that should absorb
  whatever an explicitly sized image leaves. A `swap` partition is
  reserved space with no file system to compose — no `file` /
  `mkdir` / `attribute` commands apply inside it; it exists in
  the format now, ahead of any swap implementation. The `file` / `mkdir` / `attribute`
  commands inside a partition compose that partition's file
  system. `set boot none` (approved with the rest of this
  section, 2026-12-29) declares a bare
  file-system image with no partition table — the shape MOSA's
  current builder produces; with `none`, the script's file
  commands compose the whole image and there are no `partition`
  blocks.

### 13.4 Platform compatibility

`platform=` in `device.txt` is the device's **capability ceiling**, not
the only platform it runs. Whether an image may run on a device
is decided by this table, checked at stage time (a refusal is
`ERR platform-mismatch`, before anything is staged or powered):

| Device `platform=` | May run images of platform |
| --- | --- |
| `x64` | `x64`, `x86` |
| `x86` | `x86` |
| `arm64` | `arm64` |
| `arm32` | `arm32` |
| `riscv64` | `riscv64` |

x64 hardware runs x86 images natively, so an x64 bench machine is
also an x86 target (the Sandy Bridge OptiPlex 790 can validate
Base-profile x86 builds; the Core 2 OptiPlex 780 is not the only x86
target), and one `qemu-system-x86_64` device covers both x86 and x64
images. ARM stays **exact-match by the ruling**: AArch32 execution
on ARMv8 cores exists (the Pi 3s have it) but is not universal
across ARM64 silicon, so the lab does not assume it. RISC-V is
likewise exact-match: MOSA's port is 64-bit only, so there is no
riscv32 row. The generation
check is separate and still applies: an x64 Haswell-profile image
does not run on a Sandy Bridge device — platform says *can execute*,
generation says *should*.

### 13.5 Remote filing by upload (v2)

A path argument in any command is always a path on the lab's own
filesystem. A remote client instead files by upload (protocol §4.1):
`@upload[-<compression>]` announces counted data blocks (gzip is
the one supported compression), the lab answers `# ready` or an
immediate `ERR` before any block is sent, then streams the blocks
to a temporary file and files atomically on completion — a dropped
connection mid-upload changes nothing. Loose sets upload as a
manifest block plus one block per payload file. `checks=` accepts
the same form. V1 answers uploads `ERR unsupported`; its clients
run beside the lab or share its filesystem.

*Implemented in v2 (2026-12-29): the two-phase exchange, gzip,
loose/build assembly, and `checks=@upload` all work as specced;
`LabClient.UploadImage` speaks it, and protocol §4.2's
`get image` is the retrieval mirror. One implementation lesson
is recorded in protocol §6.1: counted payload readers must
never read past their byte boundary — the bytes beyond it are
the framing.*

**Initial integration — the standard composition.** Ahead of packages and script execution, the lab
composes one standard image from a bare kernel. Use `file kernel=<path>`
for a local or shared kernel file of any name. For compatibility,
`file image=<path>` also recognizes a bare file named `mosa.bin` when
no manifest is beside it. There are no additional input files; the
structure is the standard one (size auto at the FAT32 floor or the
kernel plus working room, FAT32, the builder's layout). The image
builder injects the other files boot needs — the Limine binaries for
the firmware, its own generated `limine.conf` — and the static system
content (`TEST.TXT`). BIOS composition uses matching Limine v12 boot
stages and preserves the required root long filenames. The kernel enters
under its boot name, `kernel.bin`; the filed manifest records
`artifact=mosa.img` and `kernel=kernel.bin` so staging uses the kernel
path rather than the disk filename. Filed identity is
`mosa-<device platform>-Default`. Later, the compiler will output
a real kernel package and a real system package will replace
the statics; the script-driven builder is the sophisticated
form this grows into. The composition code is
written to the v4 module boundary from the start: it takes
inputs and produces an image and a report, and knows nothing
of devices, homes, or lab services. **Superseded by §13.6:**
filing a kernel now files a package, and the Composer — the
lab's only image-building engine — creates the image from it
at stage time.

**Script-driven composition — built (2026-12-29).** The
parser (`CompositionScript`) and builder (`ImageComposer`)
implement this section as written: image specification
(`size` in its fixed / auto / +headroom forms at both levels,
`set boot mbr|gpt|none`, `boot sector=` written into the boot
code area only), partition blocks (all settings, `image=`
fill, `swap`), and the layout commands with package
fragments inlined in order (one level — packages do not
nest). Overrides are reported, never silent: the build report
is filed beside the composed image as `build-report.txt`,
with the script kept as `build.script`. GPT images carry a
backup header and entries; partitions are 1 MiB-aligned.
The lab-side caller injects the generated `limine.conf` and
the boot binary for the script's table kind, unless the
script places them itself. Simplistic edges, by design for
now: an `attribute` line applies to a file an earlier command
placed (the report notes one that names nothing); long file
names are whatever the FAT stack does with them; the JSON
build manifest remains as the interim form alongside.

### 13.6 Composer integration: packages and the shortcut

- **The Composer is the lab's only image-building engine.** The
  lab hosts `Mosa.Utility.Composer` in-process and drives its
  runner (Composer integration specification §4–§5). Composition
  is per selected device, at stage time; QEMU virtual devices
  are not a special case.
- **Packages are the stored artifacts.** What a device's folder
  keeps is zip packages. Supplying only a kernel — `file kernel=`,
  or a kernel named as the `image=` value of `stage`/`run` —
  creates the runner's system package and stores it in the
  device's folder; no image is built at filing time. This
  replaces §13.5's compose-at-filing. A package filed for a
  device that already holds one **overwrites** the stored
  package: packages never merge, and nothing marks a package as
  an update — the next package replaces the previous one, as
  filing an image replaces the previous image (§13.1). When the
  lab hands a stored package to the runner it declares the
  package's stage (Composer implementation specification §7.8):
  what it stored is the runner's system package, and it says so —
  the runner never infers a stored package's stage, and the
  kernel-package default never applies to one.
- **The image is created from the package.** At stage time the
  lab creates the device's image from its package: composing
  through the Composer from a kernel or system package (Stage 3,
  the Image Builder — its defaults, plus the §8.5 injection for
  the device), or unpacking an image package. Where there is a
  kernel file, the Composer builds the image, and rebuilds it
  when the kernel is supplied again. The created image files as
  the device's current image under §13.1's pristine rule, with
  the Composer record set filed alongside; the composed image's
  `package-specification.txt`
  takes the builder's-manifest slot, and the lab generates no
  specification of its own for a composed image. A failed compose
  files the record set plus `error.txt` instead of an image,
  and no boot starts.
- **Form detection.** Filing, and the `image=` value of
  `stage`/`run`, work the form out from the file: a package
  declares itself by the `package-specification.txt` at its root; a loose file
  carrying a partition table is a disk image; a loose file
  without one is a kernel.
- **Platform.** The platform is determined from the kernel — a
  package's specification, or the kernel file's own ELF header
  (`EM_386` x86, `EM_X86_64` x64, `EM_ARM` arm32, `EM_AARCH64`
  arm64, `EM_RISCV` riscv64). `device.txt`'s `platform=` stays
  the §13.4 ceiling, checked against the determined platform. A
  platform supplied with a command that disagrees with the
  determined platform produces a warning; the determined
  platform is used, and the disagreement never fails a command.
- **Bootloader supply.** The lab home keeps bootloader material
  in `<home>/bootloaders/`: zip packages, one per platform, each
  identified by the `platform=` in its own
  `package-specification.txt` — never by filename — and each
  carrying the full bootloader file set for its platform (BIOS
  and UEFI). The folder is read at compose time, so replacing a
  package takes effect on the next compose with no restart. At
  the §8.5 injection, the files come from the first of three
  sources that supplies them: the home package for the image's
  determined platform; the files the input itself carries (the
  v1 path); and the bootloader files embedded in the Composer
  library — the lab's built-in supply, which also provides the
  BIOS bootcode. Only a platform the built-in supply does not
  cover can still fail at the injection point; a PXE device
  needs no on-image bootloader files and composes. The PXE boot programs are a separate
  matter: they stay embedded in the Composer library the lab
  hosts, served from memory (Composer integration
  specification, T4 — retired).
- **A package from an image.** The `package` command (protocol
  §4.3) creates an image package from the device's current
  image, stored in the device's folder. Its `package-specification.txt`
  is read back from the image — partition pairs from the
  partition table, `kernel=` from the first partition's root,
  `platform=` from that kernel's ELF header — and is
  descriptive only: no build record is recoverable from a bare
  image.
- **The one exception.** §13.2's in-place boot-configuration
  update of the instance copy never goes through the Composer.
  When only a finished image was provided, that update is also
  the only way its boot configuration changes — there is no
  kernel to rebuild from.
- §13.3's build-manifest path is unchanged by this section; it
  still builds from its manifest.

## 14. Boot configuration and connect-back

### 14.1 `limine.conf` ownership and generation

- **The lab owns the `limine.conf` for its boots.** It generates a
  configuration with interface resolution/branding and one entry with
  the protocol and kernel path.
- The generated configuration sets `timeout: 0`, so Limine boots the
  selected entry immediately instead of waiting at the boot menu. This
  applies to both staged disk images and loose PXE configurations.
- The lab's instance adds a `cmdline:` line — absent from the builder's
  generated config — carrying at least:

  ```
  cmdline: lab-ip=<ip> lab-port=<port> lab-token=<token>
  ```

  plus any per-device/run boot options (`network-*`, `ha-*`, …) the
  run's configuration specifies.
- The `cmdline:` line carries the lab's connect-back values first
  (`lab-ip`, `lab-port`, `lab-token` when a run has one), then the
  device's boot options set by the `boot-options` command (protocol
  §5.1.1). Staging splits the options on spaces and rejoins them, so
  repeated spaces are normalized. The OS reads the options through
  `BootOptions` like any other command-line option.
- Key names follow MOSA's existing BootOptions key=value convention;
  the OS reads them with `BootOptions.GetValue()`.

### 14.2 Token

- **Structure: `<instance-id>-<sequel>`** — the
  token is the lab's instance ID followed by a per-run sequel.
- The **instance ID** is `xxx-xxx` (two groups of three, each a digit
  or a letter), generated randomly when the lab starts. It is the
  `instance=` of the protocol greeting and the marker embedded in
  QEMU `-name` (§16.3).
- The **sequel** is the run's sequence number within the instance,
  rendered as three characters, base-36, zero-padded (`001`, `002`, …,
  `00C` for run 12; 46,655 runs per instance). the ruling also
  permits a random third group — the requirement is only uniqueness
  within the instance; the sequence is the defined form because it
  makes the token self-describing.
- The full token therefore keeps the `xxx-xxx-xxx` shape
  (e.g. `K7Q-3XD-00C`), and from the token alone a human (or the lab)
  can read **which lab instance and which run** a connection belongs
  to. A stale token from a previous lab can never collide with a new
  instance's runs, because the instance part differs.
- Purpose: **identification only** (which instance, which device,
  which run). It is not a secret and not a security control; it may
  appear in configs and logs. The design scope is a trusted LAN.
- A connect-back presenting an unknown or stale token is logged as an
  unowned event (§7.3) and attached to no run.

### 14.3 Connect-back

- The OS, once booted, connects to `lab-ip:lab-port` (TCP or UDP, per
  what the booted image implements; the lab listens on both) and
  presents its token as the first datum.
- On a token match, the stream is bound to that run: for `udp`-serial
  devices it becomes the device's serial (§12.1); for any device it may
  carry OS-originated messages (test results, app-level verdicts) which
  are recorded in the run and surfaced as feedback to the run's owner.
- PXE cannot carry these values (the ROM consumes the DHCP options;
  Limine reads no cmdline from DHCP and passes no DHCP data to the
  kernel) — `limine.conf` is the only channel, which is why §13.2/§14.1
  exist. ProxyDHCP's per-MAC bootfile path steers each device to its
  own serve directory, and with it, its own `limine.conf`.

## 15. Clients, isolation, leases

### 15.1 Isolation

- Clients do not see each other. Responses go to the commanding client;
  feedback goes to the owner of the run/device it describes (§7.3).
  There is **no broadcast**.
- The single point of contact is contention: a request for a device
  owned by another session returns `ERR device-busy` with the run
  ID when a run is active — never the owner's identity or activity.

### 15.2 Leases

- **Leases are ownership**: there are no `lease`/`release`
  commands. A device is owned by at most one session at a time,
  and the lease is that ownership. A session comes to own a device
  by **registering** it (protocol §3.1), or by issuing a mutating
  command on a device no session owns — activation (`run` and
  `stage` are the common case). Cloning (protocol §3.8) claims
  nothing: a clone starts unowned. A mutating command on a device
  owned by another session fails `device-busy`, the only lease
  error. Observation never owns: selecting (protocol §2.5),
  reading, `follow`, and serial streaming claim nothing, on any
  device — a monitoring session cannot take a lease.
- **What keeps a lease alive:** the connection. Ownership lasts
  from the claim until the session disconnects; there is no
  inactivity lapse and no renewal, and activity changes nothing.
  A reconnected session owns nothing until it registers or mutates
  again — ownership is never silently re-taken.
- **How a lease ends:** a session's ownership is **dropped the
  moment its client disconnects**, and when the owner unregisters
  the device. A run's lease is independent of all of this: it
  belongs to the run and lasts until the run completes plus its
  grace period, even if the client that started it has
  disconnected.
- All leases die at lab teardown, unconditionally.
- **Disconnect policy (protocol §5.12):** each device carries a
  runtime `on-disconnect` policy, default `keep`. Under `keep` a
  disconnect has no effect beyond the lease drop above. Under
  `shutdown`, the disconnect of the session holding the device
  triggers that device's teardown sequence (§4.2 applied to one
  device): abort its run, request guest shutdown (§5.6 delivery and
  timeout), power off by its method if the guest does not comply;
  a QEMU device's process is ended. The policy is per-device
  runtime state, never persisted.
- **Timed power-off (protocol §5.4):** a `power off <seconds>`
  countdown is held by the service, not the arming session, so it
  fires even if that client has disconnected. Re-arming restarts
  it; `none`, an immediate `power off`, or the off itself clears
  it. Runtime state only, cleared at lab teardown. At every
  lab-initiated power-on the countdown is armed automatically
  from the device's `power-off-after=` profile value (§6.2).
- Shared power switches (§6.3) impose their own lock, independent of
  leases: a device may be leasable while its switch is not cyclable.

### 15.3 The console client

The console is the executable's client mode — `-console`, the
default when no mode is given (`Mosa.Tool.Lab [-console]
[--host <host>] [--port <n>] [--script <file>]
[--exit-on-disconnect]`). It connects to a running service (§4.1)
and is how the lab is driven: interactively at its prompt, or by
a script it is handed, whose commands it issues and whose traffic
— replies, feedback, serial — it presents as it happens.

- **Startup wait:** the console gives the service at least
  **5 seconds** to answer when it starts, retrying through that
  window — the service may itself still be starting — and times
  out with an error if no service answers.
- **Scripts and exit codes:** a console handed `--script` runs it
  (§17) and exits when the script completes, carrying the batch
  verdict as its exit code: 0 if every requested run passed, 1 if
  any run failed validation, 2 for script or connection errors.
- **`quit` and `exit` are console-local.** Typed at the console
  prompt they close the console — its session disconnects and the
  service keeps running. They are never sent on the wire; the
  protocol has no such commands, and the service is stopped only
  by `shutdown`. A `quit`/`exit` line in a console-run script ends
  the console and the script run the same way; runs already
  started on the service continue without it.
- **It survives the service.** When the connection drops — the
  service exited, restarted, or the network blinked — the console
  stays open: it reports the disconnect once and retries the
  connection every few seconds, reporting once more when it
  reconnects. A service that comes back on the same port is picked
  up automatically; bouncing the service does not cost the
  operator their console.
- **`--exit-on-disconnect`** restores the plainer behavior: the
  console exits when the connection drops.
- **A reconnect is a new session.** The old session's leases and
  selection are gone, and the console says so. If a device was
  selected, the console re-issues `select` for that name once
  reconnected; leases are never silently re-taken.
- **Nothing queues while disconnected.** A command entered during
  an outage triggers an immediate reconnect attempt; if the service
  is still unreachable the command fails as not-connected and is
  not sent later.

### 15.4 Activity (protocol §5.13)

Each device carries at most one **activity** — the status word
and description its holding session has set to say what its work
on the device is (`Debugging`, "Narrowing down why SchedulerInit
crashed here"). Implementation-side, it is runtime state held
with the device, beside the `on-disconnect` policy (§15.2):

- Stored as (owning session, status word, description, time set).
  Never persisted, never written to `device.txt`, never part of a
  run record — when the lab stops, every activity is gone.
- Set and clear go through the ordinary lease check: the issuing
  session must hold the device, exactly as for any mutating
  command. There is no separate permission.
- Cleared automatically when the owning session disconnects
  (the same moment its ownership drops, §15.2),
  and at teardown. Run completion does not clear it.
- Set/clear raises the protocol §7 feedback event, so followers
  — the interactive console above all — see the change as it
  happens; a client that connects later reads the current
  activity from `status` / `list devices` / `show`.
- The `LabClient` surface carries it as a method pair
  (`SetActivity` / `ClearActivity`) beside the other execution
  commands, so a programmatic caller (an AI driving a debugging
  session) sets its activity the same way a human's client does.

### 15.5 The interactive console client

`-interactive` is the executable's full-screen client: a live,
colored view of the whole lab — every registered device with its
state, active run, and activity (§15.4) — over the serial and lab
logs, sized to the terminal it runs in, driven by arrow keys,
single keys, and a `/` command line, and closed with Shift+Q.
It exists to *watch* the lab — including work another client
(Copilot, a script) is driving — and to intervene by hand.

This spec fixes only its contract with the rest of the lab:

- It is a client of the protocol, built on `LabClient` — never
  on a raw socket — so it receives the multiplexed command,
  serial, and feedback streams the client library already
  brokers. It adds no protocol commands and no lab-side state of
  its own beyond its ordinary session (selection, leases,
  follows).
- It never starts, stops, or reconfigures the service; its
  connection behavior (startup wait, survive-and-reconnect, a
  reconnect is a new session) is the console's (§15.3), minus
  `--script` and `--exit-on-disconnect`, which it does not take.
- Everything else — layout, panes, keys, filters, colors,
  scrollback — is specified in its own document,
  `MOSA-Lab-Interactive-Console-Spec.md`, which changes on its
  own cadence.

## 16. Process supervision and crash reconciliation

### 16.1 Children

The lab tracks every process it starts (QEMU instances above all):
PID, start time, full command line, QMP socket path, owning run/device.

### 16.2 Supervision

- Children are started inside OS containment where available (Windows
  job object with kill-on-job-close; process group on Linux and
  macOS).
- The lab watches its children for its whole lifetime. A child that
  exits unexpectedly during a run fails that run at its current stage
  with `detail=child-exited`; outside a run, the exit is reported to
  the device's owner as a `child-exited` feedback event (protocol
  §7) and that is all. **The lab never restarts a child on its own**: the device is left off and commandable, its
  run record and serial log complete, and the decision to restart it
  — resend `run`, `power on`, or do something else entirely —
  belongs to the client. A hung child at teardown is asked to quit
  (QMP), then killed.

### 16.3 Reconciliation at startup

**The instance record is the anchor.** At startup the lab writes
`<home>/instance.txt` (key=value, at the home root): its instance
ID, port, lab PID and
start time, plus a child table (device, child PID, recorded start
time, QMP socket/pidfile paths), updated as children come and go.
The record doubles as the **home lock**: a lab refuses to start on a
home whose record names a *live* instance (PID alive and start time
matching), failing with an error naming that instance and its port.
A record whose instance is *not* live is stale — a crash remnant,
not a lock — and startup proceeds to reconciliation:

If a previous lab on this home died without teardown, its records
remain. Before accepting work, a starting lab examines them:

- For each recorded child: it is treated as the lab's orphan **only if
  several independent signals agree** — the PID is alive, **and** its
  start time matches the record, **and** its pidfile inside this home
  names the PID (the pidfile is QEMU's own writing), **and** its
  command line contains the lab's markers (the dead instance's ID in
  `-name`, paths inside this home). Shutdown is a QMP quit when a
  channel answers, else SIGTERM, and a kill only for a child that
  ignores both. *(Refined during the build: an earlier draft also
  required "the QMP socket answers" as an identification signal —
  unsatisfiable for a genuine orphan, because the lab's QMP is a
  connection QEMU made* to *the lab, so the channel dies with the
  lab. The command line's instance marker is the stronger proof.)*
- **A matching PID alone is never sufficient to kill a process.** PIDs
  are reused; on any disagreement or unverifiable signal, the lab does
  **not** kill: it logs the stale record, reports it as lab feedback,
  clears the record, and moves on.
- Devices the records show as left powered are powered down via their
  power method, unless a fresh registration in this session says
  otherwise.
- Run records (§10.5) are written in two phases — created at run start
  with `state=RUNNING`, completed at the end — so a record still
  reading `RUNNING` at startup belongs to a run the dead lab never
  finished: reconciliation closes it as `ABORTED (lab died)`.
- On a clean teardown, `instance.txt` is deleted; it exists on disk
  only while a lab lives, or where one died.
- Reconciliation findings are reported on the console before readiness.

## 17. Configuration sources

### 17.1 Commands

The command set (§8) is the primary configuration interface; a script
is a non-interactive client issuing the same lines.

### 17.2 Scripts

- A script is a text file of command lines (`#` comments allowed).
  Leading whitespace on a line — spaces and tabs — is trimmed
  before the line is classified or parsed, and trailing whitespace
  likewise; indentation in a script is purely cosmetic. Execution
  is sequential; an `ERR` aborts the script unless the line
  is prefixed with `?` (best-effort).
- `lab.script` in the home auto-runs at startup (§4.1 step 5).
- `--script <file>` hands a script to a console (§15.3), which runs
  it against the service — the bootstrap path for an empty home
  (CI: fresh temp home + a service + the job's console script = a
  configured lab).

### 17.3 No registry pull

There is no `load-registry` command. Configuration arrives only as
commands — issued directly, or in bulk by a script (§17.2), which is
the same thing at one remove: a folder of device definitions someone
wants to reuse is kept as the script that registers them. A separate
declarative registry format, and the reconciliation rules it would
need, were dropped as a second configuration system the lab does not
need.

### 17.4 Script variables

Scripts may use variables. Substitution is performed by the script
runner, textually, before a line is parsed; the wire protocol has
no variables, and a client that sends `@name` literally sends it
literally.

- **References:** `@name` anywhere in a line — inside quotes, as a
  whole value, or as a command's free-form tail — is replaced by the
  variable's value. Names are letters, digits, `-` and `_`, starting
  with a letter; matching is case-sensitive and takes the longest
  run of name characters. `@@` yields a literal `@`; an `@` not
  followed by a name character is literal.
- **Assignment:** a line of the form `@name = <value>` (spaces
  around `=` optional) assigns and issues no command. The value is
  the rest of the line, trimmed, with the right-hand side fully
  substituted at that line: assignment is a snapshot, not a live
  binding. A later assignment to the same script-set name replaces
  the earlier value.
- **Passed-in values:** `--set name=value` (repeatable) on the
  console command line seeds the handed `--script`'s environment. A
  passed-in value wins: an in-script assignment to a passed-in name
  has no effect — in-script assignments are defaults. `lab.script`
  runs with the globals only.
- **Undefined variables:** a reference to a variable that has no
  value stops the script as a script error (exit 2), with the
  failure logged naming the variable and the line.
- **Globals:** the runner predefines read-only variables; an
  assignment naming a global stops the script the same way.
  - `@home` — the lab's home folder path.
  - `@scriptdir` — the folder containing the script being run.
  - `@instance` — the lab's instance ID.
  - `@port` — the lab's command port.
  - `@sequence` — a per-script-run counter starting at 1: each
    reference yields its current value in decimal, then increments
    it. Two references on one line yield two successive values.
  - `@random-mac` — a fresh random MAC on each reference, in the
    lab's text form (lowercase hex, dash-separated), drawn from the
    QEMU `52:54:00` block and re-drawn until it matches no currently
    registered device — for throwaway registrations that need a
    unique MAC without bookkeeping (`mac=@random-mac`). Snapshot it
    (`@m = @random-mac`) when one value is needed more than once.
  - `@date` — the current date at the moment of reference, lab-host
    local time, `YYYY-MM-DD`.
  - `@time` — the current time at the moment of reference, lab-host
    local time, `HH-MM-SS` (24-hour; dashes, so the value is safe
    in file names).

### 17.5 Script delays

A script line of the form `delay <value>` pauses the script; it is
a runner directive like an assignment (§17.4), never sent on the
wire — a client sending `delay` as a command gets
`unknown-command`.

- **Grammar:** the value is one or more `<number><unit>` groups —
  `10s`, `1m`, `2h`, `1m30s`. Units are `s` (seconds), `m`
  (minutes), `h` (hours); integers only; a bare number means
  seconds. Substitution (§17.4) applies first, so `delay @pause`
  works.
- **Keepalive:** a delay makes the script's session look idle to
  the lab. Ownership does not lapse (§15.2), so no keepalive is
  needed to hold devices; during any delay longer than a minute
  the runner still issues a lightweight command (a `show lab`
  read) roughly once a minute, so a dead connection is detected
  during the delay rather than after it.

## 18. Errors

Error codes (the `<code>` of §7.2) include at least:

```
unknown-device   device-busy      power-busy      absent
platform-mismatch
unknown-image    bad-checks       bad-command     bad-block
stage-failed     timeout          child-exited    token-unknown
not-staged
```

Every `ERR` carries a human-readable message after the code. Lab-level
internal errors are reported as `ERR internal <detail>` and logged with
a stack trace in the home's lab log; they never terminate the lab
process except at startup (§4.1) or when teardown itself is requested.

## 19. Logging

- The lab's own log is `<home>/lab.log` — a single file at the home
  root, recreated at each startup (the home lock, §16.3, means only
  one lab ever writes it at a time) — covering lab-level events,
  reconciliation, unowned events, and protocol errors. Each device's
  `runs/` folder holds its per-run records.
- Serial capture files are exact bytes (§12.2). All other logs are
  text, timestamped in the lab host's local time with offset.

## 20. Acceptance criteria (v1)

1. **Trivial case:** on a clean machine, `lab --home <tmp> --port <p>`
   plus a short script registers one QEMU device, stages a built MOSA
   test image, runs it, and returns the correct PASS/FAIL verdict with
   a complete `serial.log` — the Launcher-equivalent flow with no
   physical hardware.
2. **Physical PXE run:** a registered OptiPlex boots via the lab's
   proxyDHCP/TFTP, its serial is captured from before power-on, checks
   validate, and the device is powered down afterward — including when
   the run is aborted mid-boot.
3. **Two-client isolation:** two clients run two different devices
   concurrently; neither receives the other's feedback or serial; a
   cross-request for a leased device returns `device-busy` with no
   holder information.
4. **Talk-back:** a booted OS presenting its token is bound to its run;
   the same OS presenting the previous run's token is logged as
   unowned and bound to nothing.
5. **Crash recovery:** the lab is killed -9 mid-run with a QEMU device
   active; on the next startup on the same home, the orphaned QEMU is
   identified by all signals and shut down — and a decoy process that
   merely reuses a recorded PID is left running.
6. **Pristine image:** after any number of runs, every filed image
   is untouched (the lab never opens it for writing); instance copies
   match the manifest's file list by name and size, with
   `limine.conf` as their only difference.
7. **Teardown totality:** after `shutdown` (and after SIGINT), no lab
   child process survives, no device remains powered by the lab, and
   all lab ports are free (a second lab can immediately bind the same
   port).
8. **Debug connectivity:** a QEMU device with `qemu-gdb=auto` launches
   with its GDB stub reachable at the endpoint `show` reports, and a
   `qmp` passthrough command (e.g. `info registers` on a stopped
   guest) returns the monitor's reply.
9. **Three host platforms:** criterion 1 (the trivial case) passes
   with the lab running on Windows, on Linux, and on macOS
   (§21).

## 21. Repo form: Mosa.Tool.Lab

The lab is a MOSA repo tool, following the repo's established
Tool/Utility split (the Launcher pattern):

```
Source/
  Mosa.Tool.Lab/              exe — thin shell: Program.cs, argument
                              parsing, console display (the
                              Mosa.Tool.Launcher.Console pattern)
  Mosa.Utility.Lab/           the engine: protocol, devices, runs,
                              image/instance handling, supervision (everything in
                              §4–§20 lives here)
  Mosa.Utility.Lab.xUnit/     the §20 acceptance criteria as tests
```

**Host platforms: Windows, Linux, and macOS —
in v1.** The lab is .NET and QEMU exists on all three, and the
current Launcher already runs on macOS; process invocation is the
main variance, and it is small. The platform-varying parts are
isolated by design: child containment (§16.2 — job object on
Windows, process groups on Linux/macOS), serial device naming
(`COM3` vs `/dev/tty.*` vs `/dev/cu.*` — data in `device.txt`,
not code), and QEMU executable discovery (§11.1). Nothing else in
the engine may assume a host OS.

### 21.1 Code provenance: copy in, don't call into

The lab is self-contained. Code it needs from the existing tools is
**copied into `Mosa.Utility.Lab` and built new there — the lab does
not project-reference `Mosa.Utility.HardwareDebugger`,
`Mosa.Utility.Launcher`, or `Mosa.Utility.UnitTests`.** Rationale:
those tools are what the lab eventually replaces (§21.2); at the end
they are discarded, and the lab must not be left referencing discarded
projects. Copied files keep the repo license header and gain a
one-line provenance comment naming their source file.

| Lab need | Copied from |
| --- | --- |
| proxyDHCP, TFTP, serial bridge/monitor, Wake-on-LAN, ARP probe, Pi boot bundle, physical session handling | `Mosa.Utility.HardwareDebugger` (ProxyDhcpServer, TftpServer, SerialBridge, SerialMonitor, WakeOnLan, ArpProbe, RaspberryPiBootBundle, PhysicalUnitTestSession) |
| Checks-file validation (the grammar of §10.4) | `Mosa.Utility.Launcher` — `SerialLogValidation` + `CheckOptions` |
| QEMU process construction | `Mosa.Utility.Launcher` — `BaseLauncher` / `Starter` |
| QMP client | `Mosa.Utility.UnitTests` — `QemuBootMonitor` |

**Exceptions — referenced, not copied** (these are living platform
libraries, not tools being replaced):

| Lab need | Referenced project |
| --- | --- |
| In-place `limine.conf` update (§13.2) | `Mosa.Utility.BootImage` + `Mosa.Utility.FileSystem` |

Consequences:

- The lab's own new code is the parts with no repo precedent: the
  command protocol (§7 and the protocol specification), sessions/leases
  (§15), the run state machine as a service (§10), the home-folder
  registry (§5), images/instance (§13), supervision/reconciliation (§16), and
  the connect-back/token (§14) — plus the copied components above,
  generalized inside the Lab project where their original
  single-target shape fights the design (the HardwareDebugger's
  one-serial-port / shared-switch assumptions are the known cases).
- After the copy, the originals and the lab evolve independently; no
  fix is owed in either direction. When the old tools are discarded,
  nothing in the lab breaks.
- **The HardwareDebugger has since been discarded:**
  `Mosa.Tool.HardwareDebugger` and `Mosa.Utility.HardwareDebugger`
  are removed from the repo, with their test project
  (`Mosa.Utility.UnitTests.xUnit`). As designed above, nothing in
  the lab referenced them, so nothing in the lab changed; the
  provenance table is the record of where the copied code came
  from. The lab's one integration surface is the Composer
  (Composer integration specification §5).

### 21.2 What the repo form changes

- **Invocation:** `Mosa.Tool.Lab --home <folder> --port <n> …`. The
  bare `lab` in this spec is shorthand for the tool.
- **Build/CI:** the tool builds with the repo (net10.0) and ships with
  it. The GitHub flow of §14 becomes: build job builds the solution →
  a test job runs `Mosa.Tool.Lab` on the just-built images → verdict.
  No separate distribution or versioning for the lab.
- **The home folder is unchanged.** It is the lab's runtime registry
  (§5), not a repo/settings concept.
- **No MosaSettings.** The lab does not use `MosaSettings`; its major
  inputs are the **home folder** and the **port**, plus the **optional
  script** (§4.1). Other configuration arrives through the protocol or
  lives in the home. It shares QEMU executable discovery from
  `Mosa.Utility.Configuration` with the launcher; `qemu-exe` in
  `device.txt` optionally overrides discovery (§11.1).
- **Launcher relationship sharpens:** same repo, shared utility
  code — the Launcher's launch/capture/validate responsibilities can
  migrate onto `Mosa.Utility.Lab` incrementally, with the Launcher UI
  becoming a client of the lab protocol when that migration happens.
- **Conventions:** repo file headers, naming, and build rules apply to
  all new code; new projects are added to the solution like the other
  Tool/Utility pairs.

## 22. Deferred and open items

### Version roadmap (as talked through, 2026-12-29)

Provisional plan name: **"Plan 99"** — a
talking label only. The roadmap is **not integrated** into the
MOSA plans yet, at the direction; it lives here and in the
design record until he says to integrate it.

- **v1** — the lab itself, first build (there is no v0; the
  QEMU-only increment was dropped): `Mosa.Tool.Lab` +
  `Mosa.Utility.Lab`, home-as-registry, protocol 1, physical PXE
  and QEMU devices, runs with checks, leases, reconciliation,
  per-device images, the `Lab`/`LabClient` client surface with
  live serial streaming, QEMU debug connectivity (§11.5), and
  `LabClient` stream multiplexing (classes doc, client surface).
- **v1.5** — integration: the Launcher migrates onto the lab
  first, then the Unit Test Engine — MosaSettings translation,
  a flag-compatible console shim, copied code frozen at the
  source. Breaking the legacy emulator paths during the migration
  is acceptable.
- **v2** — builder-composed images: the lab hands the manifest
  and its `limine.conf` to the MOSA image builder, which builds
  the device's image from scratch (§13); the lab-side file-system
  layout uses the command-script format (§13.3);
  and image retrieval — a client can request
  a copy of a device's image back out of the lab (the
  offloaded-builder and SD-card cases).
- **v2.5** — VMware and VirtualBox device kinds; Bochs (very low
  priority); possibly lab-side unit-test protocol awareness
  (benefits unproven; must not slow the serial stream).
- **v4** — the image/system builder as a module: the composition pipeline of §13.3 — packages
  in, merged image out — is a module in its own right, not a
  lab feature. Another app must be able to execute the
  pipeline without bringing up any lab services (no home, no
  port, no instance); the lab is one consumer of the module,
  a standalone builder app would be another. Until v4, the
  constraint this imposes is on how the composition code is
  written as it grows: the composer takes a script (or the
  standard assumptions), source folders, and an output path,
  and returns an image plus a build report — it does not know
  about devices, homes, filing, or manifests. Lab filing is
  a caller of the composer, never a part of it.

- ~~The lease inactivity definition~~ — **superseded** by the ownership model (§15.2): a lease no
  longer lives on activity or on being the session's selected target.
- **Lease model: settled — ownership** (§15.2): a device is owned by the session that registered
  it, or that first mutates an unowned device; ownership is connection-lifetime, with no
  inactivity lapse and no selection-hold; observation never owns.
- **Retention / home teardown policy: settled —
  auto-prune** (§4.3): last N runs per device (N defaults to 1);
  images are not pruned — a device's one current image is replaced
  at filing time (§13.1). The lab's log is a single `lab.log` at
  the home root, recreated at each startup — only one service
  owns a home at a time (the home lock, §16.3), so there are no
  per-instance logs; the log is not pruned.
  Process teardown
  (§4.2) was already total. The inbox folder was dropped the same
  day: images are filed by path, by command (§5, protocol §4.1).
- V2 manifest schema details beyond §13.3's shape — to be fixed
  when v2 is scheduled. The format question is settled: a command script (§13.3) carries both the image
  specification (size, boot kind, boot sector, partitions) and the
  per-partition file layout; the §13.3 text manifest stands as the
  earlier description of the same information. §13.3 was
  approved as written, including `set boot none`, on
  2026-12-29.
- **Interactive debugging sessions (AI-driven) — considerations
  noted; the debug-connection coordination is
  **v1 scope** (§11.5).** An AI debugging a
  guest ("why is this not working?") needs a third mode besides
  runs and casual hand-work: a long-lived session on one device —
  lease held, primitives only (power, reset, send, follow, file,
  stage), no verdict, no run timeout, cheap file→stage→reset
  iteration, with `run` reserved for verifying a fix. Gaps this
  exposes in the current spec: (a) serial capture is filed only
  during runs (§12.2) — a debug session wants a transcript;
  (b) no QMP monitor passthrough, which is how an AI inspects a
  hung guest (registers, memory, stop/cont) — QEMU's GDB stub is
  the alternative surface (Mosa.Tool.Debugger's territory).
  The debug-connection coordination itself is settled as **v1**
  (§11.5); what remains open here is the session shape around it
  (transcript, snapshot resets);
  (c) QEMU snapshot/overlay boots would make reset an instant
  return to a pristine guest; (d) display — the launch-time
  `qemu-display` choice supports headless or local graphics as
  described in §11.1–11.2. Assigning and publishing a VNC port
  remains a possible extension. Even headless is not blind:
  QMP `screendump` through the §5.11
  passthrough grabs the current frame as an image on demand,
  which is how an AI "sees" the screen (e.g. verifying a GUI
  reached its desktop). The lab stays the dumb pipe and
  the AI brings the hypotheses; what the lab owes the session is
  fidelity, cheap resets, complete transcripts, and crash events
  delivered without polling (§16.2 already does the last).
- **Image retrieval — a client can request a copy of a device's
  image out of the lab: v2.** Filing is
  one-way today (client → lab); the reverse arrives with v2,
  whose builder-composition is what creates the need: if the
  builder is offloaded to the lab, the client needs the built
  image back — e.g. to write it to an SD card for a Pi. Shape: a
  download command mirroring `file`'s upload in reverse (the
  device's filed image — original artifact, or the loose set —
  returned as counted data blocks, kind=image/file), designed
  with v2.
- **V2.5 — possible lab-side unit-test protocol awareness.**
  Background: the serial unit-test protocol is small and chatty —
  the host sends tiny request packets ("run test N, with these
  parameters", a few bytes each) and the guest streams back small
  response packets (test number + result), with **no
  acknowledgement**: both sides send as fast as they can, and if
  the VM crashes the host must resend every test it has no result
  for, which can be a lot. **Until v2.5 the lab knows none of
  this**: it is an opaque pipe — data in, data out, VM death
  reported, recovery decisions left to the Unit Test Engine. At
  v2.5 the lab *may* learn the protocol, so a controller could
  issue test requests in its own terms and receive results in its
  own form, with the lab translating to and from the guest's raw
  packet format in both directions. Whether that earns its
  complexity is undecided — the unit test system is the only
  high-traffic user (everything else is start/power-on and the
  rare memory read). Any such awareness must keep the raw stream
  as fast as it is today.
- **V1.5 — integration:** after v1 ships, the
  existing **unit test runner** (`Mosa.Utility.UnitTests`) and the
  **Launcher** migrate onto the lab first; everything else follows.
  Designed-in-advance constraints so the migration is a driver
  change, not a redesign (see `lab-controller-classes.md`,
  "Integration constraints"): the engine is embeddable (no console,
  no process exit inside `Mosa.Utility.Lab`); batch exit codes are
  CI-shaped (0/1/2); drivers read results from run records on disk
  or the protocol, never from lab internals. Open at migration time:
  the MosaSettings → device.txt/run-args translation table, and a
  flag-compatible console shim so CI switches in one step. Clients
  integrate two ways over one API: in-process
  (`new Lab()` — the engine facade, for same-process drivers) or
  through a helper client library (`LabClient`, the protocol as
  methods, for separate processes/machines); both share the §18
  error vocabulary as their exception contract
  (`lab-controller-classes.md`, "The client surface"). The
  migration order is **Launcher first, then the Unit Test Engine**. One hard requirement the second migrant
  brings, already designed into the v1 client surface: the Unit
  Test Engine needs **live serial streaming** (it parses results
  as the guest emits them); post-run `serial.log` reading is not
  sufficient for it. The Launcher's non-QEMU emulators are later
  device kinds, not v1.5 work: **VMware and VirtualBox are
  v2.5**, and **Bochs is v2.5 too but very low priority**. Until their versions land, their Launcher paths
  stay legacy — and **breaking them for a while during the
  migration is explicitly acceptable**: the
  v1.5 migration does not have to keep the Bochs/VMware/VirtualBox
  paths working while the QEMU and physical paths move.
