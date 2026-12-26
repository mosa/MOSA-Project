# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Build and capture Nova's x86 graphical desktop for the documentation."""

import argparse
import json
import os
from pathlib import Path
import re
import shutil
import socket
import struct
import subprocess
import tempfile
import time
import zlib

ROOT = Path(__file__).resolve().parents[2]
WIDTH, HEIGHT = 1280, 720


def png_chunk(kind, data):
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)


def encode_png(pixels):
    rows = b"".join(b"\0" + pixels[y * WIDTH * 3:(y + 1) * WIDTH * 3] for y in range(HEIGHT))
    header = struct.pack(">IIBBBBB", WIDTH, HEIGHT, 8, 2, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + png_chunk(b"IHDR", header)
            + png_chunk(b"IDAT", zlib.compress(rows, 9)) + png_chunk(b"IEND", b""))


def cpu_percentage(pixels, glyphs):
    title_height = 26
    top = 61
    work_height = HEIGHT - 32
    monitor_height = min(336 + title_height, (work_height - top - 8 * 2 - 4 * 2) // 2)
    client_height = monitor_height - title_height
    x = WIDTH - 12 - 560 + 12 + len("Utilization ") * 8
    y = top + title_height + client_height - 108 + 3 + 16
    background = bytes((27, 27, 27))

    def matches(text):
        for index, character in enumerate(text):
            for row in range(16):
                bits = glyphs[ord(character) * 16 + row]
                for column in range(8):
                    point = ((y + row) * WIDTH + x + index * 8 + column) * 3
                    if (pixels[point:point + 3] != background) != bool(bits & (0x80 >> column)):
                        return False
        return True

    return next((value for value in range(101) if matches(f"{value}%")), None)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--qemu", type=Path, help="path to qemu-system-i386")
    parser.add_argument("--timeout", type=float, default=180, help="seconds to wait for the desktop")
    args = parser.parse_args()
    bundled = ROOT / "Tools" / "qemu" / ("qemu-system-i386.exe" if os.name == "nt" else "qemu-system-i386")
    qemu = args.qemu or (bundled if bundled.is_file() else shutil.which("qemu-system-i386"))
    if not qemu:
        raise SystemExit("QEMU not found; supply --qemu PATH")
    qemu = Path(qemu).resolve(strict=True)
    bin_dir = ROOT / "bin"
    launcher = (bin_dir / "Mosa.Tool.Launcher.Console.dll").resolve(strict=True)
    nova = (bin_dir / "Mosa.BareMetal.Nova.x86.dll").resolve(strict=True)
    destination = ROOT / "Source" / "Docs" / "images" / "nova-desktop.png"
    font_file = ROOT / "Source" / "Mosa.DeviceSystem" / "Fonts" / "ASC16Font.cs"
    font_data = re.search(r"private readonly byte\[\] buffer = \{([^}]+)\}", font_file.read_text()).group(1)
    glyphs = [int(value) for value in re.findall(r"\d+", font_data)]

    with tempfile.TemporaryDirectory(prefix="mosa-nova-screenshot-") as temporary:
        work = Path(temporary)
        image, binary, serial, screen = (work / name for name in ("nova.img", "nova.bin", "serial.log", "screen.ppm"))
        command = ["dotnet", str(launcher), str(nova), "-path", str(bin_dir), "-x86", "-o9", "-check",
                   "-autolaunch-off", "-cores", "4", "-virtio-vga", "-video", "-video-width", str(WIDTH),
                   "-video-height", str(HEIGHT), "-bootoptions",
                   "serialdebug,ui=gui,windowsdisplay=virtio,wallpaper=mosa", "-o", str(binary),
                   "-image", str(image), "-s", f"DefaultFolder={work}", "-s", f"TemporaryFolder={work}",
                   "-s", f"Image.Folder={work}"]
        subprocess.run(command, cwd=ROOT, check=True, timeout=600)
        if not image.is_file():
            raise RuntimeError("The launcher did not produce the Nova disk image")

        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        firmware_args = ["-L", str(qemu.parent)] if os.name == "nt" else []
        guest = [str(qemu), *firmware_args, "-cpu", "qemu32,+sse4.1,abm,bmi1,bmi2,popcnt",
                 "-m", "256", "-smp", "4", "-device", f"virtio-vga,xres={WIDTH},yres={HEIGHT}", "-drive", f"file={image},format=raw",
                 "-snapshot", "-display", "none", "-serial", f"file:{serial}",
                 "-qmp", f"tcp:127.0.0.1:{port},server=on,wait=off", "-no-reboot", "-no-shutdown"]
        with subprocess.Popen(guest, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE) as process:
            try:
                deadline = time.monotonic() + args.timeout
                output = b""
                while time.monotonic() < deadline:
                    output = serial.read_bytes() if serial.exists() else b""
                    if any(marker in output for marker in (b"##KILL##", b"##FAIL##", b"##FATAL##", b"*** HAL Abort ***")):
                        raise RuntimeError("Nova failed: " + output.decode(errors="replace"))
                    if process.poll() is not None:
                        raise RuntimeError("QEMU exited early: " + process.stderr.read().decode(errors="replace"))
                    if b"M1 I nova desktop.started" in output or b"Nova Windows desktop started." in output:
                        break
                    time.sleep(0.1)
                else:
                    raise RuntimeError("Timed out waiting for Nova: " + output.decode(errors="replace"))
                if b'M1 I nova display.backend backend="virtio"' not in output and b"Nova Windows display: VirtIO GPU." not in output:
                    raise RuntimeError("Nova did not start with the VirtIO display")

                with socket.create_connection(("127.0.0.1", port), timeout=10) as connection:
                    connection.settimeout(10)
                    stream = connection.makefile("rwb", buffering=0)
                    json.loads(stream.readline())

                    def request(message):
                        stream.write((json.dumps(message) + "\n").encode())
                        while True:
                            line = stream.readline()
                            if not line:
                                raise RuntimeError("QEMU closed the monitor connection")
                            reply = json.loads(line)
                            if "error" in reply:
                                raise RuntimeError(str(reply["error"]))
                            if "return" in reply:
                                return

                    request({"execute": "qmp_capabilities"})
                    while time.monotonic() < deadline:
                        request({"execute": "screendump", "arguments": {"filename": str(screen)}})
                        parts = screen.read_bytes().split(b"\n", 3)
                        if len(parts) != 4 or parts[:3] != [b"P6", f"{WIDTH} {HEIGHT}".encode(), b"255"] or len(parts[3]) != WIDTH * HEIGHT * 3:
                            raise RuntimeError("Unexpected QEMU framebuffer format or dimensions")
                        pixels = parts[3]
                        point = ((HEIGHT - 10) * WIDTH + 600) * 3
                        cpu = cpu_percentage(pixels, glyphs)
                        output = serial.read_bytes()
                        if (pixels[point:point + 3] == bytes((17, 26, 45)) and cpu is not None
                                and b"M1 I nova wallpaper.ready" in output):
                            break
                        if process.poll() is not None:
                            raise RuntimeError("QEMU exited while waiting for a CPU sample: " + process.stderr.read().decode(errors="replace"))
                        time.sleep(0.2)
                    else:
                        raise RuntimeError("Desktop did not show a CPU percentage before the timeout")
                destination.write_bytes(encode_png(pixels))
                print(f"Captured {WIDTH}x{HEIGHT} Nova desktop (CPU {cpu}%): {destination}")
            finally:
                if process.poll() is None:
                    process.terminate()
                    try:
                        process.wait(timeout=10)
                    except subprocess.TimeoutExpired:
                        process.kill()
                        process.wait()


if __name__ == "__main__":
    main()
