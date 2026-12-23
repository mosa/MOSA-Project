#!/usr/bin/env python3
"""Verify a hardware smoke image using QEMU without modifying the image."""

import argparse
import json
import socket
import subprocess
import sys
from pathlib import Path

import hardware_test


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", required=True)
    parser.add_argument("--qemu", required=True, help="Path to qemu-system-i386 or qemu-system-x86_64")
    parser.add_argument("--firmware", help="x64 UEFI firmware image")
    parser.add_argument("--timeout", type=float, default=120)
    parser.add_argument("--report", required=True)
    parser.add_argument("--log", required=True)
    args = parser.parse_args()
    try:
        manifest_path = Path(args.manifest).resolve()
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        if not isinstance(manifest, dict) or manifest.get("architecture") not in ("x86", "x64"):
            raise ValueError("Invalid or unsupported QEMU manifest")
        image_name = manifest.get("image")
        if image_name != "disk.img":
            raise ValueError("Invalid image name in manifest")
        image = manifest_path.parent / image_name
        if not image.is_file():
            raise ValueError("Image not found")
        if manifest["architecture"] == "x64" and not args.firmware:
            raise ValueError("x64 requires --firmware")
        with socket.socket() as reservation:
            reservation.bind(("127.0.0.1", 0))
            port = reservation.getsockname()[1]
        command = [args.qemu, "-cpu", "max", "-m", "256", "-display", "none", "-monitor", "none",
                   "-no-reboot", "-snapshot", "-serial", f"tcp:127.0.0.1:{port},server=on,wait=on",
                   "-drive", f"format=raw,file={image}"]
        if manifest["architecture"] == "x64":
            command.extend(["-machine", "q35", "-drive", f"if=pflash,format=raw,readonly=on,file={Path(args.firmware).resolve()}"])
        with subprocess.Popen(command) as process:
            try:
                passed = hardware_test.collect(manifest_path, "127.0.0.1", port, args.timeout, args.report, args.log)
            finally:
                if process.poll() is None:
                    process.terminate()
                    try:
                        process.wait(timeout=10)
                    except subprocess.TimeoutExpired:
                        process.kill()
                        process.wait()
        return 0 if passed else 1
    except (OSError, ValueError) as error:
        print(f"qemu verification: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
