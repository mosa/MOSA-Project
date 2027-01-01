#!/usr/bin/env python3
"""Run Nova's full network probe over RISC-V VirtIO-MMIO user networking."""

import pathlib
import re
import select
import socket
import subprocess
import sys
import threading
import time

image = pathlib.Path(sys.argv[1])
log = pathlib.Path(sys.argv[2])
stop = threading.Event()
errors = []
with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as server:
    server.bind(("127.0.0.1", 23001))
    server.settimeout(0.2)

    def echo():
        while not stop.is_set():
            try:
                payload, peer = server.recvfrom(2048)
                server.sendto(payload, peer)
            except socket.timeout:
                continue
            except OSError as error:
                errors.append(error)
                return

    thread = threading.Thread(target=echo)
    thread.start()
    process = subprocess.Popen(
        [
            "qemu-system-riscv64", "-M", "virt", "-m", "128M", "-smp", "1",
            "-display", "none", "-serial", "stdio", "-no-reboot", "-kernel", str(image),
            "-global", "virtio-mmio.force-legacy=off",
            "-netdev", "user,id=mosa-net",
            "-device", "virtio-net-device,netdev=mosa-net,bus=virtio-mmio-bus.0",
        ],
        stdin=subprocess.DEVNULL,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
    )
    data = bytearray()
    deadline = time.monotonic() + 90
    try:
        while time.monotonic() < deadline:
            ready, _, _ = select.select([process.stdout], [], [], 0.2)
            if ready:
                chunk = process.stdout.read1(4096)
                if not chunk:
                    break
                data.extend(chunk)
            if b"NETWORK-PROBE: done" in data or b"##KILL##" in data or process.poll() is not None:
                break
    finally:
        stop.set()
        thread.join()
        if process.poll() is None:
            process.terminate()
            try:
                process.wait(timeout=3)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()
        log.write_bytes(data)

text = data.decode(errors="replace")
print(text[text.find("MOSA BareMetal"):])
required = [
    'M1 I network device.selected name="VIRTIO_NET"',
    "M1 I network dhcp.lease_acquired",
    "M1 I network configuration.address ipv4=10.0.2.15",
    "M1 I network configuration.subnet_mask ipv4=255.255.255.0",
    "M1 I network configuration.gateway ipv4=10.0.2.2",
    "M1 I network configuration.dns_server ipv4=10.0.2.3",
    'M1 D network arp.received operation="reply"',
    "M1 I network ping.passed",
    "M1 I network udp.echo.passed",
    "M1 I network udp.burst.passed echoed=255",
    'M1 D network metric name="malformed_drops" value=0',
    'M1 D network metric name="bad_checksum_drops" value=0',
    'M1 D network metric name="pool_in_use" value=0',
    "M1 I network probe.complete",
    "NETWORK-PROBE: done",
]
missing = [marker for marker in required if marker not in text]
if errors or missing or "##KILL##" in text or "riscv64.trap" in text or not re.search(r"(?m)^NETWORK-PROBE: DNS address [1-9][0-9]*\s*$", text):
    print("Missing:", missing, "Errors:", errors)
    raise SystemExit(1)
for counter in ("device_rx_packets", "device_tx_packets", "device_rx_bytes", "device_tx_bytes"):
    match = re.search(rf'(?m)^M1 D network metric name="{counter}" value=([1-9][0-9]*)\s*$', text)
    if match is None:
        raise SystemExit("Missing nonzero network counter: " + counter)
