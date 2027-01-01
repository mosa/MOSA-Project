# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Compile and interact with the x64 Nova desktop in QEMU."""

import argparse
import json
from pathlib import Path
import re
import socket
import subprocess
import sys
import tempfile
import time
from functools import partial

from qmp import request as qmp_request

ROOT = Path(__file__).resolve().parents[2]


def cpu_monitor_text_position(width, height):
    work_height = height - 32
    monitor_top = 4 + 53 + 4
    monitor_width = min(560, (width - 32) // 2)
    monitor_height = min(362, (work_height - monitor_top - 24) // 2)
    client_height = monitor_height - 26
    if client_height < 150:
        return None
    return width - monitor_width, monitor_top + monitor_height + 12 + 26 + client_height - 108 + 3 + 32


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--optimization", type=int, choices=range(10), default=0)
    parser.add_argument("--timeout", type=float, default=120)
    parser.add_argument("--processors", type=int, choices=range(1, 17), default=1,
                        help="QEMU core count")
    parser.add_argument("--threads", type=int, choices=range(1, 17), default=1,
                        help="threads per QEMU core")
    parser.add_argument("--disable-secondary-processors", action="store_true")
    parser.add_argument("--screen", type=Path)
    parser.add_argument("--startup-only", action="store_true", help="verify the VGA driver and visible initial desktop only")
    parser.add_argument("--virtio", action="store_true", help="use the experimental VirtIO GPU path")
    parser.add_argument("--resize", action="store_true", help="resize the Windows SDL window twice (requires --virtio)")
    parser.add_argument("--wallpaper", action="store_true", help="verify procedural wallpaper completion")
    args = parser.parse_args()
    if args.resize and (not args.virtio or sys.platform != "win32"):
        parser.error("--resize requires --virtio on Windows")
    logical_processors = args.processors * args.threads
    if logical_processors > 255:
        parser.error("the x64 scheduler supports at most 255 processor slots")
    bin_dir = ROOT / "bin"
    qemu_dir = ROOT / "Tools" / "qemu"
    qemu = qemu_dir / "qemu-system-x86_64.exe"
    firmware = qemu_dir / "share" / "edk2-x86_64-code.fd"
    with tempfile.TemporaryDirectory(prefix="mosa-x64-nova-") as temporary:
        work = Path(temporary)
        image, binary, serial, screen = (work / name for name in ("disk.img", "kernel.bin", "serial.log", "screen.ppm"))
        options = "serialdebug,ui=gui"
        if args.virtio:
            options += ",virtio-dma=identity,windowsdisplay=virtio"
        if args.wallpaper:
            options += ",wallpaper=mosa"
        if args.disable_secondary_processors:
            options += ",secondary-processors=1,experimental-secondary-scheduler=1,secondary-processors=0"
        elif logical_processors > 1:
            options += ",x64-smp-test=1"
        command = ["dotnet", str(bin_dir / "Mosa.Tool.Launcher.Console.dll"), str(bin_dir / "Mosa.BareMetal.Nova.x64.dll"),
                   "-x64", "-uefi", f"-o{args.optimization}", "-check", "-autolaunch-off",
                   "-bootoptions", options, "-o", str(binary), "-image", str(image),
                   "-s", f"DefaultFolder={work}", "-s", f"TemporaryFolder={work}", "-s", f"Image.Folder={work}"]
        subprocess.run(command, cwd=ROOT, check=True, timeout=300)
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        cpu = "qemu64,+sse4.1,abm,bmi1,bmi2,popcnt"
        if logical_processors > 1:
            cpu += ",vendor=GenuineIntel"
        guest = [str(qemu), "-cpu", cpu, "-smp", f"{logical_processors},cores={args.processors},threads={args.threads}", "-m", "512", "-drive",
                 "if=pflash,format=raw,readonly=on,file=" + str(firmware), "-drive", "format=raw,file=" + str(image),
                 "-snapshot", "-display", "sdl" if args.resize else "none", "-serial", "file:" + str(serial),
                 "-qmp", f"tcp:127.0.0.1:{port},server=on,wait=off", "-no-reboot"]
        if args.virtio:
            guest += ["-vga", "virtio"]
        with subprocess.Popen(guest, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE) as process:
            try:
                deadline = time.monotonic() + args.timeout

                def output():
                    data = serial.read_bytes() if serial.exists() else b""
                    if any(item in data for item in (b"##KILL##", b"***Fatal***", b"*** HAL Abort ***", b"MOSA X64 ERROR:")):
                        raise RuntimeError("Guest failure: " + data.decode(errors="replace"))
                    if process.poll() is not None:
                        raise RuntimeError("QEMU exited early: " + data.decode(errors="replace"))
                    return data

                while b"##PASS##" not in output():
                    if time.monotonic() >= deadline:
                        raise RuntimeError("Desktop did not report readiness: " + output().decode(errors="replace"))
                    time.sleep(0.1)
                data = output()
                frame = data.find(b"Desktop first frame presented.")
                if frame < 0 or frame > data.find(b"##PASS##"):
                    raise RuntimeError("PASS preceded the desktop's first frame: " + data.decode(errors="replace"))
                if not args.virtio and b'M1 D device driver.initialized name="QEMUStandardVGA' not in data:
                    raise RuntimeError("QEMU standard VGA was not initialized: " + data.decode(errors="replace"))
                if args.disable_secondary_processors:
                    data = output()
                    if b"x64.AP: startup disabled by secondary-processors=0" not in data or b"M1 I smp x64_scheduler.enabled" in data:
                        raise RuntimeError("Secondary processor disable was not honored: " + data.decode(errors="replace"))
                    expected_topology = b"CPU topology: 1 scheduling slots, 1 physical cores, up to 1 siblings per core"
                    if expected_topology not in data:
                        raise RuntimeError("Unexpected CPU topology with SMP disabled: " + data.decode(errors="replace"))
                elif logical_processors > 1:
                    marker = f"x64.SMP: scheduler, timers and shootdowns verified: {logical_processors}".encode()
                    while marker not in output():
                        if time.monotonic() >= deadline:
                            raise RuntimeError("Multicore validation did not complete: " + output().decode(errors="replace"))
                        time.sleep(0.1)
                    data = output()
                    if b"M1 I smp x64_scheduler.enabled" not in data:
                        raise RuntimeError("Secondary scheduler did not start: " + data.decode(errors="replace"))
                    expected_cores = args.processors
                    expected_siblings = args.threads
                    topology = f"CPU topology: {logical_processors} scheduling slots, {expected_cores} physical cores, up to {expected_siblings} siblings per core".encode()
                    if topology not in data:
                        raise RuntimeError("Unexpected CPU topology: " + data.decode(errors="replace"))
                else:
                    data = output()
                    expected_topology = b"CPU topology: 1 scheduling slots, 1 physical cores, up to 1 siblings per core"
                    if expected_topology not in data:
                        raise RuntimeError("Unexpected single-processor topology: " + data.decode(errors="replace"))
                expected_online = 1 if args.disable_secondary_processors else logical_processors
                if f"OS CPUs: {expected_online} online".encode() not in data:
                    raise RuntimeError("Started processor count did not match the configured core count: " + data.decode(errors="replace"))
                with socket.create_connection(("127.0.0.1", port), timeout=10) as connection:
                    connection.settimeout(10)
                    stream = connection.makefile("rwb", buffering=0)
                    json.loads(stream.readline())
                    request = partial(qmp_request, stream)

                    def capture():
                        request({"execute": "screendump", "arguments": {"filename": str(screen)}})
                        parts = screen.read_bytes().split(b"\n", 3)
                        if len(parts) != 4 or parts[0] != b"P6" or parts[2] != b"255":
                            raise RuntimeError("Invalid framebuffer capture")
                        width, height = (int(value) for value in parts[1].split())
                        if width < 640 or height < 480 or len(parts[3]) != width * height * 3:
                            raise RuntimeError("Invalid framebuffer dimensions")
                        return width, height, parts[3]

                    request({"execute": "qmp_capabilities"})
                    width, height, initial = capture()
                    backend = b"virtio" if args.virtio else b"limine"
                    if b'nova display.backend backend="' + backend + b'"' not in output():
                        raise RuntimeError("Wrong framebuffer backend")
                    desktop_resolution = f"M1 I nova display.resolution width={width} height={height}".encode()
                    if desktop_resolution not in output():
                        raise RuntimeError("Serial desktop resolution does not match the framebuffer")
                    if not args.virtio:
                        boot_resolution = f"M1 I boot framebuffer.resolution width={width} height={height}".encode()
                        if boot_resolution not in output():
                            raise RuntimeError("Serial boot resolution does not match the framebuffer")
                        serial_data = output()
                        counts = re.findall(rb"M1 I boot framebuffer\.modes_begin framebuffer=(\d+) count=(\d+)", serial_data)
                        modes = re.findall(rb"M1 I boot framebuffer\.mode framebuffer=(\d+) index=(\d+) width=(\d+) height=(\d+) bpp=(\d+)", serial_data)
                        if not counts or any(int(count) == 0 or len([mode for mode in modes if mode[0] == framebuffer]) != int(count) for framebuffer, count in counts):
                            raise RuntimeError("Serial firmware mode inventory is missing or incomplete")
                        if not any(int(mode[2]) == width and int(mode[3]) == height for mode in modes):
                            raise RuntimeError("Selected framebuffer mode is absent from firmware inventory")
                    font = (ROOT / "Source" / "Mosa.DeviceSystem" / "Fonts" / "ASC16Font.cs").read_text()
                    values = re.search(r"private readonly byte\[\] buffer = \{([^}]+)\}", font).group(1)
                    glyphs = [int(value) for value in re.findall(r"\d+", values)]

                    def has_text(pixels, text, x, y, background=bytes((16, 24, 32))):
                        for index, character in enumerate(text):
                            for row in range(16):
                                bits = glyphs[ord(character) * 16 + row]
                                for column in range(8):
                                    pos = ((y + row) * width + x + index * 8 + column) * 3
                                    drawn = pixels[pos:pos + 3] != background
                                    if drawn != bool(bits & (0x80 >> column)):
                                        return False
                        return True

                    def has_title(pixels, text, x, y):
                        for index, character in enumerate(text):
                            for row in range(16):
                                bits = glyphs[ord(character) * 16 + row]
                                for column in range(8):
                                    pos = ((y + row) * width + x + index * 8 + column) * 3
                                    if (pixels[pos:pos + 3] == b"\xff\xff\xff") != bool(bits & (0x80 >> column)):
                                        return False
                        return True

                    monitor_width = min(560, (width - 32) // 2)
                    monitor_height = min(362, (height - 32 - 61 - 24) // 2)
                    if not has_title(initial, "Threads Monitor", 12, height - 32 - 12 - monitor_height + 5):
                        raise RuntimeError("Threads Monitor was not rendered in the lower-left")
                    if not has_title(initial, "CPU Performance Monitor", width - monitor_width - 8, 61 + monitor_height + 12 + 5):
                        raise RuntimeError("CPU Performance Monitor was not rendered in the lower-right")
                    if has_title(initial, "Memory Monitor", width - monitor_width - 8, 61 + 5):
                        raise RuntimeError("Memory Monitor unexpectedly opened at startup")
                    position = cpu_monitor_text_position(width, height)
                    if position is not None:
                        text_x, text_y = position
                        cores = 1 if args.disable_secondary_processors else args.processors
                        siblings = 1 if args.disable_secondary_processors else args.threads
                        expected = f"Cores {cores}  Max siblings {siblings}"
                        background = bytes((27, 27, 27))
                        if not has_text(initial, expected, text_x, text_y, background) or not has_text(
                                initial, "CPU 0 L1D ", text_x, text_y + 16, background):
                            raise RuntimeError("CPU monitor topology or cache labels were not rendered")
                    if args.wallpaper:
                        while b'nova wallpaper.ready mode="procedural"' not in output():
                            if time.monotonic() >= deadline:
                                raise RuntimeError("Procedural wallpaper did not complete")
                            time.sleep(0.1)
                    if args.resize:
                        import ctypes
                        from ctypes import wintypes

                        user32 = ctypes.windll.user32
                        user32.GetWindowThreadProcessId.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]
                        user32.IsWindowVisible.argtypes = [wintypes.HWND]
                        user32.SetWindowPos.argtypes = [wintypes.HWND, wintypes.HWND, ctypes.c_int, ctypes.c_int,
                                                       ctypes.c_int, ctypes.c_int, wintypes.UINT]
                        callback_type = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
                        windows = []

                        @callback_type
                        def find_window(window, _):
                            pid = wintypes.DWORD()
                            user32.GetWindowThreadProcessId(window, ctypes.byref(pid))
                            if pid.value == process.pid and user32.IsWindowVisible(window):
                                windows.append(window)
                            return True

                        user32.EnumWindows(find_window, 0)
                        if len(windows) != 1:
                            raise RuntimeError(f"Expected one visible QEMU window, found {len(windows)}")
                        for target_width, target_height in ((1000, 700), (1360, 820)):
                            previous = (width, height)
                            count = output().count(b"Display resize complete; frame presented.")
                            wallpaper_count = output().count(b'nova wallpaper.ready mode="procedural"')
                            if not user32.SetWindowPos(windows[0], None, 0, 0, target_width, target_height, 0x16):
                                raise ctypes.WinError()
                            resize_deadline = time.monotonic() + args.timeout
                            while output().count(b"Display resize complete; frame presented.") <= count:
                                if time.monotonic() >= resize_deadline:
                                    raise RuntimeError("Desktop did not present resized frame: " + output().decode(errors="replace")[-4000:])
                                time.sleep(0.1)
                            if args.wallpaper:
                                while output().count(b'nova wallpaper.ready mode="procedural"') <= wallpaper_count:
                                    if time.monotonic() >= resize_deadline:
                                        raise RuntimeError("Procedural wallpaper did not regenerate after resize")
                                    time.sleep(0.1)
                            width, height, resized = capture()
                            if (width, height) == previous:
                                raise RuntimeError(f"Framebuffer did not resize from {previous}: {width}x{height}")
                            colors = {resized[index:index + 3] for index in range(0, len(resized), 96)}
                            if len(colors) < 32:
                                raise RuntimeError("Resized framebuffer does not contain a visible desktop")
                            print(f"PASS: resized desktop framebuffer to {width}x{height}")
                    if args.startup_only:
                        if position is None:
                            raise RuntimeError("Framebuffer is too small to verify the CPU monitor labels")
                        if args.screen:
                            args.screen.write_bytes(screen.read_bytes())
                        print(f"PASS: x64 Nova initial desktop framebuffer (-o{args.optimization})")
                        return

                    def move(dx, dy):
                        request({"execute": "input-send-event", "arguments": {"events": [
                            {"type": "rel", "data": {"axis": "x", "value": dx}},
                            {"type": "rel", "data": {"axis": "y", "value": dy}}]}})
                        time.sleep(0.2)

                    for _ in range((max(width, height) + 79) // 80 + 2):
                        move(-80, -80)
                    dx, dy = 180, height - 16
                    while dx or dy:
                        step_x, step_y = min(80, dx), min(80, dy)
                        move(step_x, step_y)
                        dx -= step_x
                        dy -= step_y
                    time.sleep(1)
                    for down in (True, False):
                        request({"execute": "input-send-event", "arguments": {"events": [
                            {"type": "btn", "data": {"button": "left", "down": down}}]}})
                        time.sleep(0.4)
                    _, _, opened = capture()
                    pixel = (300 * width + 500) * 3
                    if opened[pixel:pixel + 3] != bytes((16, 24, 32)):
                        raise RuntimeError("Mouse click did not restore the main terminal")

                    def type_command(command):
                        for key in (*command, "ret"):
                            request({"execute": "send-key", "arguments": {"keys": [{"type": "qcode", "data": key}], "hold-time": 80}})
                            time.sleep(0.2)

                    type_command("help")
                    while True:
                        _, _, typed = capture()
                        if any(has_text(typed, "Commands: help, clear", 20, 44 + row * 16) for row in range(23)):
                            break
                        if time.monotonic() >= deadline:
                            raise RuntimeError("Help output was not rendered: " + output().decode(errors="replace")[-1000:])
                        output()
                        time.sleep(0.2)
                    type_command("clear")
                    type_command("showpci")
                    while True:
                        _, _, typed = capture()
                        if has_text(typed, "PCI devices (", 20, 60):
                            break
                        if time.monotonic() >= deadline:
                            raise RuntimeError("PCI report was not rendered: " + output().decode(errors="replace")[-1000:])
                        output()
                        time.sleep(0.2)
                    type_command("clear")
                    type_command("showfs")
                    deadline = time.monotonic() + 30
                    while True:
                        _, _, typed = capture()
                        if any(has_text(typed, "Reading File: This is a test file.", 20, 44 + row * 16) for row in range(23)):
                            break
                        if time.monotonic() >= deadline:
                            raise RuntimeError("ShowFS did not read the packaged test file: " + output().decode(errors="replace")[-1000:])
                        output()
                        time.sleep(0.2)
                    if args.screen:
                        args.screen.write_bytes(screen.read_bytes())
                    for _ in range(10):
                        time.sleep(0.5)
                        output()
                    print(f"PASS: x64 Nova desktop framebuffer, mouse, keyboard and FAT file read (-o{args.optimization})")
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
