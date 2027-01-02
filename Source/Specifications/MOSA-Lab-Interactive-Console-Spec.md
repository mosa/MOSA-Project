# MOSA Lab — Interactive Console Specification

The interactive console is `Mosa.Tool.Lab`'s full-screen client,
started with `-interactive`. It is a live view of the whole lab —
every registered device, what it is doing, and what the work on
it is *for* — that a human can also drive. It exists above all to
**watch**: a debugging or testing session driven by another
client (Copilot, a script, the unit-test engine) is fully visible
here as it happens, and the operator can intervene by hand at
any moment.

This document is the console's own spec. It is expected to
change more often than the Lab's implementation and protocol
specs, and it changes alone: the screen, keys, and colors defined
here are this client's concern only. The console introduces **no
protocol commands**; everything it shows and does travels over
the protocol as specified in
`MOSA-Lab-Controller-Protocol-Spec.md`, and its contract with the
lab (client only, built on `LabClient`, connection behavior) is
fixed in `MOSA-Lab-Controller-Implementation-Spec.md` §4.1 and
§15.5. Where this document and the protocol disagree, the
protocol governs what crosses the wire and this document governs
what appears on the screen.

## 1. Invocation and session

```
lab -interactive [--host <host>] [--port <tcp-port>]
```

- Defaults are the general lab: host `localhost`, port `4100`.
- The console is a client only. It never starts, stops, or
  reconfigures a service, and it takes no `--script` and no
  `--exit-on-disconnect`.
- Startup wait and reconnect behavior are the console client's
  (implementation spec §15.3): at least 5 seconds for a service
  to answer at startup; on a dropped connection the screen stays
  up, shows the lab as disconnected, retries every few seconds,
  and picks the service back up when it returns. A reconnect is
  a new session — selection and follows are re-established as
  §15.3 provides, leases are never silently re-taken — and the
  header (§3.1) says so while it lasts.
- Several interactive consoles may watch the same lab at once.
  Each is an ordinary session with its own selection; nothing
  about one console's screen is visible to another.
- Exit code: 0 on a normal quit (§6.3), 1 when no service ever
  answered at startup. A human session carries no run verdict.

## 2. Data — what the screen is built from

The console holds no lab state of its own. Its picture of the
lab is assembled from, and kept current by:

- `status` and `list devices` (protocol §9.1, §3.4) — the device
  list, device states, active runs and their owners, and each
  device's activity. Read at connect and reconnect, and refreshed
  approximately every 2.5 seconds while the session worker and
  service are responsive. QEMU power is included in `status`.
- Feedback events (protocol §7) — run stage changes, power
  actions, check results, child exits, and activity set/cleared
  events update the screen as they happen. The console follows
  every registered device (`follow`, protocol §5.8) so it
  receives events for work it did not start; following is not
  mutating and takes no lease.
- `device-changed` events (protocol §7) — the registry changed
  under the console: a device was registered, unregistered,
  enabled, disabled, or reconfigured by any client. The console
  answers with the same re-read it does on reconnect — `status`
  and `list devices` — following a newly registered device,
  dropping an unregistered one (its scrollback goes with it),
  and keeping the selection on the same device when it remains.
- Serial streams (protocol §5.9) — the console sets `text` mode
  for the selected device (§5) and `milestones` for the rest:
  other devices contribute their events to the lab log pane, not
  their raw serial.
- `log` (protocol §9.4) — a newly selected device's current or
  latest run log seeds its serial pane, so selecting a device
  mid-run shows what it printed before the selection, not only
  what it prints next.

Whose work a run is: `status` reports `owner=this|other` and
nothing more about another client. The screen therefore shows
*that* a run is another client's, and the device's activity
(protocol §5.13) — set by that client — says what the work is.
The console never guesses a caller's identity beyond this.

## 3. Screen layout

The screen is the terminal: its dimensions are the console
window's current dimensions, re-read on every resize, and the
layout is recomputed to fit. There is no fixed size and no
scrolling of the screen as a whole. Top to bottom:

### 3.1 Header (1 line)

```
MOSA Lab — <host>:<port> · instance <id> · ● connected
```

The lab's host, port, and instance ID from the greeting, and the
connection state: `connected`, or `disconnected — retrying`
while a reconnect is in progress.

### 3.2 Devices pane (pinned)

Every device admitted by the current filter (§4.2), one entry
each, in registration order. The pane is **pinned**: it does not
move, shrink away, or scroll off no matter how much serial or
log output arrives below it. If the filtered list is taller than
the pane's share of the screen, the pane scrolls internally
around the selection and shows how many entries are above/below;
the serial pane (§3.3) receives the remaining height.

One entry is two lines at most:

```
▸ optiplex-790   running 1m 2s  run 12 · other · mosa-x64-Default.img
    Debugging — Narrowing down why SchedulerInit crashed here
  optiplex-780   off
  qemu-x64-01    idle · mosa-x64-Default.img · gdb :1234
```

- Line 1: selection marker (`▸`), name, device state
  (`running`, `idle`, `off`, `starting`, `stopping`, `staged`,
  `absent`, `disabled`, `failed` — the last is the device's most
  recent run's verdict, shown until its next run starts). The
  state occupies a **fixed-width column** — the width of the
  longest state word — padded on every row, so the duration and
  filename that follow begin in the same column on every row
  (a row with no duration leaves its column blank). Then,
  while a power episode is live (protocol §5.4), the **power-on
  duration**: the elapsed time since `power-since`, formatted
  compactly — `5s` under a minute, `1m 2s` under an hour,
  `1h 4m` under a day, `1d 2h` beyond — ticking locally from the
  reported instant (the console's tick issues no commands, §2).
  During `starting` it is the start's age, so a slow start is
  visible as a counting number, not a static word. Then, when a
  run is active, `run <id> · <this|other>`, and the filed image
  as its full filename, extension included (e.g.
  `mosa-x64-Default.img`) — bare, with no `image` label. A QEMU
  device with a GDB endpoint shows it (`gdb :<port>`, from
  `show`).
- Line 2, only while an activity is set on the device: the
  activity status word and description (protocol §5.13),
  indented under the device. No activity, no second line.
- A device whose state changed since the last redraw is drawn
  bold until the next change elsewhere — the peripheral cue that
  something just happened while the operator was reading serial.

### 3.3 Serial pane

The selected device's serial output, as text, newest at the
bottom, following live unless scrolled (§5). Its header names
the device and run and its follow state:

```
SERIAL — optiplex-790 · run 12 · live
SERIAL — optiplex-790 · run 12 · scrolled up · 14 new lines
```

Serial lines are the guest's text as received. The pane holds a
scrollback of at least the current run's full output; switching
devices keeps each recently viewed device's scrollback for the
session, so returning to a device returns to its output.

### 3.4 Lab log pane

A short strip (3 lines by default) of lab-level traffic, newest
at the bottom: feedback events for all devices (stage changes,
power actions, check results, activity changes), the replies to
the operator's own commands, and errors. This pane is where a
command's `OK`/`ERR` lands — never interleaved into the serial
pane, which stays pure guest text. Lines carry the device name
when they are about one device.

### 3.5 Command line and key strip (bottom, 2 lines)

The command line (§6.2) — empty and idle except while a command
is being typed — and under it the key strip, which has two
parts: the selected device's name, then the shortcuts. The name
is drawn in cyan/blue (the selection color, §7), plain — no
letters lit inside it; it is a label, not part of the legend.
All highlighting lives in the shortcuts, where every device key
(§6.2) and global key appears: if the key's letter appears in
its action word, the strip shows just the word with that letter
bright in place (its first occurrence) — on with the `o`
bright, off with the `f` bright, cycle with the `y` bright,
shutdown with the `d` bright, quit with the `q` bright — with
no key prefix and no colon. Only a key whose letter does not
appear in its word takes the `<key>:<Action>` form, key
character bright (`x:Reset`, `?:Help`, `/:Command`,
`Tab:Pane`). Items in the strip are separated by a
single space — no separator characters — to keep it compact. The strip
is a reminder, not a menu; it changes with
context (a command being typed replaces it with the command-mode
hints, §6.2), and with no device selected it shows the global
keys alone.

## 4. Selection and filters

### 4.1 Selection

Exactly one device is selected whenever the filtered list is
non-empty. The selected device is the console's session target:
selecting a device in the list issues `select` (protocol §2.5),
and the serial pane shows that device. Moving the selection
never starts, stops, or leases anything by itself beyond what
`select` itself does (implementation spec §15.2).

### 4.2 Filters

The device filter cycles with `←` / `→`:

```
all → running → leased → free → absent+disabled → all …
```

`all` is every registered device. The pane header always names
the active filter and the count it admits (`filter: all · 6
registered`, `filter: running · 2 of 6`), so a filtered list is
never mistaken for the whole lab. If the selected device falls
out of the new filter, the selection moves to the first device
the filter admits; if it admits none, the pane shows the filter
and `no devices`, and the serial pane keeps the last device it
showed.

## 5. Serial behavior

- The selected device's serial is followed live by default:
  output appends at the bottom and the view tracks it.
- `PgUp` / `PgDn` and `↑` / `↓` while the serial pane has focus
  (§6.1) scroll the scrollback. Scrolling up **pauses follow**:
  new output accumulates, the header counts it (`14 new
  lines`), and the view does not move. Scrolling to the bottom
  (or `End`) resumes follow and the count clears.
- Selecting another device switches the pane to that device,
  following live at its bottom.
- Serial arrives as protocol data blocks and is rendered as
  text (protocol §5.9 `text` mode). Guest bytes that are not
  printable render as the protocol's `\xNN` escapes; the console
  does not interpret guest escape sequences.

## 6. Keys and commands

The console is not primarily driven by single keys — navigation
and observation are the primary mode, keys issue the common
commands against the selected device, and the full protocol is
one `/` away. No mouse input is used.

### 6.1 Focus and navigation

Two panes take the arrow keys: **devices** (the default) and
**serial**. `Tab` moves focus between them; the focused pane's
header is drawn in the accent color.

| Key | Devices focus | Serial focus |
| --- | --- | --- |
| `↑` / `↓` | Move the selection | Scroll the scrollback |
| `PgUp` / `PgDn` | Move the selection a page | Scroll a page |
| `Home` / `End` | First / last device in the filter | Top / resume live follow |
| `←` / `→` | Cycle the device filter (§4.2) | — |

### 6.2 Command keys (devices focus, no command open)

Each acts on the selected device immediately, with no Enter,
and its result appears in the lab log pane:

| Key | Action |
| --- | --- |
| `o` | `power on` |
| `f` | `power off` (immediate; the timed form is a `/` command) |
| `c` | `clone` the device under a derived name (below) |
| `w` | `wake` |
| `d` | Guest `shutdown` (protocol §5.6) |
| `b` | Guest `reboot` (protocol §5.6) |
| `x` | `reset` |
| `r` | `run` against the device's filed image (a repeat of the operator's last run on it, if any, as in protocol §11.2) |
| `a` | `abort` its active run |
| `s` | Refresh: re-read `status` and `list devices` |
| `y` | `power cycle` |

Guards, as in the trivial client (protocol §11.2): a bare
`shutdown` is never sent — `d` is the *guest* request and names
its device explicitly — and a key that needs a device does
nothing, with a note in the lab log pane, when the filtered
list is empty. Keys never act on a device another session holds
without the lab's own answer: the command is sent and the lab's
`device-busy` is shown, exactly as a typed command's would be.

**Cloning (`c`):** the console derives the clone's name from the
selected device's — the first of `<name>-1`, `<name>-2`, … that
no registered device uses — and sends `clone device=<name>
name=<derived>`; the clone joins the device list when its
`device-changed` event arrives, like any registration. If the
command still answers `already-registered` (a race with another
session), the console retries with the next suffix.

### 6.3 The `/` command line

- `/` opens the command line at the bottom and gives it the
  keyboard. Everything typed is one protocol command line,
  exactly as it would be typed in the `-console` client —
  aliases (§11.2 of the protocol) are *not* expanded here; the
  line goes on the wire as written.
- Editing is the line editor's: `←` / `→`, `Home` / `End`,
  backspace/delete. `↑` / `↓` walk this console's command
  history (every executed command, newest last), to re-run as-is
  or edit first. History is the client's own, kept per user in
  a file beside the client — never in the lab home — and is the
  same history the `-console` client's editor uses.
- `Enter` executes: the line is sent, the command line closes,
  and the reply lands in the lab log pane (a `run`'s streamed
  outcome follows the ordinary rules — serial in the serial
  pane, events in the log pane). `Esc` closes the line without
  sending.
- A command entered while disconnected follows §15.3 of the
  implementation spec: an immediate reconnect attempt, and
  `not-connected` in the log pane if the service is still
  unreachable. Nothing queues.

### 6.4 Quitting

**Shift+Q** quits the application. It is the only exit key:
lowercase `q` does nothing, and no device key is close to it.
Quitting disconnects the console's session — with the ordinary
consequences for its leases and any `on-disconnect` policies
(protocol §5.12) — and never sends `shutdown`; the service and
every run it is driving keep going. The terminal is restored
(cooked mode, cursor visible) on every exit path, including
errors.

## 7. Colors

Color carries state and source, not decoration. The palette is
the terminal's ANSI colors; the console sets foreground color
only, except for the selection highlight, which reverses the
device's line 1.

| Color | Meaning |
| --- | --- |
| Green | `running`; a `PASS` verdict; connected; the serial header's `live` indicator; `OK` replies in the log pane |
| Dim / gray | `off`, `idle`; the key strip; timestamps |
| Yellow | `staged`; `starting` and `stopping` power stages; `Debugging` activity; a paused (scrolled) serial follow; disconnected |
| Cyan / blue | `Testing` activity; the focused pane's header; the selection when not reversed; image names; device names in the log pane; the selected device's name in the key strip |
| Magenta | Another client's ownership (`other`); activity set/cleared events |
| Red | `failed` / `TIMEOUT` / `CRASH`; `ERR` replies; `child-exited` |

Activity status words outside the well-known set
(`Debugging`, `Testing`, `Building`) are drawn in yellow; the
word itself is always the caller's, displayed as given
(protocol §5.13).

**Serial levels.** Serial text is otherwise the terminal's
default foreground, with one exception: a line that carries
the guest's level marker — the `M<n> <level>` prefix form,
where `<level>` is `T`, `D`, `I`, `W`, or `E` — is colored by
that level. The marker letter carries the color and the line's
brightness follows the level: `T` (trace) gets a blue marker
and dim text, so trace volume recedes; `D` (debug) gets a blue
marker and default text; `I` (info) gets a green marker and
bright text; `W` gets yellow; `E` gets red, marker and text.
Lines without a recognized marker stay default foreground.
This is pattern coloring of the marker only — the console does
not interpret the guest's text beyond it, and check lines the
lab reports as events are still colored in the lab log pane,
not in the serial pane.

## 8. Implementation shape

- A new `InteractiveConsole` in `Mosa.Tool.Lab`, beside
  `ConnectClient`; `Program` dispatches `-interactive` to it.
  The `-console` and `connect` clients are untouched.
- Built on `LabClient` (`Mosa.Utility.Lab`), never a raw socket:
  commands, per-device serial streams, and feedback arrive over
  the client's multiplexed streams, and rendering consumes
  those — it does not parse wire lines.
- The engine boundary holds: nothing in `Mosa.Utility.Lab`
  knows this console exists, and the console contains no
  protocol logic beyond what `LabClient` exposes.
- Rendering is the console's own: raw terminal mode, a screen
  model (header / devices / serial / log / command / strip)
  laid out from the current terminal size, redrawn on state
  change, on new stream data, and once a second (for elapsed
  run times). No external TUI library.
- State worth testing without a terminal — the screen model,
  the filter cycle, the key dispatch table, the scrollback and
  follow/pause logic, the history — lives in testable classes
  under the console, and the xUnit suite covers it there; the
  raw-terminal shell is thin.

## 9. Acceptance criteria

1. Started against a running lab, the console shows every
   registered device within its filter, with state, active run,
   owner, and activity as the protocol reports them. Feedback
   updates the picture immediately, and periodic snapshots reconcile
   silent changes approximately every 2.5 seconds when responsive.
2. A run started by another client appears, progresses, and
   completes on screen, with its activity line appearing,
   updating, and clearing as that client sets it — without the
   operator pressing anything.
3. Serial from the selected device streams without disturbing
   the devices pane; scrolling up pauses follow and counts new
   lines; returning to the bottom resumes it.
4. Arrow keys select a device; `o` / `f` / `w` / `d` act on it
   and report in the lab log pane; `/` + a typed command +
   Enter executes it, and `↑` in the command line recalls it.
5. Resizing the terminal re-lays-out every pane to the new
   size with no artifacts and no loss of scrollback or history.
6. Killing the service leaves the console up showing
   `disconnected`; restarting the service reconnects it, with
   selection restored and leases not re-taken.
7. Shift+Q exits, restoring the terminal; lowercase `q` does
   not; the service and its runs are unaffected.

## 10. Non-goals

- Not a GUI and not a dashboard application; no mouse, no
  windows beyond the one terminal screen.
- No scripting and no batch mode — that is `-console --script`.
- No console-specific protocol commands; QEMU power is an optional
  field in the shared `status` response.
- No editing of device configuration beyond what a `/` command
  sends; registration and configuration forms are future work
  for this spec, if they ever belong here.
