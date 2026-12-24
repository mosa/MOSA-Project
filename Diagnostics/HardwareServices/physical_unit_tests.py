#!/usr/bin/env python3
# Copyright (c) MOSA Project. Licensed under the New BSD License.
"""Prepare and run an x86 physical PXE unit-test session without controlling power."""

import argparse
import ipaddress
import pathlib
import queue
import re
import shutil
import subprocess
import sys
import threading
import time

ROOT = pathlib.Path(__file__).resolve().parents[2]


class Service:
    def __init__(self, name, args, messages):
        self.name = name
        self.messages = messages
        self.process = subprocess.Popen(args, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                        text=True, encoding="utf-8", errors="replace", bufsize=1)
        self.reader = threading.Thread(target=self._read, daemon=True)
        self.reader.start()

    def _read(self):
        for line in self.process.stdout:
            self.messages.put((self.name, line.rstrip("\r\n")))

    def stop(self):
        if self.process.poll() is None:
            self.process.terminate()
            try:
                self.process.wait(timeout=10)
            except subprocess.TimeoutExpired:
                self.process.kill()
                self.process.wait(timeout=10)
        self.reader.join(timeout=2)
        self.process.stdout.close()


def wait_for(messages, services, name, text, timeout, emit):
    deadline = time.monotonic() + timeout
    while True:
        remaining = deadline - time.monotonic()
        if remaining <= 0:
            raise TimeoutError(f"Timed out waiting for {name}: {text}")
        try:
            source, line = messages.get(timeout=min(0.2, remaining))
            emit(f"[{source}] {line}")
            if source == name and text in line:
                return
        except queue.Empty:
            pass
        for service in services:
            if service.process.poll() is not None:
                raise RuntimeError(f"{service.name} exited before readiness (code {service.process.returncode})")


def run(args):
    address = ipaddress.IPv4Address(args.address)
    if address.is_unspecified or address.is_loopback or address.is_multicast:
        raise ValueError("PXE address must be a specific non-loopback IPv4 address")
    if not re.fullmatch(r"(?:[0-9a-fA-F]{2}:){5}[0-9a-fA-F]{2}", args.mac):
        raise ValueError("MAC must be six colon-separated hexadecimal bytes")
    mac = bytes.fromhex(args.mac.replace(":", ""))
    if mac[0] & 1 or not any(mac):
        raise ValueError("MAC must be a nonzero unicast address")
    if not 1 <= args.serial_port <= 65535 or not 1 <= args.timeout <= 2147483 or args.compile_timeout <= 0:
        raise ValueError("Serial TCP port and timeouts must be positive and valid")
    if not args.filter.strip():
        raise ValueError("A unit-test filter is required")
    for path in (args.ipxe, args.memdisk, args.tool, args.runner):
        if not path.is_file():
            raise FileNotFoundError(f"Required file not found: {path}")
    run_dir = args.output.resolve()
    run_dir.mkdir(parents=True, exist_ok=False)
    stage = run_dir / "pxe"
    stage.mkdir()
    shutil.copyfile(args.ipxe, stage / "undionly.kpxe")
    shutil.copyfile(args.memdisk, stage / "memdisk")
    (stage / "boot.ipxe").write_text("#!ipxe\nkernel memdisk harddisk raw\ninitrd unit-tests.img\nboot\n", encoding="ascii")
    image = stage / "unit-tests.img"
    runtime = run_dir / "runtime"
    runtime.mkdir()
    messages = queue.Queue()
    services = []
    log = (run_dir / "session.log").open("x", encoding="utf-8", buffering=1)

    def emit(message):
        print(message, flush=True)
        print(message, file=log, flush=True)

    def start(name, command):
        service = Service(name, command, messages)
        services.append(service)
        return service

    try:
        bridge = start("serial", ["dotnet", str(args.tool), "serial", args.com, "127.0.0.1", str(args.serial_port)])
        wait_for(messages, services, bridge.name, "waiting for one TCP client", 15, emit)
        runner = start("tests", ["dotnet", str(args.runner), "-x86", f"-o{args.optimization}", "-check",
                                 "-filter", args.filter, "-image", str(image), "-physical-tcp", "127.0.0.1",
                                 str(args.serial_port), "-s", f"DefaultFolder={runtime}", "-s", f"TemporaryFolder={runtime}",
                                 "-s", f"Image.Folder={runtime}", "-s", f"UnitTest.Connection.TimeOut={args.timeout * 1000}"])
        wait_for(messages, services, runner.name, "Physical unit-test image ready:", args.compile_timeout, emit)
        if not image.is_file() or image.stat().st_size == 0:
            raise RuntimeError("The compiled unit-test image is missing or empty")
        wait_for(messages, services, bridge.name, "Serial client connected", 15, emit)
        tftp = start("tftp", ["dotnet", str(args.tool), "tftp", str(address), "69", str(stage)])
        wait_for(messages, services, tftp.name, "TFTP listening", 15, emit)
        for port in (67, 4011):
            proxy = start(f"dhcp-{port}", ["dotnet", str(args.tool), "proxydhcp", str(address), str(port),
                                            str(address), args.mac, "undionly.kpxe", "BOOTX64.EFI", "boot.ipxe"])
            wait_for(messages, services, proxy.name, "ProxyDHCP listening", 15, emit)
        emit("[physical] Services ready. Start the target's BIOS PXE boot now; no power command was sent.")
        while runner.process.poll() is None:
            try:
                source, line = messages.get(timeout=0.2)
                emit(f"[{source}] {line}")
            except queue.Empty:
                pass
            for service in services:
                if service is not runner and service.process.poll() is not None:
                    if service is bridge:
                        try:
                            runner.process.wait(timeout=2)
                            break
                        except subprocess.TimeoutExpired:
                            pass
                    raise RuntimeError(f"{service.name} exited unexpectedly (code {service.process.returncode})")
        runner.reader.join(timeout=2)
        while not messages.empty():
            source, line = messages.get_nowait()
            emit(f"[{source}] {line}")
        if runner.process.returncode != 0:
            raise RuntimeError(f"Unit tests failed or were incomplete (exit {runner.process.returncode})")
        emit("[physical] Unit-test runner reported success.")
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        emit(f"[physical] ERROR: {error}")
        raise
    finally:
        cleanup_failed = False
        prior_error = sys.exc_info()[0] is not None
        for service in reversed(services):
            try:
                service.stop()
            except (OSError, subprocess.SubprocessError) as error:
                cleanup_failed = True
                emit(f"[physical] ERROR: Could not stop {service.name}: {error}")
        log.close()
        if cleanup_failed and not prior_error:
            raise RuntimeError("One or more services could not be stopped")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--address", required=True, help="Host IPv4 address on the target network")
    parser.add_argument("--mac", required=True, help="Target Ethernet MAC")
    parser.add_argument("--com", required=True, help="Host serial port connected to target COM1")
    parser.add_argument("--ipxe", type=pathlib.Path, required=True, help="BIOS undionly.kpxe file")
    parser.add_argument("--memdisk", type=pathlib.Path, required=True, help="MEMDISK boot file")
    parser.add_argument("--output", type=pathlib.Path, required=True, help="New run directory; must not exist")
    parser.add_argument("--filter", required=True, help="Unit-test method filter")
    parser.add_argument("--optimization", type=int, choices=range(10), default=0)
    parser.add_argument("--serial-port", type=int, default=4000, help="Loopback TCP port for the serial bridge")
    parser.add_argument("--timeout", type=int, default=300, help="Connection and guest-ready timeout in seconds")
    parser.add_argument("--compile-timeout", type=int, default=900, help="Image compilation timeout in seconds")
    parser.add_argument("--tool", type=pathlib.Path, default=ROOT / "bin" / "Mosa.Tool.HardwareServices.dll")
    parser.add_argument("--runner", type=pathlib.Path, default=ROOT / "bin" / "Mosa.Utility.UnitTests.dll")
    args = parser.parse_args()
    try:
        run(args)
        return 0
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        print(f"[physical] ERROR: {error}", file=sys.stderr, flush=True)
        return 1
    except KeyboardInterrupt:
        print("[physical] Interrupted.", file=sys.stderr, flush=True)
        return 130


if __name__ == "__main__":
    sys.exit(main())
