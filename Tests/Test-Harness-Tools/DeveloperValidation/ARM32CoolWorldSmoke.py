# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Check a compiled ARM32 CoolWorld console image on QEMU's Raspberry Pi 2."""

import argparse
from pathlib import Path
import subprocess
import time


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("qemu", type=Path)
    parser.add_argument("image", type=Path)
    parser.add_argument("output_directory", type=Path)
    parser.add_argument("--timeout", type=float, default=60)
    args = parser.parse_args()
    args.output_directory.mkdir(parents=True, exist_ok=True)
    serial = args.output_directory.resolve() / "coolworld-serial.log"
    serial.write_bytes(b"")
    with (args.output_directory / "qemu-stderr.log").open("wb") as errors:
        process = subprocess.Popen(
            [str(args.qemu.resolve()), "-M", "raspi2b", "-cpu", "cortex-a7",
             "-kernel", str(args.image.resolve()), "-display", "none",
             "-serial", "file:" + str(serial), "-monitor", "none"],
            stdout=subprocess.DEVNULL, stderr=errors,
        )
        try:
            deadline = time.monotonic() + args.timeout
            while time.monotonic() < deadline:
                data = serial.read_bytes()
                if any(marker in data for marker in (b"##KILL##", b"##FAIL##", b"##FATAL##")):
                    raise RuntimeError(f"Guest failure; see {serial}")
                if b'Enter "quit" to exit the shell.\n> ' in data:
                    break
                if process.poll() is not None:
                    raise RuntimeError(f"QEMU exited with {process.returncode}")
                time.sleep(0.1)
            else:
                raise RuntimeError(f"Shell prompt not reached; see {serial}")
            required = (
                b" > available: 0 - 262143\n",
                b"+ Allocated New Heap: size = 1000000 @ ",
                b"GCMemory:Setup() [Exit]\n",
                b"##PASS##\n",
                b"\x1b[2J\x1b[1;1H> Probing for ISA devices...",
                b"MOSA Shell v2.4\n",
            )
            for marker in required:
                if marker not in data:
                    raise RuntimeError(f"Missing {marker!r}; see {serial}")
            print(f"ARM32 CoolWorld boot, allocator and console-clear checks passed: {serial}")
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
