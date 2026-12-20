# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Smoke-test an opt-in Nova Windows image.

Usage: python X86NovaWindowsSmoke.py QEMU IMAGE [--virtio] [--wallpaper NOVA.BMP] [--expect-error MESSAGE] [--benchmark] [--concurrency]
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
concurrency = "--concurrency" in options
if concurrency:
    options.remove("--concurrency")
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
                    if pixels[pixel:pixel + 3] == bytes((32, 40, 64)):
                        break
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Desktop did not present its taskbar")
                    time.sleep(0.2)
                before = pixels
                if wallpaper is not None:
                    for x, y in ((639, 100), (639, 440), (20, 24), (24, 24)):
                        source_x = 160 + x * 960 // 640
                        source_y = y * 720 // 480
                        source = int.from_bytes(wallpaper[10:14], "little") + (719 - source_y) * 1280 * 3 + source_x * 3
                        expected = bytes((wallpaper[source + 2], wallpaper[source + 1], wallpaper[source]))
                        if (x, y) == (24, 24):
                            expected = bytes(channel + (background * 31 + 127) // 255
                                             for channel, background in zip((42, 72, 121), expected))
                        point = (y * 640 + x) * 3
                        if pixels[point:point + 3] != expected:
                            raise RuntimeError("The screen-filling wallpaper pixel does not match NOVA.BMP")

                font_file = Path(__file__).resolve().parents[3] / "Source" / "Mosa.DeviceSystem" / "Fonts" / "ASC16Font.cs"
                font_data = re.search(r"private readonly byte\[\] buffer = \{([^}]+)\}", font_file.read_text()).group(1)
                glyphs = [int(value) for value in re.findall(r"\d+", font_data)]

                def has_text(image, text, x, y):
                    for index, character in enumerate(text):
                        for row in range(16):
                            bits = glyphs[ord(character) * 16 + row]
                            for column in range(8):
                                point = ((y + row) * 640 + x + index * 8 + column) * 3
                                drawn = image[point:point + 3] != bytes((16, 24, 32))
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

                for command, heading in (("showcpu", "> Probing for CPUs..."), ("showisa", "> Probing for ISA devices..."),
                                         ("showpci", "> Probing for PCI devices..."), ("showdisks", "> Probing for disk controllers..."),
                                         ("showfs", "> Finding partitions...")):
                    check_report(command, heading)
                if not has_text(capture(), "Reading File: This is a test file.", 20, 124):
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
                    while True:
                        output = serial.read_bytes()
                        if b"Nova Windows benchmark scrolls=100 " in output and b"\n" in output.split(b"Nova Windows benchmark scrolls=100 ", 1)[1]:
                            break
                        if b"##KILL##" in output or b"*** HAL Abort ***" in output or process.poll() is not None:
                            raise RuntimeError("Nova benchmark failed: " + output.decode(errors="replace"))
                        if time.monotonic() >= deadline:
                            raise RuntimeError("Timed out waiting for the native benchmark")
                        time.sleep(0.2)
                    for count in (100, 1000, 10000, 100000):
                        match = re.search(rb"Nova Windows benchmark lines=" + str(count).encode()
                                          + rb" process_ticks=(\d+) raster_ticks=(\d+) compose_present_ticks=(\d+) frames=(\d+) glyphs=(\d+) copied_pixels=(\d+) dirty_regions=(\d+) framebuffer_bytes=(\d+) device_transfer_bytes=(\d+)", output)
                        if match is None:
                            raise RuntimeError(f"Missing native benchmark metrics for {count} lines")
                        values = [int(value) for value in match.groups()]
                        expected_transfer = 640 * 480 * 4 if use_virtio else values[7]
                        if values[3] != 1 or values[4] > 1920 or values[6] == 0 or values[7] == 0 or values[8] != expected_transfer:
                            raise RuntimeError(f"Unexpected native benchmark metrics for {count} lines: {values}")
                        print(match.group().decode())
                    frequency = re.search(rb"Nova Windows benchmark counter frequency: (\d+)", output)
                    scroll = re.search(rb"Nova Windows benchmark scrolls=100 incremental_ticks=(\d+) full_ticks=(\d+) incremental_glyphs=(\d+) full_glyphs=(\d+) copied_pixels=(\d+) pixel_match=(\d+)", output)
                    if frequency is None or scroll is None or int(scroll.group(6)) != 1:
                        raise RuntimeError("The native scrolling comparison failed")
                    print(frequency.group().decode())
                    print(scroll.group().decode())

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

                for key in ("r", "e", "a", "d", "ret"):
                    request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}]}})
                    if key != "ret":
                        time.sleep(0.15)
                for key in ("h", "i", "x", "backspace", "ret"):
                    request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}]}})
                    time.sleep(0.15)
                deadline = time.monotonic() + 10
                while b"Nova Windows line input: hi" not in serial.read_bytes():
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Graphical line input did not return the edited line: " + serial.read_text(errors="replace")[-5000:])
                    time.sleep(0.1)
                if b"Nova Windows line input waiting." not in serial.read_bytes():
                    raise RuntimeError("Graphical line input completed without a reader")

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

                if concurrency:
                    for key in ("f", "l", "o", "o", "d", "ret"):
                        request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}]}})
                        time.sleep(0.15)
                    deadline = time.monotonic() + 45
                    rendered_during_output = False
                    minimized_during_output = False
                    visible_before_minimize = None
                    while True:
                        output = serial.read_bytes()
                        if b"##KILL##" in output or b"*** HAL Abort ***" in output or process.poll() is not None:
                            raise RuntimeError("Nova concurrent output failed: " + output.decode(errors="replace"))
                        if not minimized_during_output and b"Nova Windows concurrent output started." in output and b"Nova Windows concurrent output completed." not in output:
                            pixels = capture()
                            rendered_during_output |= any(bytes((85, 255, 255)) in pixels[(y * 640 + 20) * 3:(y * 640 + 500) * 3]
                                                          for y in range(44, 428))
                            if rendered_during_output:
                                visible_before_minimize = pixels
                                move(100, -100)
                                move(100, -100)
                                move(40, -6)
                                click(0.6)
                                deadline_minimize = time.monotonic() + 15
                                while pixel(capture(), 590, 350) == bytes((16, 24, 32)):
                                    if time.monotonic() >= deadline_minimize:
                                        raise RuntimeError("Terminal did not minimize during output: " + serial.read_text(errors="replace")[-5000:])
                                    time.sleep(0.1)
                                if b"Nova Windows concurrent output completed." in serial.read_bytes():
                                    raise RuntimeError("Concurrent writer completed before terminal minimization")
                                minimized_during_output = True
                        if b"Nova Windows concurrent output completed." in output:
                            if b"Nova Windows concurrent output lines: 100000" not in output or not minimized_during_output:
                                raise RuntimeError("Concurrent output did not complete while the terminal was minimized")
                            break
                        if time.monotonic() >= deadline:
                            raise RuntimeError("Timed out waiting for concurrent console output: " + output[-5000:].decode(errors="replace"))
                        time.sleep(0.2)
                    move(-450, 436)
                    click()
                    deadline_restore = time.monotonic() + 10
                    while True:
                        pixels = capture()
                        changed = any(pixels[(y * 640 + 20) * 3:(y * 640 + 250) * 3]
                                      != visible_before_minimize[(y * 640 + 20) * 3:(y * 640 + 250) * 3]
                                      for y in range(396, 412))
                        if pixel(pixels, 590, 350) == bytes((16, 24, 32)) and any(
                                bytes((85, 255, 255)) in pixels[(y * 640 + 20) * 3:(y * 640 + 500) * 3]
                                for y in range(44, 428)) and changed:
                            break
                        if time.monotonic() >= deadline_restore:
                            raise RuntimeError("Restored terminal did not show output accumulated while minimized")
                        time.sleep(0.2)
                    move(210, -230)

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
                for command, heading in (("showisa", "> Probing for ISA devices..."), ("showpci", "> Probing for PCI devices..."),
                                         ("showdisks", "> Probing for disk controllers..."), ("showfs", "> Finding partitions..."),
                                         ("showcpu", "> Probing for CPUs...")):
                    check_report(command, heading, 36, 56)
                time.sleep(1)
                first_terminal = capture()
                if pixel(first_terminal, 155, 470) != bytes((48, 82, 138)):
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
                if pixel(capture(), 243, 470) != bytes((32, 40, 64)):
                    raise RuntimeError("Closing the first additional terminal did not remove its taskbar entry")
                move(-438, 424)
                click()
                move(450, -400)
                click()
                if pixel(capture(), 155, 470) != bytes((32, 40, 64)):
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
