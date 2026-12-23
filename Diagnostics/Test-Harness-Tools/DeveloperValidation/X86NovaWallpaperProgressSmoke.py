# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Measure native async wallpaper presentation with four-core, hidden QEMU.

Build IMAGE with -video -video-width 1280 -video-height 720 and boot options
serialdebug,novaui=windows,windowsdisplay=virtio,wallpaper=mosa; pass --virtio.
--baseline permits completion-only presentation; --reference compares the final
unobstructed background with a matching PPM image, not host CPU results.
"""

import argparse
import hashlib
import json
from pathlib import Path
import socket
import subprocess
import tempfile
import time


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("qemu", type=Path)
    parser.add_argument("image", type=Path)
    parser.add_argument("--baseline", action="store_true")
    parser.add_argument("--capture", type=Path)
    parser.add_argument("--reference", type=Path)
    parser.add_argument("--virtio", action="store_true")
    parser.add_argument("--cpu-meter", action="store_true")
    args = parser.parse_args()
    qemu = args.qemu.resolve(strict=True)
    image = args.image.resolve(strict=True)
    with tempfile.TemporaryDirectory(prefix="mosa-wallpaper-progress-") as temporary:
        directory = Path(temporary)
        serial = directory / "serial.log"
        screen = directory / "screen.ppm"
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        graphics = ["-device", "virtio-vga,xres=1280,yres=720"] if args.virtio else ["-vga", "std"]
        command = [str(qemu), "-L", str(qemu.parent), "-cpu", "qemu32,+sse4.1,abm,bmi1,bmi2,popcnt",
                   "-smp", "4", "-m", "256", *graphics, "-drive", f"file={image},format=raw",
                   "-snapshot", "-display", "none", "-serial", f"file:{serial}",
                   "-qmp", f"tcp:127.0.0.1:{port},server=on,wait=off", "-no-reboot", "-no-shutdown"]
        flags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
        with subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, creationflags=flags) as process:
            try:
                deadline = time.monotonic() + 120
                while time.monotonic() < deadline:
                    output = serial.read_text(errors="replace") if serial.exists() else ""
                    if "*** HAL Abort ***" in output or process.poll() is not None:
                        raise RuntimeError(output[-4000:] + process.stderr.read().decode(errors="replace") if process.poll() is not None else output[-4000:])
                    if "Nova Windows first frame presented; starting wallpaper renderer." in output:
                        break
                    time.sleep(.05)
                else:
                    raise RuntimeError("No initial desktop: " + output[-4000:])
                started = time.monotonic()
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
                        frame = screen.read_bytes()
                        parts = frame.split(b"\n", 3)
                        if parts[:3] != [b"P6", b"1280 720", b"255"] or len(parts[3]) != 1280 * 720 * 3:
                            raise RuntimeError("Unexpected framebuffer dimensions")
                        return frame, parts[3]

                    def background(pixels):
                        # Below the progress window and left of the CPU monitor and the cursor.
                        return b"".join(pixels[(y * 1280 + 8) * 3:(y * 1280 + 700) * 3] for y in range(440, 680))

                    request({"execute": "qmp_capabilities"})
                    _, initial = capture()
                    previous = hashlib.sha256(background(initial)).digest()
                    changes = []
                    deadline = started + 240
                    while time.monotonic() < deadline:
                        frame, pixels = capture()
                        output = serial.read_text(errors="replace")
                        if "*** HAL Abort ***" in output or "##KILL##" in output or process.poll() is not None:
                            raise RuntimeError("Native render failed: " + output[-4000:])
                        digest = hashlib.sha256(background(pixels)).digest()
                        ready = "Nova Windows procedural wallpaper ready." in output
                        if digest != previous:
                            changes.append((round(time.monotonic() - started, 3), ready))
                            previous = digest
                        if ready:
                            completed = time.monotonic() - started
                            break
                        time.sleep(.2)
                    else:
                        raise RuntimeError("Wallpaper did not complete: " + output[-4000:])
                    time.sleep(.5)
                    frame, pixels = capture()
                    if args.cpu_meter:
                        border = (692 * 1280 + 1235) * 3
                        assert pixels[border:border + 3] == bytes((82, 100, 122)), "No graphical CPU meter border"
                        smooth = 0
                        for y in range(698, 710):
                            for x in range(1236, 1276):
                                offset = (y * 1280 + x) * 3
                                red, green, blue = pixels[offset:offset + 3]
                                if 100 < red < 255 and blue > 120:
                                    smooth += 1
                        assert smooth > 20, "No antialiased embedded CPU percentage"
                    if args.reference:
                        reference = args.reference.read_bytes().split(b"\n", 3)
                        if reference[:3] != [b"P6", b"1280 720", b"255"]:
                            raise RuntimeError("Unexpected reference dimensions")
                        assert background(pixels) == background(reference[3]), "Final native wallpaper pixels changed"
                    if args.capture:
                        args.capture.write_bytes(frame)
                    intermediate = [seconds for seconds, ready in changes if not ready]
                    if not args.baseline:
                        assert len(intermediate) >= 2, f"No progressive background presentation: {changes}"
                        assert "Nova Windows wallpaper stage presented: " in output, "No published stage diagnostics"
                    print(json.dumps({"first_background_change_seconds": changes[0][0] if changes else None,
                                      "completion_seconds": round(completed, 3), "intermediate_frames": len(intermediate),
                                      "background_changes": changes, "reference_equal": bool(args.reference)}))
                    for line in output.splitlines():
                        if "wallpaper stage presented: " in line:
                            print(line)
                    print("PASS: native wallpaper " + ("baseline measured" if args.baseline else "progressively presented with unchanged final pixels" if args.reference else "progressively presented"))
            finally:
                process.terminate()
                try:
                    process.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()


if __name__ == "__main__":
    main()
