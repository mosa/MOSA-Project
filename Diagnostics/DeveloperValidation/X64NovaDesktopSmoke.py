# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Compile and interact with the experimental x64 Nova desktop in QEMU."""

import argparse
import json
from pathlib import Path
import re
import socket
import subprocess
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--optimization", type=int, choices=range(10), default=0)
    parser.add_argument("--timeout", type=float, default=120)
    parser.add_argument("--processors", type=int, choices=range(1, 17), default=1)
    parser.add_argument("--disable-secondary-processors", action="store_true")
    parser.add_argument("--screen", type=Path)
    args = parser.parse_args()
    bin_dir = ROOT / "bin"
    qemu_dir = ROOT / "Tools" / "qemu"
    qemu = qemu_dir / "qemu-system-x86_64.exe"
    firmware = qemu_dir / "share" / "edk2-x86_64-code.fd"
    with tempfile.TemporaryDirectory(prefix="mosa-x64-nova-") as temporary:
        work = Path(temporary)
        image, binary, serial, screen = (work / name for name in ("disk.img", "kernel.bin", "serial.log", "screen.ppm"))
        options = "serialdebug,ui=gui,experimental-x64-nova=1"
        if args.disable_secondary_processors:
            options += ",secondary-processors=1,experimental-secondary-scheduler=1,secondary-processors=0"
        elif args.processors > 1:
            options += ",x64-smp-test=1"
        command = ["dotnet", str(bin_dir / "Mosa.Tool.Launcher.Console.dll"), str(bin_dir / "Mosa.BareMetal.Nova.x64.dll"),
                   "-x64", "-uefi", f"-o{args.optimization}", "-check", "-autolaunch-off",
                   "-bootoptions", options, "-o", str(binary), "-image", str(image),
                   "-s", f"DefaultFolder={work}", "-s", f"TemporaryFolder={work}", "-s", f"Image.Folder={work}"]
        subprocess.run(command, cwd=ROOT, check=True, timeout=300)
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        cpu = "qemu64,+sse4.1,abm,bmi1,bmi2,popcnt"
        if args.processors > 1:
            cpu += ",vendor=GenuineIntel"
        guest = [str(qemu), "-cpu", cpu, "-smp", f"cores={args.processors}", "-m", "512", "-drive",
                 "if=pflash,format=raw,readonly=on,file=" + str(firmware), "-drive", "format=raw,file=" + str(image),
                 "-snapshot", "-display", "none", "-serial", "file:" + str(serial),
                 "-qmp", f"tcp:127.0.0.1:{port},server=on,wait=off", "-no-reboot"]
        with subprocess.Popen(guest, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE) as process:
            try:
                deadline = time.monotonic() + args.timeout

                def output():
                    data = serial.read_bytes() if serial.exists() else b""
                    if any(item in data for item in (b"##KILL##", b"***Fatal***", b"*** HAL Abort ***", b"MOSA X64 ERROR:")):
                        raise RuntimeError("Guest failure: " + data.decode(errors="replace"))
                    if process.poll() is not None:
                        raise RuntimeError("QEMU exited early: " + data.decode(errors="replace"))
                    return data

                while b"Desktop first frame presented." not in output():
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Desktop did not start: " + output().decode(errors="replace"))
                    time.sleep(0.1)
                if args.disable_secondary_processors:
                    data = output()
                    if b"x64.AP: startup disabled by secondary-processors=0" not in data or b"x64.AP: secondary scheduler enabled" in data:
                        raise RuntimeError("Secondary processor disable was not honored: " + data.decode(errors="replace"))
                elif args.processors > 1:
                    marker = f"x64.SMP: scheduler, timers and shootdowns verified: {args.processors}".encode()
                    while marker not in output():
                        if time.monotonic() >= deadline:
                            raise RuntimeError("Multicore validation did not complete: " + output().decode(errors="replace"))
                        time.sleep(0.1)
                    if b"x64.AP: secondary scheduler enabled" not in output():
                        raise RuntimeError("Secondary scheduler did not start: " + output().decode(errors="replace"))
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
                        if len(parts) != 4 or parts[0] != b"P6" or parts[2] != b"255":
                            raise RuntimeError("Invalid framebuffer capture")
                        width, height = (int(value) for value in parts[1].split())
                        if width < 640 or height < 480 or len(parts[3]) != width * height * 3:
                            raise RuntimeError("Invalid framebuffer dimensions")
                        return width, height, parts[3]

                    request({"execute": "qmp_capabilities"})
                    width, height, _ = capture()
                    if b"Nova Windows display: Limine framebuffer." not in output():
                        raise RuntimeError("Wrong framebuffer backend")

                    def move(dx, dy):
                        request({"execute": "input-send-event", "arguments": {"events": [
                            {"type": "rel", "data": {"axis": "x", "value": dx}},
                            {"type": "rel", "data": {"axis": "y", "value": dy}}]}})
                        time.sleep(0.2)

                    for _ in range((max(width, height) + 79) // 80 + 2):
                        move(-80, -80)
                    dx, dy = 180, height - 16
                    while dx or dy:
                        step_x, step_y = min(80, dx), min(80, dy)
                        move(step_x, step_y)
                        dx -= step_x
                        dy -= step_y
                    time.sleep(1)
                    for down in (True, False):
                        request({"execute": "input-send-event", "arguments": {"events": [
                            {"type": "btn", "data": {"button": "left", "down": down}}]}})
                        time.sleep(0.4)
                    _, _, opened = capture()
                    pixel = (300 * width + 500) * 3
                    if opened[pixel:pixel + 3] != bytes((16, 24, 32)):
                        raise RuntimeError("Mouse click did not restore the main terminal")

                    def type_command(command):
                        for key in (*command, "ret"):
                            request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}], "hold-time": 80}})
                            time.sleep(0.2)

                    type_command("help")
                    font = (ROOT / "Source" / "Mosa.DeviceSystem" / "Fonts" / "ASC16Font.cs").read_text()
                    values = re.search(r"private readonly byte\[\] buffer = \{([^}]+)\}", font).group(1)
                    glyphs = [int(value) for value in re.findall(r"\d+", values)]

                    def has_text(pixels, text, x, y):
                        for index, character in enumerate(text):
                            for row in range(16):
                                bits = glyphs[ord(character) * 16 + row]
                                for column in range(8):
                                    pos = ((y + row) * width + x + index * 8 + column) * 3
                                    drawn = pixels[pos:pos + 3] != bytes((16, 24, 32))
                                    if drawn != bool(bits & (0x80 >> column)):
                                        return False
                        return True

                    while True:
                        _, _, typed = capture()
                        if any(has_text(typed, "Commands: help, clear", 20, 44 + row * 16) for row in range(23)):
                            break
                        if time.monotonic() >= deadline:
                            raise RuntimeError("Help output was not rendered: " + output().decode(errors="replace")[-1000:])
                        output()
                        time.sleep(0.2)
                    type_command("clear")
                    type_command("showpci")
                    while True:
                        _, _, typed = capture()
                        if has_text(typed, "PCI devices (", 20, 60):
                            break
                        if time.monotonic() >= deadline:
                            raise RuntimeError("PCI report was not rendered: " + output().decode(errors="replace")[-1000:])
                        output()
                        time.sleep(0.2)
                    if args.screen:
                        args.screen.write_bytes(screen.read_bytes())
                    for _ in range(10):
                        time.sleep(0.5)
                        output()
                    print(f"PASS: x64 Nova desktop framebuffer, mouse and keyboard (-o{args.optimization})")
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
