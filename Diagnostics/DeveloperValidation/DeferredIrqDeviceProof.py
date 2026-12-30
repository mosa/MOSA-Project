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


def validate_ioapic(output, cores, require_shared_devices=False):
    target = re.search(r"(?m)^ioapic\.proof\.target gsi=(\d+) vector=(\d+) slot=(\d+) apic_id=(\d+)\s*$", output)
    if not target:
        raise RuntimeError("Missing IOAPIC target record")
    gsi, vector, target_slot, apic_id = map(int, target.groups())
    if target_slot == 0 or target_slot >= cores:
        raise RuntimeError("Invalid IOAPIC target slot")
    if f"ioapic.proof.unmasked gsi={gsi} vector={vector}" not in output:
        raise RuntimeError("Missing IOAPIC unmask record")
    traffic = re.search(r"(?m)^ioapic\.proof\.masked_traffic tx_packets=(\d+)\s*$", output)
    if not traffic or int(traffic.group(1)) == 0:
        raise RuntimeError("No traffic was sent while the IRQ was masked")
    records = re.findall(r"(?m)^ioapic\.proof phase=(before|masked|complete) slot=(\d+) vector=(\d+) "
                         r"delivered=(\d+) claimed=(\d+) unclaimed=(\d+) eoi=(\d+)\s*$", output)
    snapshots = {(phase, int(slot)): tuple(map(int, (delivered, claimed, unclaimed, eoi)))
                 for phase, slot, v, delivered, claimed, unclaimed, eoi in records if int(v) == vector}
    expected = {(phase, slot) for phase in ("before", "masked", "complete") for slot in range(cores)}
    if len(records) != len(expected) or set(snapshots) != expected:
        raise RuntimeError("Missing or duplicate IOAPIC snapshots")
    for slot in range(cores):
        before, masked, complete = (snapshots[(phase, slot)] for phase in ("before", "masked", "complete"))
        if before != masked:
            raise RuntimeError(f"IRQ delivered while masked on slot {slot}: {before} -> {masked}")
        delta = tuple(after - start for start, after in zip(before, complete))
        if any(value < 0 for value in delta) or delta[0] != delta[1] + delta[2] or delta[0] != delta[3]:
            raise RuntimeError(f"IOAPIC delivery/EOI mismatch on slot {slot}: {delta}")
        if slot == target_slot:
            if delta[0] < 2 or delta[1] != delta[0] or delta[2] != 0:
                raise RuntimeError(f"Expected repeated claimed delivery on target slot: {delta}")
        elif delta != (0, 0, 0, 0):
            raise RuntimeError(f"Targeted IRQ delivered on non-target slot {slot}: {delta}")
    shared_records = re.findall(r"(?m)^ioapic\.proof\.shared slot=(\d+) calls=(\d+)\s*$", output)
    shared = {int(slot): int(calls) for slot, calls in shared_records}
    if len(shared_records) != cores or set(shared) != set(range(cores)):
        raise RuntimeError("Missing or duplicate shared-handler records")
    for slot in range(cores):
        if shared[slot] != snapshots[("complete", slot)][0]:
            raise RuntimeError(f"Shared handler did not observe every delivery on slot {slot}")
    observed = re.findall(r"(?m)^ioapic\.proof\.observed slot=(\d+) vector=(\d+) delivered=(\d+) "
                          r"claimed=(\d+) unclaimed=(\d+) eoi=(\d+)\s*$", output)
    untargeted = False
    for slot, observed_vector, delivered, claimed, unclaimed, eoi in observed:
        slot, observed_vector, delivered, claimed, unclaimed, eoi = map(
            int, (slot, observed_vector, delivered, claimed, unclaimed, eoi))
        if delivered != eoi or (observed_vector != 32 and delivered != claimed + unclaimed):
            raise RuntimeError("IOAPIC observed-vector counter mismatch")
        if observed_vector not in (32, vector):
            if slot != 0:
                raise RuntimeError("Untargeted IRQ arrived on a non-BSP slot")
            untargeted = True
    if not untargeted:
        raise RuntimeError("No untargeted device IRQ was observed on the BSP")
    if require_shared_devices:
        if f"ioapic.proof.shared_devices gsi={gsi} count=2" not in output:
            raise RuntimeError("Two real devices were not recorded on the target GSI")
        pci = re.findall(r"(?m)^M1 I pci device\.discovered bus=0x0 slot=0x3 function=0x([01]) "
                         r"vendor=0x8086 device=0x100E [^\r\n]* irq=0x([0-9A-Fa-f]+)\s*$", output)
        if len(pci) != 2 or {function for function, _ in pci} != {"0", "1"} or len({int(irq, 16) for _, irq in pci}) != 1:
            raise RuntimeError("Two distinct e1000 PCI functions with the same IRQ were not recorded")
        claims = re.findall(r"(?m)^ioapic\.proof\.device_claims phase=(before|first|second) slot=(\d+) "
                            r"first=(\d+) second=(\d+)\s*$", output)
        phases = {(phase, int(slot)): (int(first), int(second)) for phase, slot, first, second in claims}
        expected_phases = {(phase, slot) for phase in ("before", "first", "second") for slot in range(cores)}
        if len(claims) != len(expected_phases) or set(phases) != expected_phases:
            raise RuntimeError("Missing or duplicate per-device claims")
        for slot in range(cores):
            before, first, second = (phases[(phase, slot)] for phase in ("before", "first", "second"))
            if any(first[i] < before[i] or second[i] < first[i] for i in range(2)):
                raise RuntimeError("Per-device claims decreased")
            if slot == target_slot:
                if first[0] <= before[0] or first[1] != before[1] or second[1] <= first[1]:
                    raise RuntimeError(f"Distinct NIC interrupts not demonstrated: {before}, {first}, {second}")
            elif second != before:
                raise RuntimeError(f"Shared-device interrupt claimed on non-target slot {slot}")
        print(f"PASS: two devices independently claimed shared GSI {gsi}: "
              f"{phases[('before', target_slot)]} -> {phases[('first', target_slot)]} -> {phases[('second', target_slot)]}")
        validate_output(output, "Intel82540EM", False, 1, 60)
    else:
        validate_output(output, "Intel82540EM", False)
    print(f"PASS: IOAPIC GSI {gsi}, vector {vector}, slot {target_slot}, APIC ID {apic_id}; "
          f"target counters {snapshots[('complete', target_slot)]}, shared calls {shared[target_slot]}")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("qemu", type=Path)
    parser.add_argument("image", type=Path)
    parser.add_argument("serial", type=Path)
    parser.add_argument("--cores", type=int, default=4)
    parser.add_argument("--timeout", type=int, default=120)
    parser.add_argument("--firmware", type=Path)
    parser.add_argument("--ioapic", action="store_true", help="validate IOAPIC target, masking, shared handlers and EOI")
    parser.add_argument("--shared-devices", action="store_true", help="require two real NICs on the same IOAPIC line")
    args = parser.parse_args()
    if args.cores < 1:
        parser.error("--cores must be positive")
    if args.shared_devices and not args.ioapic:
        parser.error("--shared-devices requires --ioapic")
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
                    "-netdev", "user,id=n0"]
        if args.shared_devices:
            command += ["-device", "e1000,netdev=n0,addr=03.0,multifunction=on,mac=52:54:00:12:34:56",
                        "-netdev", "user,id=n1", "-device", "e1000,netdev=n1,addr=03.1,mac=52:54:00:12:34:57"]
        else:
            command += ["-device", "e1000,netdev=n0"]
        command += ["-no-reboot", "-no-shutdown"]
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
    if args.ioapic:
        validate_ioapic(output, args.cores, args.shared_devices)
        return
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
