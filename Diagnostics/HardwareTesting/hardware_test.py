#!/usr/bin/env python3
"""Build and collect an opt-in MOSA hardware smoke test."""

import argparse
import datetime
import hashlib
import json
import math
import re
import socket
import subprocess
import sys
import time
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MAX_LOG = 4 * 1024 * 1024
RUN_ID = re.compile(r"[0-9a-f]{32}\Z")


def build(architecture, output):
    run_id = uuid.uuid4().hex
    folder = Path(output).resolve() / run_id
    folder.mkdir(parents=True, exist_ok=False)
    launcher = ROOT / "bin" / "Mosa.Tool.Launcher.Console.dll"
    kernel = ROOT / "bin" / f"Mosa.BareMetal.TestWorld.{architecture}.dll"
    projects = ("Mosa.Tool.Launcher.Console", f"Mosa.BareMetal.TestWorld.{architecture}",
                "Mosa.Plug.Korlib", f"Mosa.Plug.Korlib.{architecture}")
    for project in projects:
        subprocess.run(["dotnet", "build", str(ROOT / "Source" / project / (project + ".csproj"))], check=True)
    image = folder / "disk.img"
    binary = folder / "kernel.bin"
    options = f"serialdebug,secondary-processors=0,hardware-run={run_id}"
    command = ["dotnet", str(launcher), str(kernel), f"-{architecture}", "-o0", "-check",
               "-autolaunch-off", "-bootoptions", options, "-o", str(binary), "-image", str(image),
               "-s", f"DefaultFolder={folder}", "-s", f"TemporaryFolder={folder}",
               "-s", f"Image.Folder={folder}"]
    if architecture == "x64":
        command.append("-uefi")
    subprocess.run(command, check=True)
    if not image.is_file() or image.stat().st_size == 0:
        raise RuntimeError("Launcher did not create an image")
    digest = hashlib.sha256()
    with image.open("rb") as image_file:
        for chunk in iter(lambda: image_file.read(1024 * 1024), b""):
            digest.update(chunk)
    manifest = {"version": 1, "run_id": run_id, "architecture": architecture,
                "image": image.name, "sha256": digest.hexdigest()}
    (folder / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(folder / "manifest.json")


class Protocol:
    def __init__(self, run_id, architecture):
        self.run_id = run_id
        self.architecture = architecture
        self.state = 0
        self.error = None
        self.complete = False

    def line(self, line):
        if not line.startswith("MOSA-HW-"):
            if self.state and ("##KILL##" in line or "***Fatal***" in line):
                self.error = "Guest reported a fatal error"
            return
        expected = [f"MOSA-HW-START {self.run_id}", f"MOSA-HW-ARCH {self.architecture}",
                    "MOSA-HW-PASS arithmetic-memory", f"MOSA-HW-END {self.run_id}"]
        if self.state >= len(expected) or line != expected[self.state]:
            self.error = f"Unexpected protocol record: {line[:256]}"
            return
        self.state += 1
        self.complete = self.state == len(expected)


def read_manifest(manifest_path):
    manifest = json.loads(Path(manifest_path).read_text(encoding="utf-8"))
    if (not isinstance(manifest, dict) or manifest.get("version") != 1
            or not isinstance(manifest.get("run_id"), str) or not RUN_ID.fullmatch(manifest["run_id"])
            or manifest.get("architecture") not in ("x86", "x64", "ARM32", "ARM64")):
        raise ValueError("Invalid manifest")
    return manifest


def collect(manifest_path, host, port, timeout, report_path, log_path, deploy=None, restart=None):
    manifest = read_manifest(manifest_path)
    if not math.isfinite(timeout) or timeout <= 0 or not 1 <= port <= 65535:
        raise ValueError("Invalid timeout or TCP port")
    protocol = Protocol(manifest["run_id"], manifest["architecture"])
    deadline = time.monotonic() + timeout
    status = "failed"
    message = ""
    phase = "deployment"
    received = 0
    pending = b""
    # Reserve both paths before deployment or power control.
    with open(log_path, "xb") as log, open(report_path, "x", encoding="utf-8") as report_file:
        try:
            if deploy:
                deploy(deadline - time.monotonic())
            phase = "serial connection"
            connection = None
            while connection is None and time.monotonic() < deadline:
                try:
                    connection = socket.create_connection((host, port), timeout=min(1, max(0.01, deadline - time.monotonic())))
                except ConnectionRefusedError:
                    time.sleep(min(0.1, max(0, deadline - time.monotonic())))
            if connection is None:
                raise TimeoutError("Timed out connecting to serial TCP endpoint")
            with connection:
                if restart:
                    phase = "restart"
                    remaining = deadline - time.monotonic()
                    if remaining <= 0:
                        raise TimeoutError("Timed out before restart")
                    restart(remaining)
                phase = "result collection"
                while not protocol.complete and not protocol.error:
                    remaining = deadline - time.monotonic()
                    if remaining <= 0:
                        raise TimeoutError("Timed out waiting for guest completion")
                    connection.settimeout(remaining)
                    chunk = connection.recv(4096)
                    if not chunk:
                        raise ConnectionError("Serial TCP endpoint disconnected before completion")
                    received += len(chunk)
                    if received > MAX_LOG:
                        raise ValueError("Serial log exceeded size limit")
                    log.write(chunk)
                    pending += chunk
                    while b"\n" in pending and not protocol.complete and not protocol.error:
                        line, pending = pending.split(b"\n", 1)
                        protocol.line(line.rstrip(b"\r").decode("ascii", errors="replace"))
            if protocol.error:
                message = protocol.error
            elif protocol.complete:
                status, message = "passed", "Guest completed smoke test"
        except subprocess.CalledProcessError as error:
            message = f"{phase} command exited with code {error.returncode}"
        except subprocess.TimeoutExpired:
            message = f"{phase} command timed out"
        except (OSError, ValueError) as error:
            message = f"{phase}: {error}"
        report = {"version": 1, "run_id": manifest["run_id"], "architecture": manifest["architecture"],
                  "status": status, "message": message, "timestamp_utc": datetime.datetime.now(datetime.timezone.utc).isoformat(),
                  "log": str(Path(log_path).resolve())}
        json.dump(report, report_file, indent=2)
        report_file.write("\n")
    print(json.dumps(report, indent=2))
    return status == "passed"


def run_automated(args):
    manifest = read_manifest(args.manifest)
    image = Path(args.manifest).resolve().parent / "disk.img"
    if manifest.get("image") != "disk.img" or not image.is_file():
        raise ValueError("Manifest image is missing or invalid")
    digest = hashlib.sha256()
    with image.open("rb") as image_file:
        for chunk in iter(lambda: image_file.read(1024 * 1024), b""):
            digest.update(chunk)
    if digest.hexdigest() != manifest.get("sha256"):
        raise ValueError("Image does not match manifest SHA-256")
    config = json.loads(Path(args.config).read_text(encoding="utf-8"))
    if not isinstance(config, dict):
        raise ValueError("Invalid command configuration")
    commands = []
    for key in ("deploy", "restart"):
        command = config.get(key)
        if not isinstance(command, list) or not command or not all(isinstance(item, str) and item for item in command):
            raise ValueError(f"{key} must be a nonempty array of command arguments")
        if key == "deploy" and not any("{image}" in item for item in command):
            raise ValueError("Deploy command must include {image}")
        replacements = {"{image}": str(image), "{run_id}": manifest["run_id"], "{architecture}": manifest["architecture"]}
        expanded = []
        for item in command:
            for placeholder, value in replacements.items():
                item = item.replace(placeholder, value)
            expanded.append(item)
        commands.append(expanded)
    if not math.isfinite(args.command_timeout) or args.command_timeout <= 0:
        raise ValueError("Invalid command timeout")
    def execute(command, remaining):
        if remaining <= 0:
            raise TimeoutError("Run deadline expired")
        subprocess.run(command, check=True, timeout=min(args.command_timeout, remaining))
    return collect(args.manifest, args.host, args.port, args.timeout, args.report, args.log,
                   deploy=lambda remaining: execute(commands[0], remaining),
                   restart=lambda remaining: execute(commands[1], remaining))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    create = commands.add_parser("build", help="Build an image file; never writes a disk device")
    create.add_argument("--architecture", choices=("x86", "x64"), required=True)
    create.add_argument("--output", required=True, help="Parent directory for the new run")
    receive = commands.add_parser("collect", help="Connect to a serial-to-TCP endpoint")
    receive.add_argument("--manifest", required=True)
    receive.add_argument("--host", required=True)
    receive.add_argument("--port", type=int, required=True)
    receive.add_argument("--timeout", type=float, default=120)
    receive.add_argument("--report", required=True)
    receive.add_argument("--log", required=True)
    automated = commands.add_parser("run", help="Deploy, connect serial, restart, and collect")
    automated.add_argument("--manifest", required=True)
    automated.add_argument("--config", required=True, help="JSON deployment and restart command arrays")
    automated.add_argument("--host", required=True)
    automated.add_argument("--port", type=int, required=True)
    automated.add_argument("--timeout", type=float, default=120)
    automated.add_argument("--command-timeout", type=float, default=60)
    automated.add_argument("--report", required=True)
    automated.add_argument("--log", required=True)
    automated.add_argument("--confirm-deploy-and-restart", action="store_true", required=True)
    args = parser.parse_args()
    try:
        if args.command == "build":
            build(args.architecture, args.output)
            return 0
        if args.command == "run":
            return 0 if run_automated(args) else 1
        return 0 if collect(args.manifest, args.host, args.port, args.timeout, args.report, args.log) else 1
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        print(f"hardware-test: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
