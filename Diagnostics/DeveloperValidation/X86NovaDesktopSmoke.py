# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Check an x86 Nova image's desktop, mouse, keyboard and storage reports in QEMU.

Build IMAGE with -video -video-width 640 -video-height 480 and boot options
serialdebug,ui=gui,windowsdisplay=multiboot (or windowsdisplay=virtio).
"""

import argparse
import json
from pathlib import Path
import re
import socket
import subprocess
import tempfile
import time
from functools import partial

from qmp import request as qmp_request

ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("image", type=Path)
    parser.add_argument("--virtio", action="store_true")
    parser.add_argument("--timeout", type=float, default=240)
    parser.add_argument("--screen", type=Path)
    args = parser.parse_args()
    image = args.image.resolve(strict=True)
    qemu = ROOT / "Tools" / "qemu" / "qemu-system-i386.exe"
    font = (ROOT / "Source" / "Mosa.DeviceSystem" / "Fonts" / "ASC16Font.cs").read_text()
    values = re.search(r"private readonly byte\[\] buffer = \{([^}]+)\}", font).group(1)
    glyphs = [int(value) for value in re.findall(r"\d+", values)]

    with tempfile.TemporaryDirectory(prefix="mosa-x86-nova-") as temporary:
        work = Path(temporary)
        serial, screen = work / "serial.log", work / "screen.ppm"
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        graphics = ["-device", "virtio-vga"] if args.virtio else ["-vga", "std"]
        command = [str(qemu), "-L", str(qemu.parent), "-cpu", "qemu32,+sse4.1,abm,bmi1,bmi2,popcnt",
                   "-m", "256", *graphics, "-drive", f"file={image},format=raw", "-snapshot",
                   "-display", "none", "-serial", f"file:{serial}",
                   "-qmp", f"tcp:127.0.0.1:{port},server=on,wait=off", "-no-reboot", "-no-shutdown"]
        with subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE) as process:
            try:
                def output():
                    data = serial.read_bytes() if serial.exists() else b""
                    if any(marker in data for marker in (b"##KILL##", b"***Fatal***", b"*** HAL Abort ***")):
                        raise RuntimeError("Guest failure: " + data.decode(errors="replace"))
                    if process.poll() is not None:
                        raise RuntimeError("QEMU exited early: " + process.stderr.read().decode(errors="replace"))
                    return data

                deadline = time.monotonic() + args.timeout
                while b"##PASS##" not in output():
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Desktop did not report readiness: " + output().decode(errors="replace"))
                    time.sleep(0.2)
                data = output()
                frame = data.find(b"Desktop first frame presented.")
                if frame < 0 or frame > data.find(b"##PASS##"):
                    raise RuntimeError("PASS preceded the desktop's first frame: " + data.decode(errors="replace"))
                backend = b'M1 I nova display.backend backend="virtio"' if args.virtio else b'M1 I nova display.backend backend="multiboot"'
                if backend not in output():
                    raise RuntimeError("Unexpected desktop display backend")
                while b"Wallpaper ready" not in output():
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Wallpaper did not finish: " + output().decode(errors="replace"))
                    time.sleep(0.2)

                with socket.create_connection(("127.0.0.1", port), timeout=10) as connection:
                    connection.settimeout(10)
                    stream = connection.makefile("rwb", buffering=0)
                    json.loads(stream.readline())
                    request = partial(qmp_request, stream)

                    def capture():
                        request({"execute": "screendump", "arguments": {"filename": str(screen)}})
                        parts = screen.read_bytes().split(b"\n", 3)
                        if len(parts) != 4 or parts[0] != b"P6" or parts[2] != b"255":
                            raise RuntimeError("Invalid framebuffer capture")
                        width, height = (int(value) for value in parts[1].split())
                        if width < 640 or height < 480 or len(parts[3]) != width * height * 3:
                            raise RuntimeError("Invalid framebuffer dimensions")
                        if args.screen:
                            args.screen.write_bytes(screen.read_bytes())
                        return width, height, parts[3]

                    def has_text(pixels, width, text, x, y):
                        for index, character in enumerate(text):
                            for row in range(16):
                                bits = glyphs[ord(character) * 16 + row]
                                for column in range(8):
                                    pos = ((y + row) * width + x + index * 8 + column) * 3
                                    if (pixels[pos:pos + 3] != bytes((16, 24, 32))) != bool(bits & (0x80 >> column)):
                                        return False
                        return True

                    def move(dx, dy):
                        request({"execute": "input-send-event", "arguments": {"events": [
                            {"type": "rel", "data": {"axis": "x", "value": dx}},
                            {"type": "rel", "data": {"axis": "y", "value": dy}}]}})
                        time.sleep(0.2)

                    request({"execute": "qmp_capabilities"})
                    width, height, _ = capture()
                    desktop_resolution = f"M1 I nova display.resolution width={width} height={height}".encode()
                    if desktop_resolution not in output():
                        raise RuntimeError("Serial desktop resolution does not match the framebuffer")
                    if not args.virtio:
                        boot_resolution = f"M1 I boot framebuffer.resolution width={width} height={height}".encode()
                        if boot_resolution not in output():
                            raise RuntimeError("Serial boot resolution does not match the framebuffer")
                    for _ in range((max(width, height) + 79) // 80 + 2):
                        move(-80, -80)
                    dx, dy = 180, height - 16
                    while dx or dy:
                        step_x, step_y = min(80, dx), min(80, dy)
                        move(step_x, step_y)
                        dx -= step_x
                        dy -= step_y
                    for down in (True, False):
                        request({"execute": "input-send-event", "arguments": {"events": [
                            {"type": "btn", "data": {"button": "left", "down": down}}]}})
                        time.sleep(0.4)
                    deadline = time.monotonic() + 30
                    while True:
                        _, _, pixels = capture()
                        point = (300 * width + 500) * 3
                        if pixels[point:point + 3] == bytes((16, 24, 32)):
                            break
                        if time.monotonic() >= deadline:
                            raise RuntimeError("Mouse click did not restore the main terminal")
                        output()
                        time.sleep(0.2)

                    def command_report(command, heading):
                        for key in (*"clear", "ret", *command, "ret"):
                            request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}], "hold-time": 80}})
                            time.sleep(0.2)
                        deadline = time.monotonic() + 30
                        while True:
                            _, _, pixels = capture()
                            if has_text(pixels, width, heading, 20, 60):
                                return
                            if time.monotonic() >= deadline:
                                lines = []
                                for row in range(24):
                                    line = ""
                                    for column in range(50):
                                        line += next((chr(character) for character in range(32, 127)
                                                      if has_text(pixels, width, chr(character), 20 + column * 8, 44 + row * 16)), "?")
                                    lines.append(line)
                                raise RuntimeError(command + " report was not rendered:\n" + "\n".join(lines)
                                                   + "\n" + output().decode(errors="replace")[-2000:])
                            output()
                            time.sleep(0.2)

                    command_report("help", "Commands: help, clear")
                    command_report("showdisks", "Disk controllers (")
                    command_report("showfs", "Partitions (")
                    deadline = time.monotonic() + 30
                    while True:
                        _, _, pixels = capture()
                        if any(has_text(pixels, width, "Reading File: This is a test file.", 20, 44 + row * 16)
                               for row in range(24)):
                            break
                        if time.monotonic() >= deadline:
                            raise RuntimeError("ShowFS did not read the packaged test file")
                        output()
                        time.sleep(0.2)
                    for _ in range(10):
                        time.sleep(0.5)
                        output()
                    print(f"PASS: x86 Nova {width}x{height} desktop, mouse, keyboard and storage reports")
            finally:
                if process.poll() is None:
                    process.terminate()
                    try:
                        process.wait(timeout=5)
                    except subprocess.TimeoutExpired:
                        process.kill()
                        process.wait()


if __name__ == "__main__":
    main()
