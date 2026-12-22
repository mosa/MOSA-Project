# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Compare a window-free Nova framebuffer with a host wallpaper preview.

Usage: python X86NovaWallpaperSmoke.py QEMU IMAGE PREVIEW.png
Build IMAGE at the preview resolution with boot options
serialdebug,novaui=windows,windowsdisplay=multiboot,wallpaper=mosa,wallpaper-only=1.
Generate PREVIEW.png with Mosa.Tool.WallpaperPreview at the same resolution.
"""

import json
from pathlib import Path
import socket
import struct
import subprocess
import sys
import tempfile
import time
import zlib


def preview_pixels(path):
    data = path.read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("Not a PNG preview")
    position = 8
    compressed = bytearray()
    header = None
    while position < len(data):
        length = struct.unpack_from(">I", data, position)[0]
        kind = data[position + 4:position + 8]
        payload = data[position + 8:position + 8 + length]
        position += 12 + length
        if kind == b"IHDR":
            header = struct.unpack(">IIBBBBB", payload)
        elif kind == b"IDAT":
            compressed.extend(payload)
        elif kind == b"IEND":
            break
    if header is None or header[0] == 0 or header[1] == 0 or header[2:] != (8, 2, 0, 0, 0):
        raise ValueError("Expected an 8-bit RGB preview")
    width, height = header[:2]
    rows = zlib.decompress(compressed)
    stride = width * 3 + 1
    if len(rows) != stride * height:
        raise ValueError("Unexpected PNG data length")
    if any(rows[y * stride] != 0 for y in range(height)):
        raise ValueError("Expected unfiltered rows from the MOSA preview tool")
    return width, height, b"".join(rows[y * stride + 1:(y + 1) * stride] for y in range(height))


def main():
    if len(sys.argv) != 4:
        raise SystemExit(__doc__)
    qemu, image, preview = (Path(arg).resolve(strict=True) for arg in sys.argv[1:])
    width, height, expected = preview_pixels(preview)
    with tempfile.TemporaryDirectory(prefix="mosa-wallpaper-smoke-") as temporary:
        directory = Path(temporary)
        serial = directory / "serial.log"
        screen = directory / "screen.ppm"
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        command = [str(qemu), "-L", str(qemu.parent), "-cpu", "qemu32,+sse4.1,abm,bmi1,bmi2,popcnt",
                   "-m", "256", "-vga", "std", "-drive", "file=" + str(image) + ",format=raw",
                   "-snapshot", "-display", "none", "-serial", "file:" + str(serial),
                   "-qmp", f"tcp:127.0.0.1:{port},server=on,wait=off", "-no-reboot", "-no-shutdown"]
        with subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE) as process:
            try:
                deadline = time.monotonic() + 120
                while time.monotonic() < deadline:
                    output = serial.read_bytes() if serial.exists() else b""
                    if b"Nova wallpaper-only display started." in output:
                        break
                    if b"*** HAL Abort ***" in output or process.poll() is not None:
                        raise RuntimeError("Nova failed: " + output.decode(errors="replace"))
                    time.sleep(0.1)
                else:
                    raise RuntimeError("Timed out waiting for wallpaper: " + output.decode(errors="replace"))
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

                    request({"execute": "qmp_capabilities"})
                    request({"execute": "screendump", "arguments": {"filename": str(screen)}})
                    first_frame = screen.read_bytes()
                    time.sleep(1.5)
                    request({"execute": "screendump", "arguments": {"filename": str(screen)}})
                    if screen.read_bytes() != first_frame:
                        raise RuntimeError("Wallpaper-only display changed without a resize")
                parts = first_frame.split(b"\n", 3)
                dimensions = f"{width} {height}".encode()
                if len(parts) != 4 or parts[:3] != [b"P6", dimensions, b"255"] or len(parts[3]) != len(expected):
                    raise RuntimeError("Unexpected framebuffer capture")
                differences = [abs(a - b) for a, b in zip(parts[3], expected)]
                large = sum(value > 3 for value in differences)
                print(f"Framebuffer comparison: max channel difference {max(differences)}, "
                      f"channels differing by more than 3: {large}/{len(differences)}")
                if max(differences) > 32 or large > len(differences) // 500:
                    raise RuntimeError("Native framebuffer differs significantly from host preview")
                print("PASS: native wallpaper-only framebuffer matches host preview")
            finally:
                process.terminate()
                try:
                    process.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()


if __name__ == "__main__":
    main()
