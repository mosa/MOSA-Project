# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Compile renamed Nova assemblies and verify their boot entries in QEMU."""

import argparse
import json
import os
from pathlib import Path
import shutil
import socket
import subprocess
import tempfile
import time


ROOT = Path(__file__).resolve().parents[2]


def executable(directory, name):
    return directory / (name + (".exe" if os.name == "nt" else ""))


def wait_for_output(process, serial, markers, deadline):
    output = b""
    while time.monotonic() < deadline:
        if serial.exists():
            output = serial.read_bytes()
            if any(failure in output for failure in (b"##KILL##", b"##FAIL##", b"##FATAL##", b"MOSA X64 ERROR:")):
                raise RuntimeError("Guest reported failure: " + output.decode(errors="replace"))
            if all(marker in output for marker in markers):
                return
        if process.poll() is not None:
            raise RuntimeError("QEMU exited early: " + output.decode(errors="replace") + process.stderr.read().decode(errors="replace"))
        time.sleep(0.1)
    raise RuntimeError("Timed out waiting for guest output: " + output.decode(errors="replace"))


def qmp_request(stream, request):
    stream.write((json.dumps(request) + "\n").encode())
    while True:
        reply = json.loads(stream.readline())
        if "error" in reply:
            raise RuntimeError("QMP error: " + str(reply["error"]))
        if "return" in reply:
            return


def check_x64_shell(process, serial, port, deadline):
    with socket.create_connection(("127.0.0.1", port), timeout=10) as connection:
        connection.settimeout(10)
        stream = connection.makefile("rwb", buffering=0)
        json.loads(stream.readline())
        qmp_request(stream, {"execute": "qmp_capabilities"})
        screen = serial.with_suffix(".ppm")
        qmp_request(stream, {"execute": "screendump", "arguments": {"filename": str(screen)}})
        parts = screen.read_bytes().split(b"\n", 3)
        if len(parts) != 4 or parts[0] != b"P6" or parts[2] != b"255":
            raise RuntimeError("Unexpected x64 framebuffer capture")
        width, height = (int(value) for value in parts[1].split())
        pixels = parts[3]
        if width < 80 or height < 48 or len(pixels) != width * height * 3 or not any(pixels[:width * 48 * 3]):
            raise RuntimeError("Nova x64 console text is missing from the framebuffer")

        for keys, expected in ((tuple("helpx"), None), (("backspace", "ret"), b"Commands: help, clear, quit"),
                               (tuple("bogus") + ("ret",), b"Unknown command. Type help."),
                               (tuple("quit") + ("ret",), b"MOSA X64 SHELL STOPPED")):
            for key in keys:
                qmp_request(stream, {"execute": "send-key", "arguments": {
                    "keys": [{"type": "qcode", "data": key}], "hold-time": 80}})
                time.sleep(0.12)
            if expected:
                wait_for_output(process, serial, [expected], deadline)


def run_guest(command, serial, markers, timeout, qmp_port=None):
    with subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE) as process:
        try:
            deadline = time.monotonic() + timeout
            wait_for_output(process, serial, markers, deadline)
            if qmp_port is not None:
                check_x64_shell(process, serial, qmp_port, deadline)
        finally:
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bin-dir", type=Path, default=ROOT / "bin")
    parser.add_argument("--qemu-dir", type=Path, default=ROOT / "Tools" / "qemu")
    parser.add_argument("--firmware", type=Path)
    parser.add_argument("--optimization", type=int, choices=range(10), default=0)
    parser.add_argument("--timeout", type=float, default=90)
    args = parser.parse_args()
    bin_dir = args.bin_dir.resolve(strict=True)
    qemu_dir = args.qemu_dir.resolve(strict=True)
    firmware = (args.firmware or qemu_dir / "share" / "edk2-x86_64-code.fd").resolve(strict=True)
    launcher = (bin_dir / "Mosa.Tool.Launcher.Console.dll").resolve(strict=True)
    qemu = {platform: executable(qemu_dir, name).resolve(strict=True) for platform, name in
            (("x86", "qemu-system-i386"), ("x64", "qemu-system-x86_64"), ("ARM32", "qemu-system-arm"))}

    with tempfile.TemporaryDirectory(prefix="mosa-renamed-entry-") as temporary:
        work = Path(temporary)
        for app in ("Nova",):
            for platform in ("x86", "x64", "ARM32"):
                print(f"Checking {app} {platform} with a renamed assembly...", flush=True)
                source = (bin_dir / f"Mosa.BareMetal.{app}.{platform}.dll").resolve(strict=True)
                renamed = work / f"renamed-{app}-{platform}.dll"
                shutil.copyfile(source, renamed)
                binary = work / f"{app}-{platform}.bin"
                image = work / f"{app}-{platform}.img"
                serial = work / f"{app}-{platform}.serial"
                map_file = work / f"{app}-{platform}.map"
                command = ["dotnet", str(launcher), str(renamed), "-path", str(bin_dir),
                           "-" + platform.lower(), f"-o{args.optimization}", "-check", "-autolaunch-off",
                           "-bootoptions", f"serialdebug,{app.lower()}ui=consolemode", "-o", str(binary),
                           "-s", f"CompilerDebug.MapFile={map_file}", "-s", f"DefaultFolder={work}",
                           "-s", f"TemporaryFolder={work}", "-s", f"Image.Folder={work}"]
                if platform == "ARM32":
                    command.append("-bin")
                elif platform == "x64":
                    command.extend(["-uefi", "-image", str(image)])
                else:
                    command.extend(["-image", str(image)])
                subprocess.run(command, cwd=ROOT, check=True, timeout=300)
                if not binary.is_file() or (platform != "ARM32" and not image.is_file()):
                    raise RuntimeError(f"Compilation did not produce the {app} {platform} image")
                map_text = map_file.read_text()
                method = "LimineInitialize" if platform == "x64" else "Main"
                symbol = f"Mosa.BareMetal.{app}.{platform}.Boot::{method}"
                if symbol not in map_text:
                    raise RuntimeError(f"Expected compiled entry {symbol} missing from map")

                guest = [str(qemu[platform]), "-display", "none", "-serial", "file:" + str(serial), "-monitor", "none"]
                qmp_port = None
                if platform == "ARM32":
                    guest.extend(["-M", "raspi2b", "-cpu", "cortex-a7", "-kernel", str(binary)])
                    markers = [b"MOSA ARM32 Kernel", b"Program::EntryPoint()", b"MOSA Shell v2.4"]
                elif platform == "x64":
                    with socket.socket() as listener:
                        listener.bind(("127.0.0.1", 0))
                        qmp_port = listener.getsockname()[1]
                    guest.extend(["-machine", "q35", "-cpu", "qemu64,+sse4.1,abm,bmi1,bmi2,popcnt", "-m", "256",
                                  "-drive", "if=pflash,format=raw,readonly=on,file=" + str(firmware),
                                  "-drive", "format=raw,file=" + str(image), "-no-reboot",
                                  "-qmp", f"tcp:127.0.0.1:{qmp_port},server=on,wait=off"])
                    markers = [f"MOSA {app} x64 console".encode(), b"Type help for commands."]
                else:
                    guest.extend(["-L", str(qemu_dir), "-cpu", "qemu32,+sse4.1,abm,bmi1,bmi2,popcnt", "-m", "128",
                                  "-drive", "format=raw,file=" + str(image), "-no-reboot"])
                    markers = [b"MOSA x86 Kernel", b"Program::EntryPoint()", b"##PASS##"]
                run_guest(guest, serial, markers, args.timeout, qmp_port)
                print(f"PASS: {app} {platform} renamed entry boot", flush=True)


if __name__ == "__main__":
    main()
