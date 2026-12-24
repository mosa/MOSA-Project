# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Exercise the opt-in Nova network probe under QEMU user networking.

Usage: python X86NovaNetworkSmoke.py QEMU IMAGE [e1000|virtio|vmxnet3|e1000-slot25|e1000-function7|both] [--static]
Build IMAGE with -video -video-width 640 -video-height 480 and
-bootoptions serialdebug,network-probe=1,ui=gui,wallpaper=none,wallpaper-only=1.
For --static, additionally set network-dhcp=0,network-ip=10.0.2.15,
network-mask=255.255.255.0,network-gateway=10.0.2.2,network-dns=10.0.2.3.
The host UDP port 23001 must be available; an echo server is started here.
"""

import re
import socket
import subprocess
import sys
import tempfile
import threading
import time
from pathlib import Path


MODELS = {
    "e1000": ("e1000", "Intel82540EM", ()),
    "virtio": ("virtio-net-pci,disable-legacy=on", "VIRTIO_NET", ()),
    "vmxnet3": ("vmxnet3", "VMwareVMXNET3", ()),
    "e1000-slot25": ("e1000,addr=19.0", "Intel82540EM", ()),
    "e1000-function7": ("e1000,addr=19.7", "Intel82540EM",
                        ("-device", "pci-testdev,addr=19.0,multifunction=on")),
}


def run(qemu, image, model, expected_device, extra_devices, directory, static):
    serial = directory / (expected_device + ".log")
    stderr = directory / (expected_device + ".stderr")
    command = [str(qemu), "-L", str(qemu.parent), "-cpu", "qemu32,+sse4.1,abm,bmi1,bmi2,popcnt",
               "-m", "256", "-drive", "file=" + str(image) + ",format=raw", "-snapshot",
               "-display", "none", "-serial", "file:" + str(serial), "-netdev", "user,id=n0",
               *extra_devices, "-device", model + ",netdev=n0", "-no-reboot", "-no-shutdown"]
    with stderr.open("wb") as errors, subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=errors) as process:
        output = ""
        try:
            deadline = time.monotonic() + 90
            while time.monotonic() < deadline:
                output = serial.read_text(errors="replace") if serial.exists() else ""
                if "NETWORK-PROBE: done" in output or "##KILL##" in output or process.poll() is not None:
                    break
                time.sleep(0.1)
            else:
                print("Timed out waiting for the network probe")
        finally:
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()
        errors.flush()
    print(output)
    required = (
        "NETWORK-PROBE: device " + expected_device,
        "NETWORK-PROBE: " + ("static fallback configured" if static else "DHCP lease acquired"),
        "NETWORK-PROBE: address 10.0.2.15",
        "NETWORK-PROBE: subnet mask 255.255.255.0",
        "NETWORK-PROBE: gateway 10.0.2.2",
        "NETWORK-PROBE: DNS server 10.0.2.3",
        "NETWORK-ARP: reply",
        "NETWORK-PROBE: ping passed",
        "NETWORK-PROBE: UDP echo passed",
        "NETWORK-PROBE: UDP burst passed",
        "NETWORK-PROBE: malformed 0",
        "NETWORK-PROBE: bad checksums 0",
        "NETWORK-PROBE: pool in use 0",
        "NETWORK-PROBE: done",
    )
    lines = set(output.splitlines())
    missing = [line for line in required if line not in lines]
    if "##KILL##" in output or missing or not re.search(r"(?m)^NETWORK-PROBE: DNS address [1-9][0-9]*\s*$", output):
        raise RuntimeError("Network probe failed; missing: " + ", ".join(missing) + "\n" + stderr.read_text(errors="replace"))
    for device_counter, stack_counter in (("device RX packets", "ethernet RX"),
                                          ("device RX bytes", "ethernet RX bytes"),
                                          ("device TX packets", "ethernet TX"),
                                          ("device TX bytes", "ethernet TX bytes")):
        device_match = re.search(r"(?m)^NETWORK-PROBE: " + device_counter + r" ([0-9]+)\s*$", output)
        stack_match = re.search(r"(?m)^NETWORK-PROBE: " + stack_counter + r" ([0-9]+)\s*$", output)
        if not device_match or not stack_match or int(device_match.group(1)) == 0 or device_match.group(1) != stack_match.group(1):
            raise RuntimeError("Network device counter mismatch: " + device_counter + " vs " + stack_counter)
    print("PASS: " + expected_device)


def main():
    args = sys.argv[1:]
    static = "--static" in args
    if static:
        args.remove("--static")
    if len(args) not in (2, 3) or (len(args) == 3 and args[2] not in (*MODELS, "both")):
        raise SystemExit(__doc__)
    qemu, image = (Path(arg).resolve(strict=True) for arg in args[:2])
    choice = args[2] if len(args) == 3 else "both"
    stop = threading.Event()
    errors = []
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as server:
        server.bind(("127.0.0.1", 23001))
        server.settimeout(0.2)

        def echo():
            while not stop.is_set():
                try:
                    data, peer = server.recvfrom(2048)
                    server.sendto(data, peer)
                except socket.timeout:
                    continue
                except OSError as error:
                    errors.append(error)
                    return

        thread = threading.Thread(target=echo)
        thread.start()
        try:
            with tempfile.TemporaryDirectory(prefix="mosa-network-") as temporary:
                for name in (("e1000", "virtio") if choice == "both" else (choice,)):
                    model, device, extra_devices = MODELS[name]
                    run(qemu, image, model, device, extra_devices, Path(temporary), static)
                    if errors:
                        raise RuntimeError("UDP echo server failed") from errors[0]
        finally:
            stop.set()
            thread.join()


if __name__ == "__main__":
    main()
