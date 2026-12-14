# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Exercise a built x64 CoolWorld image through QEMU's PS/2 keyboard and framebuffer.

Usage: python X64CoolWorldSmoke.py QEMU FIRMWARE IMAGE OUTPUT_DIRECTORY
The image must have been built with -bootoptions coolworldui=consolemode.
"""

import json
import pathlib
import socket
import subprocess
import sys
import time


def wait_for(predicate, description, timeout=30):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if process.poll() is not None:
            raise RuntimeError("QEMU exited early: " + process.stderr.read().decode(errors="replace"))
        if predicate():
            return
        time.sleep(0.1)
    raise RuntimeError("Timed out waiting for " + description)


def execute(command, arguments=None):
    request = {"execute": command}
    if arguments is not None:
        request["arguments"] = arguments
    stream.write((json.dumps(request) + "\n").encode())
    while True:
        reply = json.loads(stream.readline())
        if "error" in reply:
            raise RuntimeError(str(reply["error"]))
        if "return" in reply:
            return reply["return"]


def monitor(command):
    result = execute("human-monitor-command", {"command-line": command})
    if result:
        raise RuntimeError(result)


def keys(*names):
    for name in names:
        monitor("sendkey " + name)
        time.sleep(0.12)


def serial_contains(text):
    return serial.exists() and text in serial.read_bytes()


if len(sys.argv) != 5:
    raise SystemExit(__doc__)
qemu, firmware, image, output = (pathlib.Path(arg).resolve() for arg in sys.argv[1:])
output.mkdir(parents=True, exist_ok=True)
serial = output / "coolworld-serial.log"
serial.unlink(missing_ok=True)
with socket.socket() as listener:
    listener.bind(("127.0.0.1", 0))
    port = listener.getsockname()[1]
args = [str(qemu), "-L", str(firmware.parent), "-machine", "q35", "-m", "256",
        "-drive", "if=pflash,format=raw,readonly=on,file=" + str(firmware),
        "-drive", "format=raw,file=" + str(image), "-display", "none",
        "-serial", "file:" + str(serial), "-qmp", f"tcp:127.0.0.1:{port},server=on,wait=off",
        "-no-reboot", "-no-shutdown"]
process = subprocess.Popen(args, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
try:
    connection = None

    def connect():
        global connection
        try:
            connection = socket.create_connection(("127.0.0.1", port), timeout=1)
            return True
        except OSError:
            return False

    wait_for(connect, "QMP")
    with connection:
        connection.settimeout(10)
        stream = connection.makefile("rwb", buffering=0)
        json.loads(stream.readline())
        execute("qmp_capabilities")
        wait_for(lambda: serial_contains(b"Type help for commands.\r\n> "), "shell prompt")
        before = output / "coolworld-before.ppm"
        after = output / "coolworld-after.ppm"
        execute("screendump", {"filename": str(before)})
        keys("h", "e", "x", "backspace", "l", "p", "ret")
        wait_for(lambda: serial_contains(b"Commands: help, clear, echo TEXT, quit"), "help response")
        execute("screendump", {"filename": str(after)})
        if before.read_bytes() == after.read_bytes():
            raise RuntimeError("Framebuffer did not change after help")
        keys("shift-e", "c", "h", "o", "spc", "shift-m", "shift-o", "shift-s", "shift-a", "ret")
        wait_for(lambda: serial_contains(b"Echo MOSA\r\nMOSA\r\n> "), "case-insensitive echo response")
        keys("x", "ret")
        wait_for(lambda: serial_contains(b"Unknown command. Type help."), "unknown-command response")
        for index in range(25):
            keys("h", "e", "l", "p", "ret")
            wait_for(lambda: serial.read_bytes().count(b"Commands: help, clear, echo TEXT, quit") >= index + 2,
                     "scrolling response", 60)
        time.sleep(1)
        scrolled = output / "coolworld-scrolled.ppm"
        execute("screendump", {"filename": str(scrolled)})
        old_pixels = before.read_bytes().split(b"\n", 3)[3]
        scroll_header = scrolled.read_bytes().split(b"\n", 3)
        scroll_width = int(scroll_header[1].split()[0])
        scroll_pixels = scroll_header[3]
        first_row = scroll_width * 16 * 3
        if old_pixels[:first_row] == scroll_pixels[:first_row] or not any(scroll_pixels[-first_row:]):
            raise RuntimeError("Framebuffer did not scroll after filling the screen")
        keys("c", "l", "e", "a", "r", "ret")
        wait_for(lambda: serial_contains(b"clear\r\n> "), "clear response", 60)
        cleared = output / "coolworld-cleared.ppm"
        execute("screendump", {"filename": str(cleared)})
        header, dimensions, maximum, pixels = cleared.read_bytes().split(b"\n", 3)
        width, height = (int(value) for value in dimensions.split())
        if header != b"P6" or maximum != b"255" or len(pixels) != width * height * 3:
            raise RuntimeError("Unexpected framebuffer capture format")
        if not any(pixels[:width * 16 * 3]) or any(pixels[width * 16 * 3:]):
            raise RuntimeError("Clear did not leave just the prompt on a black framebuffer")
        keys("q", "u", "i", "t", "ret")
        wait_for(lambda: serial_contains(b"MOSA X64 SHELL STOPPED"), "quit response")
    print("x64 CoolWorld keyboard, command output and framebuffer smoke test passed")
finally:
    process.terminate()
    try:
        process.wait(timeout=5)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait()
