#!/usr/bin/env python3
# Copyright (c) MOSA Project. Licensed under the New BSD License.
"""Build and boot the normal x86 Starter kernel with PVH and VirtIO-MMIO.

This validates one-vCPU ELF64/EM_386 PVH startup and modern VirtIO-MMIO network
initialization under QEMU microvm. It does not validate packet I/O, interrupt
routing, timers, SMP, x64, Firecracker, Dragonball, or physical hardware.
"""

import argparse
import os
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2]
PT_LOAD = 1
PT_NOTE = 4
EM_386 = 3
XEN_PHYS32_ENTRY = 18


def run(command, *, cwd=None, env=None, timeout=180):
    print("+", " ".join(str(part) for part in command), flush=True)
    result = subprocess.run([str(part) for part in command], cwd=cwd, env=env,
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                            text=True, timeout=timeout)
    if result.stdout:
        print(result.stdout, end="")
    if result.returncode != 0:
        raise RuntimeError(f"Command failed with exit code {result.returncode}: {command}")
    return result.stdout


def u16(data, offset):
    return struct.unpack_from("<H", data, offset)[0]


def u32(data, offset):
    return struct.unpack_from("<I", data, offset)[0]


def u64(data, offset):
    return struct.unpack_from("<Q", data, offset)[0]


def check_pvh_elf(path):
    data = path.read_bytes()
    if data[:4] != b"\x7fELF" or data[4] != 2 or data[5] != 1:
        raise RuntimeError("PVH image is not little-endian ELF64")
    if u16(data, 18) != EM_386:
        raise RuntimeError("PVH image does not target EM_386")

    entry = u64(data, 24)
    program_offset = u64(data, 32)
    program_size = u16(data, 54)
    program_count = u16(data, 56)
    if program_size != 56:
        raise RuntimeError("Unexpected ELF64 program-header size")

    loads = []
    notes = []
    for index in range(program_count):
        at = program_offset + index * program_size
        kind = u32(data, at)
        item = {
            "offset": u64(data, at + 8),
            "address": u64(data, at + 16),
            "physical": u64(data, at + 24),
            "file_size": u64(data, at + 32),
            "memory_size": u64(data, at + 40),
            "alignment": u64(data, at + 48),
        }
        if kind == PT_LOAD:
            loads.append(item)
        elif kind == PT_NOTE:
            notes.append((at, item))

    if len(notes) != 1:
        raise RuntimeError(f"Expected one PVH PT_NOTE, found {len(notes)}")
    note_at, note = notes[0]
    if note["alignment"] != 4 or note["file_size"] != 24 or note["memory_size"] != 24:
        raise RuntimeError("Invalid PVH note size or alignment")
    if note["address"] == 0 or note["address"] != note["physical"]:
        raise RuntimeError("PVH note is not loaded at a valid physical address")

    offset = note["offset"]
    address = note["address"]
    size = note["file_size"]
    if not any(offset >= load["offset"] and offset + size <= load["offset"] + load["file_size"] and
               address >= load["address"] and address + size <= load["address"] + load["memory_size"]
               for load in loads):
        raise RuntimeError("PVH note is not contained in a file-backed PT_LOAD segment")

    if (u32(data, offset) != 4 or u32(data, offset + 4) != 8 or
            u32(data, offset + 8) != XEN_PHYS32_ENTRY or data[offset + 12:offset + 16] != b"Xen\0"):
        raise RuntimeError("Invalid Xen PVH note header")
    descriptor = u64(data, offset + 16)
    if descriptor != entry or not 0x100000 <= entry < 0x100000000:
        raise RuntimeError("PVH note entry does not match the loaded 32-bit ELF entry")
    if not any(load["address"] <= entry < load["address"] + load["memory_size"] for load in loads):
        raise RuntimeError("PVH entry is outside all loadable segments")

    first_kib = data[:8192]
    if struct.pack("<I", 0x1BADB002) in first_kib or struct.pack("<I", 0xE85250D6) in first_kib:
        raise RuntimeError("PVH image unexpectedly contains a Multiboot header")
    print(f"PVH ELF ABI passed: entry=0x{entry:x}, note=0x{address:x}, file=0x{offset:x}")


def wait_for_markers(process, serial, qemu_log, required, forbidden, timeout):
    deadline = time.monotonic() + timeout
    output = b""
    while time.monotonic() < deadline:
        if serial.exists():
            output = serial.read_bytes()
            for marker in forbidden:
                if marker in output:
                    raise RuntimeError("Guest reported failure: " + output.decode(errors="replace"))
            if all(marker in output for marker in required):
                return output
        if process.poll() is not None:
            error = qemu_log.read_text(errors="replace") if qemu_log.exists() else ""
            raise RuntimeError("QEMU exited before all markers appeared: " + output.decode(errors="replace") + error)
        time.sleep(0.1)
    error = qemu_log.read_text(errors="replace") if qemu_log.exists() else ""
    raise RuntimeError("Timed out waiting for guest markers: " + output.decode(errors="replace") + error)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--qemu", type=Path, required=True, help="Path to qemu-system-i386")
    parser.add_argument("--firmware", type=Path, required=True, help="Directory containing qboot.rom and multiboot ROMs")
    parser.add_argument("--library-path", help="Optional QEMU LD_LIBRARY_PATH entries, separated by os.pathsep")
    parser.add_argument("--module-dir", type=Path, help="Optional QEMU module directory")
    parser.add_argument("--output", type=Path, help="Preserve build/log artifacts in this directory")
    parser.add_argument("--timeout", type=float, default=45, help="Guest marker timeout in seconds")
    parser.add_argument("--skip-build", action="store_true", help="Reuse --output/starter-pvh.bin")
    parser.add_argument("--two-devices", action="store_true", help="Attach two network transports in adjacent MMIO slots")
    args = parser.parse_args()

    qemu = args.qemu.resolve(strict=True)
    firmware = args.firmware.resolve(strict=True)
    for name in ("qboot.rom", "multiboot.bin", "multiboot_dma.bin", "kvmvapic.bin"):
        if not (firmware / name).is_file():
            raise RuntimeError(f"Missing QEMU firmware file: {firmware / name}")

    temporary = None
    if args.output:
        work = args.output.resolve()
        work.mkdir(parents=True, exist_ok=True)
    else:
        temporary = tempfile.TemporaryDirectory(prefix="mosa-pvh-mmio-")
        work = Path(temporary.name)

    try:
        image = work / "starter-pvh.bin"
        if not args.skip_build:
            run(["dotnet", "build", ROOT / "Source/Mosa.BareMetal.Starter.86/Mosa.BareMetal.Starter.x86.csproj",
                 "--nologo", "-v:minimal"], cwd=ROOT)
            run(["dotnet", "build", ROOT / "Source/Mosa.Tool.Compiler/Mosa.Tool.Compiler.csproj",
                 "--nologo", "-v:minimal"], cwd=ROOT)
            run(["dotnet", ROOT / "bin/Mosa.Tool.Compiler.dll", ROOT / "bin/Mosa.BareMetal.Starter.x86.dll",
                 "-x86", "-o0", "-pvh", "-bin", "-cores", "1", "-path", ROOT / "bin",
                 "-o", image, "-s", f"DefaultFolder={work}", "-s", f"TemporaryFolder={work}"], cwd=ROOT / "bin")
        if not image.is_file() or image.stat().st_size == 0:
            raise RuntimeError("PVH image was not produced")
        check_pvh_elf(image)

        serial = work / "serial.log"
        qemu_log = work / "qemu.log"
        serial.unlink(missing_ok=True)
        command = [qemu, "-L", firmware,
                   "-M", "microvm,acpi=off,pic=on,pit=on,rtc=on",
                   "-global", "virtio-mmio.force-legacy=off",
                   "-cpu", "qemu32,+sse4.1,+abm,+bmi1,+bmi2,+popcnt",
                   "-m", "128M", "-smp", "1", "-kernel", image,
                   "-append", "secondary-processors=0,serialdebug",
                   "-netdev", "user,id=mosa-net", "-device", "virtio-net-device,netdev=mosa-net"]
        if args.two_devices:
            command += ["-netdev", "user,id=mosa-net-2", "-device", "virtio-net-device,netdev=mosa-net-2"]
        command += ["-display", "none", "-monitor", "none", "-serial", f"file:{serial}", "-no-reboot"]
        env = os.environ.copy()
        if args.library_path:
            env["LD_LIBRARY_PATH"] = args.library_path + (
                os.pathsep + env["LD_LIBRARY_PATH"] if env.get("LD_LIBRARY_PATH") else "")
        if args.module_dir:
            env["QEMU_MODULE_DIR"] = str(args.module_dir.resolve(strict=True))
        with qemu_log.open("wb") as log, subprocess.Popen([str(part) for part in command], env=env,
                                                          stdout=log, stderr=subprocess.STDOUT) as process:
            try:
                output = wait_for_markers(process, serial, qemu_log,
                    required=(b"##PASS##", b'M1 D device driver.initialized name="VIRTIO_NET', b"MMIO version: 2", b"MMIO device ID: 1"),
                    forbidden=(b"***Fatal***", b"##KILL##", b"##FAIL##"),
                    timeout=args.timeout)
            finally:
                if process.poll() is None:
                    process.terminate()
                    try:
                        process.wait(timeout=5)
                    except subprocess.TimeoutExpired:
                        process.kill()
                        process.wait(timeout=5)
        text = output.decode(errors="replace")
        if "virtio_mmio.device=" not in text:
            raise RuntimeError("QEMU did not supply an explicit VirtIO-MMIO inventory entry")
        expected_initializations = 2 if args.two_devices else 1
        if text.count('M1 D device driver.initialized name="VIRTIO_NET') != expected_initializations:
            raise RuntimeError(f"Expected {expected_initializations} MMIO network initializations")
        if args.two_devices and text.count("MMIO device ID: 1") != 2:
            raise RuntimeError("Expected identity reads for both MMIO network devices")
        print("PVH microvm/MMIO initialization validation passed.")
        print("Scope: one-vCPU x86 PVH boot and MMIO network initialization only; no packet I/O or interrupt validation.")
        return 0
    except (OSError, RuntimeError, subprocess.SubprocessError) as error:
        print(f"PVH microvm/MMIO validation failed: {error}", file=sys.stderr)
        return 1
    finally:
        if temporary is not None:
            temporary.cleanup()


if __name__ == "__main__":
    sys.exit(main())
