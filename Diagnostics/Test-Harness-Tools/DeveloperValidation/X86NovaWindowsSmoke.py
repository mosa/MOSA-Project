# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Smoke-test an opt-in Nova Windows image.

Usage: python X86NovaWindowsSmoke.py QEMU IMAGE [--virtio] [--wallpaper NOVA.BMP] [--expect-error MESSAGE] [--benchmark]
Build IMAGE with -video -video-width 640 -video-height 480
-bootoptions serialdebug,novaui=windows.
"""

import json
from pathlib import Path
import re
import socket
import subprocess
import sys
import tempfile
import time


options = sys.argv[3:]
use_virtio = "--virtio" in options
if use_virtio:
    options.remove("--virtio")
benchmark = "--benchmark" in options
if benchmark:
    options.remove("--benchmark")
expect_error = None
if "--expect-error" in options:
    index = options.index("--expect-error")
    if index + 1 >= len(options):
        raise SystemExit(__doc__)
    expect_error = options[index + 1].encode()
    del options[index:index + 2]
if len(sys.argv) < 3 or (options and (len(options) != 2 or options[0] != "--wallpaper")):
    raise SystemExit(__doc__)

qemu, image = (Path(arg).resolve(strict=True) for arg in sys.argv[1:3])
wallpaper = Path(options[1]).resolve(strict=True).read_bytes() if options else None
with tempfile.TemporaryDirectory(prefix="mosa-nova-windows-") as temporary:
    directory = Path(temporary)
    serial = directory / "serial.log"
    screen = directory / "screen.ppm"
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        port = listener.getsockname()[1]
    graphics_args = ["-device", "virtio-vga"] if use_virtio else ["-vga", "std"]
    command = [str(qemu), "-L", str(qemu.parent), "-cpu", "qemu32,+sse4.1,abm,bmi1,bmi2,popcnt",
               "-m", "256", *graphics_args, "-drive", "file=" + str(image) + ",format=raw",
               "-snapshot", "-display", "none", "-serial", "file:" + str(serial),
               "-qmp", f"tcp:127.0.0.1:{port},server=on,wait=off", "-no-reboot", "-no-shutdown"]
    with subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE) as process:
        try:
            deadline = time.monotonic() + 120
            while time.monotonic() < deadline:
                output = serial.read_bytes() if serial.exists() else b""
                if b"##KILL##" in output or (not expect_error and b"*** HAL Abort ***" in output):
                    if expect_error and b"*** HAL Abort ***" in output and expect_error in output:
                        print("PASS: Nova Windows rejected the requested display configuration")
                        raise SystemExit(0)
                    raise RuntimeError("Nova failed: " + output.decode(errors="replace"))
                if b"Nova Windows desktop started." in output:
                    if expect_error:
                        raise RuntimeError("Nova started despite the expected configuration error")
                    expected_backend = b"Nova Windows display: VirtIO GPU." if use_virtio else b"Nova Windows display: Multiboot framebuffer."
                    if expected_backend not in output:
                        raise RuntimeError("Unexpected desktop display backend")
                    break
                if process.poll() is not None:
                    raise RuntimeError("QEMU exited early: " + process.stderr.read().decode(errors="replace"))
                time.sleep(0.1)
            else:
                raise RuntimeError("Timed out waiting for Nova: " + output.decode(errors="replace"))

            with socket.create_connection(("127.0.0.1", port), timeout=10) as connection:
                connection.settimeout(10)
                stream = connection.makefile("rwb", buffering=0)
                json.loads(stream.readline())

                def request(message):
                    stream.write((json.dumps(message) + "\n").encode())
                    while True:
                        reply = json.loads(stream.readline())
                        if "error" in reply:
                            raise RuntimeError(str(reply["error"]))
                        if "return" in reply:
                            return

                def capture():
                    request({"execute": "screendump", "arguments": {"filename": str(screen)}})
                    parts = screen.read_bytes().split(b"\n", 3)
                    if len(parts) != 4 or parts[:3] != [b"P6", b"640 480", b"255"]:
                        raise RuntimeError("Unexpected framebuffer capture")
                    return parts[3]

                request({"execute": "qmp_capabilities"})
                deadline = time.monotonic() + 30
                while True:
                    pixels = capture()
                    pixel = (470 * 640 + 300) * 3
                    dock = bytes((17, 26, 45))
                    if pixels[pixel:pixel + 3] == dock:
                        break
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Desktop did not present its taskbar")
                    time.sleep(0.2)
                before = pixels
                if wallpaper is not None:
                    for x, y in ((639, 100), (639, 440), (20, 18), (24, 18)):
                        source_x = 160 + x * 960 // 640
                        source_y = y * 720 // 480
                        source = int.from_bytes(wallpaper[10:14], "little") + (719 - source_y) * 1280 * 3 + source_x * 3
                        expected = bytes((wallpaper[source + 2], wallpaper[source + 1], wallpaper[source]))
                        if (x, y) == (24, 18):
                            expected = bytes(channel + (background * 31 + 127) // 255
                                             for channel, background in zip((42, 72, 121), expected))
                        point = (y * 640 + x) * 3
                        if pixels[point:point + 3] != expected:
                            raise RuntimeError("The screen-filling wallpaper pixel does not match NOVA.BMP")

                font_file = Path(__file__).resolve().parents[3] / "Source" / "Mosa.DeviceSystem" / "Fonts" / "ASC16Font.cs"
                font_data = re.search(r"private readonly byte\[\] buffer = \{([^}]+)\}", font_file.read_text()).group(1)
                glyphs = [int(value) for value in re.findall(r"\d+", font_data)]

                def has_text(image, text, x, y, background=bytes((16, 24, 32))):
                    for index, character in enumerate(text):
                        for row in range(16):
                            bits = glyphs[ord(character) * 16 + row]
                            for column in range(8):
                                point = ((y + row) * 640 + x + index * 8 + column) * 3
                                drawn = image[point:point + 3] != background
                                if drawn != bool(bits & (0x80 >> column)):
                                    return False
                    return True

                def type_command(command):
                    for character in command:
                        key = "spc" if character == " " else character
                        request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}]}})
                        time.sleep(0.08)
                    request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": "ret"}]}})
                    time.sleep(0.3)

                def check_report(command, heading, x=20, y=44):
                    type_command("clear")
                    type_command(command)
                    deadline = time.monotonic() + 15
                    while not has_text(capture(), heading, x, y + 16):
                        if time.monotonic() >= deadline:
                            image = capture()
                            lines = []
                            for line in range(24):
                                text = ""
                                for column in range(50):
                                    text += next((chr(character) for character in range(32, 127)
                                                 if has_text(image, chr(character), x + column * 8, y + line * 16)), "?")
                                lines.append(text)
                            raise RuntimeError(command + " did not render its diagnostic report in the selected terminal:\n" + "\n".join(lines)
                                               + "\n" + serial.read_text(errors="replace")[-2000:])
                        time.sleep(0.2)

                check_report("echo test", "Unknown command")
                check_report("read", "Unknown command")
                check_report("flood", "Unknown command")
                for command, heading in (("showthreads", "Active threads:"), ("showcpu", "CPUs:"),
                                         ("showisa", "ISA devices ("), ("showpci", "PCI devices ("),
                                         ("showservice", "Services ("), ("showdisks", "Disk controllers ("), ("showfs", "Partitions (")):
                    check_report(command, heading)
                if not any(has_text(capture(), "Reading File: This is a test file.", 20, 44 + row * 16) for row in range(24)):
                    raise RuntimeError("ShowFS did not read and display the packaged test file")
                type_command("clear")
                for key in ("h", "e", "l", "p", "ret"):
                    request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}]}})
                    time.sleep(0.15)
                deadline = time.monotonic() + 10
                while True:
                    pixels = capture()
                    changed = any(
                        pixels[(y * 640 + 20) * 3:(y * 640 + 300) * 3]
                        != before[(y * 640 + 20) * 3:(y * 640 + 300) * 3]
                        for y in range(92, 124))
                    if changed:
                        break
                    if time.monotonic() >= deadline:
                        raise RuntimeError("The help command did not update the terminal")
                    time.sleep(0.2)

                if benchmark:
                    for key in ("b", "e", "n", "c", "h", "ret"):
                        request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}]}})
                        time.sleep(0.15)
                    deadline = time.monotonic() + 180
                    saw_running = False
                    while True:
                        image = capture()
                        if any(has_text(image, "0123456789 native benchmark line", 20, 44 + row * 16) for row in range(23)):
                            raise RuntimeError("Synthetic benchmark text was displayed")
                        saw_running |= any(has_text(image, "Running terminal benchmark; please wait...", 20, 44 + row * 16)
                                           for row in range(23))
                        output = serial.read_bytes()
                        if b"Nova Windows benchmark complete" in output:
                            if not saw_running:
                                raise RuntimeError("Benchmark running message was not displayed")
                            break
                        if b"##KILL##" in output or b"*** HAL Abort ***" in output or process.poll() is not None:
                            raise RuntimeError("Nova benchmark failed: " + output.decode(errors="replace"))
                        if time.monotonic() >= deadline:
                            raise RuntimeError("Timed out waiting for the native benchmark")
                        time.sleep(0.2)
                    measurements = [[] for _ in range(8)]
                    for test, count in enumerate((100, 1000, 10000, 100000)):
                        matches = re.findall(rb"Nova Windows benchmark lines=" + str(count).encode()
                                             + rb" process_ticks=(\d+) raster_ticks=(\d+) compose_present_ticks=(\d+) frames=(\d+) glyphs=(\d+) copied_pixels=(\d+) dirty_regions=(\d+) framebuffer_bytes=(\d+) device_transfer_bytes=(\d+)", output)
                        if len(matches) != 3:
                            raise RuntimeError(f"Expected three native benchmark samples for {count} lines")
                        for match in matches:
                            values = [int(value) for value in match]
                            expected_transfer = 640 * 480 * 4 if use_virtio else values[7]
                            if values[3] != 1 or values[4] > 1920 or values[6] == 0 or values[7] == 0 or values[8] != expected_transfer:
                                raise RuntimeError(f"Unexpected native benchmark metrics for {count} lines: {values}")
                            measurements[test].append(values[0])
                            if test == 3:
                                measurements[4].append(values[1])
                                measurements[5].append(values[2])
                    frequency = re.search(rb"Nova Windows benchmark counter frequency: (\d+)", output)
                    scrolls = re.findall(rb"Nova Windows benchmark scrolls=100 incremental_ticks=(\d+) full_ticks=(\d+) incremental_glyphs=(\d+) full_glyphs=(\d+) copied_pixels=(\d+) pixel_match=(\d+)", output)
                    if frequency is None or len(scrolls) != 3 or any(int(scroll[5]) != 1 for scroll in scrolls):
                        raise RuntimeError("The native scrolling comparison failed")
                    measurements[6] = [int(scroll[0]) for scroll in scrolls]
                    measurements[7] = [int(scroll[1]) for scroll in scrolls]
                    names = ["Text write: 100 lines", "Text write: 1000 lines", "Text write: 10000 lines",
                             "Text write: 100000 lines", "Off-screen text draw: one frame", "Progress-frame display: one frame",
                             "Incremental scroll: 100 lines", "Full redraw scroll: 100 lines"]
                    expected = ["Terminal benchmarks: 3 runs per named test", "Best = fastest; Avg = mean; Worst = slowest."]
                    def milliseconds(ticks):
                        microseconds = ticks * 1000000 // int(frequency.group(1))
                        return f"{microseconds // 1000}.{microseconds % 1000:03d}"
                    for test, values in enumerate(measurements):
                        summary = re.search(rb"Nova Windows benchmark summary test=" + str(test).encode()
                                            + rb" samples=(\d+) best_ticks=(\d+) average_ticks=(\d+) worst_ticks=(\d+)", output)
                        stats = (3, min(values), sum(values) // 3, max(values))
                        if summary is None or tuple(map(int, summary.groups())) != stats:
                            raise RuntimeError(f"Incorrect best/average/worst for {names[test]}")
                        expected.extend([names[test], f"  Best {milliseconds(stats[1])}  Avg {milliseconds(stats[2])}  Worst {milliseconds(stats[3])} ms"])
                        print(summary.group().decode())
                    expected.extend(["Scroll image comparison: PASS", "Times in milliseconds; lower is better."])
                    deadline = time.monotonic() + 10
                    while True:
                        image = capture()
                        if any(all(has_text(image, line, 20, 44 + (start + row) * 16) for row, line in enumerate(expected))
                               for start in range(24 - len(expected) + 1)):
                            if not any(has_text(image, "> bench", 20, 44 + row * 16) for row in range(23)):
                                raise RuntimeError("Benchmark cleared previous terminal output")
                            break
                        if time.monotonic() >= deadline:
                            raise RuntimeError("Benchmark results did not match serial measurements in the terminal")
                        time.sleep(0.2)
                    print(frequency.group().decode())

                for key in ("c", "o", "n", "s", "o", "l", "e", "ret"):
                    request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}]}})
                    time.sleep(0.15)
                deadline = time.monotonic() + 10
                while True:
                    pixels = capture()
                    if any(bytes((85, 255, 85)) in pixels[(y * 640 + 20) * 3:(y * 640 + 500) * 3]
                           for y in range(44, 428)):
                        break
                    if time.monotonic() >= deadline:
                        raise RuntimeError("System console output did not reach the graphical terminal")
                    time.sleep(0.2)

                def move(dx, dy):
                    request({"execute": "input-send-event", "arguments": {"events": [
                        {"type": "rel", "data": {"axis": "x", "value": dx}},
                        {"type": "rel", "data": {"axis": "y", "value": dy}},
                    ]}})
                    time.sleep(0.4)

                def button(down, delay=0.25):
                    request({"execute": "input-send-event", "arguments": {"events": [
                        {"type": "btn", "data": {"button": "left", "down": down}}
                    ]}})
                    time.sleep(delay)

                def click(delay=0.25):
                    button(True, delay)
                    button(False, delay)

                def pixel(image, x, y):
                    offset = (y * 640 + x) * 3
                    return image[offset:offset + 3]

                for _ in range(15):
                    for key in ("h", "e", "l", "p", "ret"):
                        request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}]}})
                        time.sleep(0.08)
                time.sleep(1)
                latest = capture()

                def top_rows(image):
                    return b"".join(image[(y * 640 + 20) * 3:(y * 640 + 300) * 3]
                                    for y in range(44, 108))

                request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": "pgup"}]}})
                deadline = time.monotonic() + 10
                while top_rows(capture()) == top_rows(latest):
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Page Up did not show console scrollback")
                    time.sleep(0.2)
                request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": "pgdn"}]}})
                deadline = time.monotonic() + 10
                while top_rows(capture()) != top_rows(latest):
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Page Down did not return to the latest console output")
                    time.sleep(0.2)

                thumb_rows = [y for y in range(44, 412) if pixel(latest, 603, y) == bytes((129, 155, 191))]
                if not thumb_rows:
                    raise RuntimeError("Terminal history scrollbar was not drawn")
                thumb_y = thumb_rows[0] + 2
                move(283, thumb_y - 240)
                button(True)
                move(0, 46 - thumb_y)
                button(False)
                if top_rows(capture()) == top_rows(latest):
                    raise RuntimeError("Dragging scrollbar did not show retained history")
                move(0, 360)
                click()
                request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": "pgdn"}]}})
                time.sleep(0.3)
                type_command("clear")
                if pixel(capture(), 603, 200) != bytes((52, 68, 90)):
                    raise RuntimeError("Clear did not reset scroll history")
                type_command("help")
                move(-283, -166)

                move(-300, 230)
                click()
                deadline = time.monotonic() + 10
                while pixel(capture(), 115, 385) != bytes((51, 67, 92)):
                    if time.monotonic() >= deadline:
                        image = capture()
                        raise RuntimeError("Start menu did not open: " + str([
                            (point, pixel(image, *point)) for point in ((115, 385), (5, 385), (20, 470))
                        ]))
                    time.sleep(0.2)
                before_overlay_input = top_rows(capture())
                for key in ("c", "l", "e", "a", "r", "ret"):
                    request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}]}})
                    time.sleep(0.15)
                if top_rows(capture()) != before_overlay_input:
                    raise RuntimeError("Start menu allowed keyboard input to reach the terminal")
                request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": "esc"}]}})
                deadline = time.monotonic() + 10
                while pixel(capture(), 115, 385) == bytes((51, 67, 92)):
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Escape did not close the start menu")
                    time.sleep(0.2)
                click()
                deadline = time.monotonic() + 10
                while pixel(capture(), 115, 385) != bytes((51, 67, 92)):
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Start menu did not reopen")
                    time.sleep(0.2)
                move(0, -88)
                click()
                deadline = time.monotonic() + 10
                while pixel(capture(), 65, 115) != bytes((24, 40, 60)):
                    if time.monotonic() >= deadline:
                        raise RuntimeError("About window did not open")
                    time.sleep(0.2)
                move(295, -211)
                button(True)
                move(0, 48)
                button(False)
                if pixel(capture(), 65, 190) != bytes((24, 40, 60)):
                    raise RuntimeError("About window did not grow")
                button(True)
                move(0, -48)
                button(False)
                move(-295, 211)
                move(286, -284)
                click()
                deadline = time.monotonic() + 10
                while pixel(capture(), 65, 115) == bytes((24, 40, 60)):
                    if time.monotonic() >= deadline:
                        raise RuntimeError("About window did not close")
                    time.sleep(0.2)
                if pixel(capture(), 590, 350) != bytes((16, 24, 32)):
                    raise RuntimeError("Terminal did not cover the expected resize test point")
                move(304, 312)
                button(True)
                move(-80, -64)
                button(False)
                deadline = time.monotonic() + 10
                while pixel(capture(), 590, 350) == bytes((16, 24, 32)):
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Terminal did not resize")
                    time.sleep(0.2)
                move(-35, -312)
                click()
                deadline = time.monotonic() + 10
                while pixel(capture(), 590, 350) != bytes((16, 24, 32)):
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Terminal did not maximize")
                    time.sleep(0.2)
                move(115, -24)
                click()
                deadline = time.monotonic() + 10
                while pixel(capture(), 590, 350) == bytes((16, 24, 32)):
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Terminal did not restore from maximized")
                    time.sleep(0.2)
                if pixel(capture(), 500, 300) != bytes((16, 24, 32)):
                    raise RuntimeError("Restored terminal did not cover the expected minimize test point")
                move(-137, 24)
                click()
                deadline = time.monotonic() + 10
                while pixel(capture(), 500, 300) == bytes((16, 24, 32)):
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Terminal did not minimize")
                    time.sleep(0.2)
                move(-403, 436)
                click()
                deadline = time.monotonic() + 10
                while pixel(capture(), 500, 300) != bytes((16, 24, 32)):
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Taskbar did not restore the terminal")
                    time.sleep(0.2)
                # Open two separate terminals, type into each, then restore and close them.
                move(-50, 0)
                click()
                move(0, -110)
                click()
                for key in ("e", "c", "h", "o", "spc", "o", "n", "e", "ret"):
                    request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}]}})
                    time.sleep(0.15)
                for command, heading in (("echo test", "Unknown command"), ("showisa", "ISA devices ("), ("showpci", "PCI devices ("),
                                         ("showdisks", "Disk controllers ("), ("showfs", "Partitions ("),
                                         ("showthreads", "Active threads:"), ("showcpu", "CPUs:"), ("showservice", "Services (")):
                    check_report(command, heading, 36, 56)
                time.sleep(1)
                move(607, 63)
                button(True)
                move(-80, -48)
                button(False)
                if pixel(capture(), 600, 400) == bytes((16, 24, 32)):
                    raise RuntimeError("Additional terminal did not shrink")
                button(True)
                move(80, 48)
                button(False)
                move(-607, -63)
                first_terminal = capture()
                if pixel(first_terminal, 158, 470) != bytes((48, 82, 138)):
                    raise RuntimeError("First additional terminal did not open and focus")
                first_content = b"".join(first_terminal[(y * 640 + 50) * 3:(y * 640 + 300) * 3] for y in range(90, 120))
                move(0, 110)
                click()
                move(0, -110)
                click()
                for key in ("e", "c", "h", "o", "spc", "t", "w", "o", "ret"):
                    request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}]}})
                    time.sleep(0.15)
                if pixel(capture(), 243, 470) != bytes((48, 82, 138)):
                    raise RuntimeError("Second additional terminal did not open and focus")
                move(160, 110)
                click()
                time.sleep(1)
                restored = capture()
                restored_content = b"".join(restored[(y * 640 + 50) * 3:(y * 640 + 300) * 3] for y in range(90, 120))
                if restored_content != first_content:
                    raise RuntimeError("First terminal did not retain its independent session")
                move(438, -424)
                click()
                if pixel(capture(), 243, 470) != dock:
                    raise RuntimeError("Closing the first additional terminal did not remove its taskbar entry")
                move(-438, 424)
                click()
                move(450, -400)
                click()
                if pixel(capture(), 155, 470) != dock:
                    raise RuntimeError("Closing the second additional terminal did not remove its taskbar entry")
                # The boot window replays actual initialization output and survives closing.
                move(-610, 400)
                click()
                move(0, -58)
                click()
                time.sleep(1)
                boot = capture()
                if pixel(boot, 155, 470) != bytes((48, 82, 138)):
                    raise RuntimeError("Boot console did not open and focus")
                if not any(bytes((85, 255, 85)) in boot[(y * 640 + 36) * 3:(y * 640 + 628) * 3]
                           for y in range(60, 420)):
                    raise RuntimeError("Boot console did not display captured startup output")
                move(598, -360)
                click()
                move(-598, 418)
                click()
                move(0, -58)
                click()
                time.sleep(1)
                reopened_boot = capture()
                if pixel(reopened_boot, 155, 470) != bytes((48, 82, 138)):
                    raise RuntimeError("Boot console did not reopen")
                if not any(bytes((85, 255, 85)) in reopened_boot[(y * 640 + 36) * 3:(y * 640 + 628) * 3]
                           for y in range(60, 420)):
                    raise RuntimeError("Boot console did not retain its history after closing")
                move(598, -360)
                click()
                move(-96, -18)
                click()
                if pixel(capture(), 500, 300) == bytes((16, 24, 32)):
                    raise RuntimeError("Main terminal did not close")
                move(-502, 436)
                click()
                move(0, -40)
                click()
                if pixel(capture(), 500, 300) != bytes((16, 24, 32)):
                    raise RuntimeError("Main terminal did not reopen")

                move(510, 40)
                click()
                time.sleep(3)
                tasks = capture()
                if not (has_text(tasks, "CPU", 56, 82) and has_text(tasks, "RAM", 332, 82)
                        and has_text(tasks, "Active threads:", 56, 174)
                        and has_text(tasks, "Slot", 56, 190)
                        and has_text(tasks, "Thread ID", 112, 190)
                        and has_text(tasks, "Core", 200, 190)
                        and has_text(tasks, "State", 248, 190)
                        and has_text(tasks, "Ticks", 344, 190)
                        and any(has_text(tasks, "MiB used/total", 332 + column * 8, 154) for column in range(14))):
                    raise RuntimeError("Missing Task Manager measurements or thread list: " + serial.read_text(errors="replace")[-800:])
                if has_text(tasks, "CPU --", 56, 82) or has_text(tasks, "RAM --", 332, 82):
                    raise RuntimeError("Task Manager did not sample CPU and memory")
                for color in (bytes((85, 221, 170)), bytes((85, 170, 255))):
                    if not any(color in tasks[y * 1920:(y + 1) * 1920] for y in range(102, 150)):
                        raise RuntimeError("Missing utilization history: " + repr(color))
                move(72, -64)
                button(True)
                move(-80, -48)
                button(False)
                if pixel(capture(), 580, 380) == bytes((16, 24, 32)):
                    raise RuntimeError("Task Manager did not shrink")
                button(True)
                move(80, 48)
                button(False)
                if not has_text(capture(), "Thread ID", 112, 190):
                    raise RuntimeError("Task Manager did not redraw aligned columns after resize")
                move(-72, 64)
                move(48, -409)
                click()
                if has_text(capture(), "CPU", 56, 82):
                    raise RuntimeError("Task Manager did not minimize")
                move(-48, 409)
                click()
                if not has_text(capture(), "CPU", 56, 82):
                    raise RuntimeError("Task Manager did not restore")
                move(68, -409)
                click()
                move(-68, 409)
                click()
                if not has_text(capture(), "CPU", 56, 82):
                    raise RuntimeError("Task Manager shortcut did not reopen the closed app")
                move(72, 0)
                click()
                time.sleep(1)
                files = capture()
                for name in (("NOVA.BMP", "TEST.TXT") if wallpaper is not None else ("TEST.TXT",)):
                    if not any(has_text(files, name, 132, 142 + row * 16, bytes((56, 88, 120) if row == 0 else (16, 32, 48)))
                               for row in range(15)):
                        raise RuntimeError("Explorer did not list " + name + serial.read_text(errors="replace")[-800:])
                move(10, -384)
                click()
                if has_text(capture(), "Up", 84, 106, bytes((48, 72, 96))):
                    raise RuntimeError("Explorer did not close")
                move(-10, 384)
                click()
                if not has_text(capture(), "Up", 84, 106, bytes((48, 72, 96))):
                    raise RuntimeError("Explorer shortcut did not reopen the closed app")
                move(28, -38)
                button(True)
                move(-80, -48)
                button(False)
                if pixel(capture(), 610, 410) == bytes((16, 32, 48)):
                    raise RuntimeError("File Explorer did not shrink")
                button(True)
                move(80, 48)
                button(False)
                if not has_text(capture(), "Up", 84, 106, bytes((48, 72, 96))):
                    raise RuntimeError("File Explorer lost its state during resize")
                # Enable real scheduler workers and observe their effect in Task Manager.
                move(-142, 38)
                click()
                if not has_text(capture(), "Stress Test Manager", 88, 120):
                    raise RuntimeError("Stress shortcut did not open the manager")
                move(-380, -314)
                click()
                time.sleep(3)
                stress_image = capture()
                if not all(has_text(stress_image, "On", 576, 202 + index * 28, bytes((48, 94, 72))) for index in range(4)):
                    raise RuntimeError("All on did not enable every stress worker")
                request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": "1"}]}})
                deadline = time.monotonic() + 15
                while True:
                    stress_image = capture()
                    if (has_text(stress_image, "Off", 576, 202, bytes((38, 57, 77)))
                            and has_text(stress_image, "On", 576, 230, bytes((48, 94, 72)))):
                        break
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Individual worker toggle affected the wrong workers: " + serial.read_text(errors="replace")[-1600:])
                    time.sleep(0.3)
                move(450, 314)
                click(0.75)
                time.sleep(4)
                loaded = capture()
                if not has_text(loaded, "Active threads: 6", 56, 174):
                    lines = ["".join(next((chr(c) for c in range(32, 127) if has_text(loaded, chr(c), 56 + col * 8, 174 + row * 16)), "?")
                                     for col in range(55)) for row in range(8)]
                    raise RuntimeError("Task Manager did not show four stress threads:\n" + "\n".join(lines)
                                       + serial.read_text(errors="replace")[-1600:])
                def cpu_percent(image):
                    return next((value for value in range(101) if has_text(image, f"CPU {value}%", 56, 82)), None)
                loaded_cpu = cpu_percent(loaded)
                if loaded_cpu is None or loaded_cpu < 30:
                    raise RuntimeError(f"Stress did not produce measurable CPU load: {loaded_cpu}")
                move(-70, 0)
                click(0.75)
                request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": "o"}]}})
                time.sleep(2)
                paused = capture()
                if not all(has_text(paused, "Off", 576, 202 + index * 28, bytes((38, 57, 77))) for index in range(4)):
                    raise RuntimeError("All off did not pause every worker")
                time.sleep(2)
                later = capture()
                for row in range(4):
                    if any(paused[y * 1920 + 336 * 3:y * 1920 + 420 * 3] != later[y * 1920 + 336 * 3:y * 1920 + 420 * 3]
                           for y in range(200 + row * 28, 216 + row * 28)):
                        raise RuntimeError("Paused worker continued completing batches")
                request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": "a"}]}})
                time.sleep(1)
                move(142, -371)
                click(0.75)
                move(-72, 371)
                click(0.75)
                time.sleep(4)
                stopped_cpu = cpu_percent(capture())
                if stopped_cpu is None or stopped_cpu >= loaded_cpu - 15:
                    raise RuntimeError(f"Closing Stress Manager did not reduce CPU load: {loaded_cpu} -> {stopped_cpu}")
                print(f"Stress workers visible in Tasks; CPU {loaded_cpu}% -> {stopped_cpu}% after close")
                output = serial.read_bytes()
                if b"##KILL##" in output or b"*** HAL Abort ***" in output or process.poll() is not None:
                    raise RuntimeError("Nova failed during desktop interaction: " + output.decode(errors="replace"))
                print("PASS: Nova Windows presents, navigates scrollback and manages independent terminals and boot history")
        finally:
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()
