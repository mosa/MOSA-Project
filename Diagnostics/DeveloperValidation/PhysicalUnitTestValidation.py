#!/usr/bin/env python3
# Copyright (c) MOSA Project. Licensed under the New BSD License.
"""Exercise the physical TCP unit-test runner against a disposable QEMU guest."""

import argparse
import pathlib
import socket
import subprocess
import sys
import tempfile
import threading
import time

ROOT = pathlib.Path(__file__).resolve().parents[2]


def listener():
    server = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    server.bind(("127.0.0.1", 0))
    server.listen(1)
    server.settimeout(180)
    return server


def relay(source, target):
    try:
        while True:
            data = source.recv(65536)
            if not data:
                break
            target.sendall(data)
    except OSError:
        pass
    finally:
        try:
            target.shutdown(socket.SHUT_WR)
        except OSError:
            pass


def run(qemu):
    with tempfile.TemporaryDirectory(prefix="mosa-physical-runner-") as temp, listener() as runner_listener, listener() as guest_listener:
        root = pathlib.Path(temp)
        image = root / "unit-tests.img"
        port = runner_listener.getsockname()[1]
        guest_port = guest_listener.getsockname()[1]
        command = ["dotnet", str(ROOT / "bin" / "Mosa.Utility.UnitTests.dll"), "-x86", "-o0", "-check",
                   "-filter", "CallOrderTests.CallOrderI4I4_2", "-image", str(image), "-physical-tcp",
                   "127.0.0.1", str(port), "-s", f"DefaultFolder={root}", "-s", f"TemporaryFolder={root}",
                   "-s", f"Image.Folder={root}", "-s", "UnitTest.Connection.TimeOut=120000"]
        runner = subprocess.Popen(command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, bufsize=1)
        output = []
        def read_output():
            for line in runner.stdout:
                output.append(line)
                print(line, end="", flush=True)
        reader = threading.Thread(target=read_output, daemon=True)
        reader.start()
        guest = None
        try:
            connection, _ = runner_listener.accept()
            with connection:
                if not image.is_file() or image.stat().st_size == 0:
                    raise RuntimeError("Runner connected before producing its image")
                guest = subprocess.Popen([str(qemu), "-machine", "pc", "-m", "256", "-cpu", "qemu32,+sse4.1,abm,bmi1,bmi2,popcnt",
                                          "-display", "none", "-monitor", "none", "-serial", f"tcp:127.0.0.1:{guest_port}",
                                          "-drive", f"file={image},format=raw,if=ide", "-no-reboot"],
                                         stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
                guest_connection, _ = guest_listener.accept()
                with guest_connection:
                    forward = threading.Thread(target=relay, args=(connection, guest_connection), daemon=True)
                    backward = threading.Thread(target=relay, args=(guest_connection, connection), daemon=True)
                    forward.start()
                    backward.start()
                    runner.wait(timeout=180)
            reader.join(timeout=5)
            if runner.returncode != 0 or not any("All unit tests passed successfully!" in line for line in output):
                guest_error = guest.stderr.read().decode(errors="replace") if guest.poll() is not None else "guest still running"
                raise RuntimeError(f"Physical-mode run did not pass (exit {runner.returncode}); QEMU: {guest_error}")
            print("Physical-mode QEMU serial relay validation passed.")
        finally:
            for process in (runner, guest):
                if process is not None and process.poll() is None:
                    process.terminate()
                    try:
                        process.wait(timeout=10)
                    except subprocess.TimeoutExpired:
                        process.kill()
                        process.wait(timeout=10)
            reader.join(timeout=5)
            runner.stdout.close()
            if guest is not None:
                guest.stderr.close()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--qemu", type=pathlib.Path, default=ROOT / "Tools" / "qemu" / "qemu-system-i386.exe")
    args = parser.parse_args()
    try:
        run(args.qemu)
        return 0
    except (OSError, RuntimeError, subprocess.SubprocessError) as error:
        print(f"Physical-mode validation failed: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
