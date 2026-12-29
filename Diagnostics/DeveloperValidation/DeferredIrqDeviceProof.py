# Copyright (c) MOSA Project. Licensed under the New BSD License.

import argparse
import json
import re
import socket
import subprocess
import threading
import time
from pathlib import Path

from qmp import request
from X86NovaNetworkSmoke import validate_output


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("qemu", type=Path)
    parser.add_argument("image", type=Path)
    parser.add_argument("serial", type=Path)
    parser.add_argument("--cores", type=int, default=4)
    parser.add_argument("--timeout", type=int, default=120)
    parser.add_argument("--firmware", type=Path)
    args = parser.parse_args()
    if args.cores < 1:
        parser.error("--cores must be positive")
    firmware = args.firmware.resolve(strict=True) if args.firmware else None
    qemu = args.qemu.resolve(strict=True)
    image = args.image.resolve(strict=True)
    serial = args.serial.resolve()
    if serial.exists():
        raise FileExistsError(serial)
    serial.parent.mkdir(parents=True, exist_ok=True)

    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        port = listener.getsockname()[1]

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
        cpu = "qemu64,+sse4.1,abm,bmi1,bmi2,popcnt,vendor=GenuineIntel" if firmware else "qemu32,+sse4.1,abm,bmi1,bmi2,popcnt"
        command = [str(qemu), "-L", str(qemu.parent), "-cpu", cpu, "-m", "512" if firmware else "256",
                   "-smp", str(args.cores)]
        if firmware:
            command += ["-drive", f"if=pflash,format=raw,readonly=on,file={firmware}"]
        command += ["-drive", f"file={image},format=raw", "-snapshot", "-display", "none",
                    "-serial", f"file:{serial}", "-qmp", f"tcp:127.0.0.1:{port},server=on,wait=off",
                    "-netdev", "user,id=n0", "-device", "e1000,netdev=n0", "-no-reboot", "-no-shutdown"]
        try:
            with subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE) as process:
                try:
                    deadline = time.monotonic() + args.timeout
                    sent = False
                    while time.monotonic() < deadline:
                        output = serial.read_text(errors="replace") if serial.exists() else ""
                        if process.poll() is not None:
                            raise RuntimeError("QEMU exited early: " + process.stderr.read().decode(errors="replace"))
                        if "##KILL##" in output or "***Fatal***" in output:
                            raise RuntimeError("Guest reported a fatal error")
                        if not sent and "M1 I boot interrupts.enabled" in output:
                            with socket.create_connection(("127.0.0.1", port), timeout=10) as connection:
                                connection.settimeout(10)
                                stream = connection.makefile("rwb", buffering=0)
                                json.loads(stream.readline())
                                request(stream, {"execute": "qmp_capabilities"})
                                for _ in range(16):
                                    request(stream, {"execute": "send-key", "arguments": {
                                        "keys": [{"type": "qcode", "data": "a"}], "hold-time": 30}})
                                    time.sleep(0.05)
                            sent = True
                        if "NETWORK-PROBE: done" in output:
                            break
                        time.sleep(0.1)
                    else:
                        raise TimeoutError("Nova network probe did not finish")
                finally:
                    process.terminate()
                    try:
                        process.wait(timeout=5)
                    except subprocess.TimeoutExpired:
                        process.kill()
                        process.wait()
        finally:
            stop.set()
            thread.join()

    if errors:
        raise RuntimeError("UDP echo server failed") from errors[0]
    output = serial.read_text(errors="replace")
    if not sent or "deferred_irq.allocation_counter_selftest observed=1" not in output:
        raise RuntimeError("Keyboard injection or allocation counter self-test was not recorded")
    expected_storm = ("deferred_irq.synthetic_storm rounds=4096 vectors=3 queued=3 received_251=4096 dispatched_251=1 "
                      "received_252=4096 dispatched_252=1 received_253=4096 dispatched_253=1 allocations=0")
    if expected_storm not in output:
        raise RuntimeError("Synthetic coalescing proof was not recorded")
    allocations = re.findall(r"(?m)^deferred_irq\.allocations slot=(\d+) count=(\d+)\s*$", output)
    if ({int(slot) for slot, _ in allocations} != set(range(args.cores)) or len(allocations) != args.cores
            or any(int(count) != 0 for _, count in allocations)):
        raise RuntimeError("Allocation counts were missing or nonzero: " + repr(allocations))
    vectors = {int(vector): (int(received), int(dispatched)) for vector, received, dispatched in
               re.findall(r"(?m)^deferred_irq\.vector vector=(\d+) received=(\d+) dispatched=(\d+)\s*$", output)}
    print("Recorded vector counts:", vectors)
    if vectors.get(33, (0, 0))[0] < 2:
        raise RuntimeError("Injected keyboard interrupts were not recorded")
    if firmware:
        records = re.findall(r"(?m)^pic\.vector slot=(\d+) vector=(\d+) delivered=(\d+) master_eoi=(\d+) slave_eoi=(\d+)\s*$", output)
        pic = {(int(slot), int(vector)): (int(delivered), int(master), int(slave))
               for slot, vector, delivered, master, slave in records}
        if set(pic) != {(slot, vector) for slot in range(args.cores) for vector in range(32, 48)}:
            raise RuntimeError("Missing per-core PIC counters")
        spurious = re.findall(r"(?m)^pic\.spurious slot=(\d+) count=(\d+)\s*$", output)
        if len(spurious) != args.cores or {int(slot) for slot, _ in spurious} != set(range(args.cores)):
            raise RuntimeError("Missing per-core spurious-vector counters")
        for (slot, vector), (delivered, master, slave) in pic.items():
            if delivered != master or slave != (delivered if vector >= 40 else 0):
                raise RuntimeError(f"PIC EOI mismatch on slot {slot} vector {vector}: {(delivered, master, slave)}")
        if any(pic[(slot, 43)][0] == 0 or not any(pic[(slot, vector)][0] for vector in (46, 47))
               for slot in range(args.cores)):
            raise RuntimeError("Both disk and network interrupts were not recorded on every core")
    if vectors.get(43, (0, 0))[0] == 0 or not any(vectors.get(vector, (0, 0))[0] for vector in (46, 47)):
        raise RuntimeError("The run did not record both network IRQ 11 and an IDE disk IRQ")
    validate_output(output, "Intel82540EM", False)
    print("PASS: device IRQ snapshot; sustained per-core delivery remains unverified")


if __name__ == "__main__":
    main()
