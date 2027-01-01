#!/usr/bin/env python3
"""Create the deterministic 16 MiB MBR/FAT16 disk used by RISCV64BlockBoot."""

import pathlib
import struct
import subprocess
import sys
import tempfile

if len(sys.argv) != 2:
    raise SystemExit("Usage: RISCV64CreateBlockImage.py <output.img>")
output = pathlib.Path(sys.argv[1])
output.parent.mkdir(parents=True, exist_ok=True)
sector_size = 512
partition_start = 2048
partition_sectors = 30720
with tempfile.TemporaryDirectory(prefix="mosa-riscv64-block-") as directory:
    partition = pathlib.Path(directory) / "partition.img"
    with partition.open("wb") as stream:
        stream.truncate(partition_sectors * sector_size)
    subprocess.run([
        "mkfs.vfat", "-F", "16", "-s", "4", "-R", "4", "-f", "2", "-r", "512",
        "-i", "4D4F5341", "-n", "MOSA_TEST", str(partition),
    ], check=True, stdout=subprocess.DEVNULL)
    payload = pathlib.Path(directory) / "TEST.TXT"
    payload.write_bytes(b"MOSA-RV64-BLOCK-FAT\n")
    subprocess.run(["mcopy", "-o", "-i", str(partition), str(payload), "::TEST.TXT"], check=True)
    with output.open("wb") as stream:
        stream.truncate((partition_start + partition_sectors) * sector_size)
        mbr = bytearray(sector_size)
        mbr[0:8] = b"MOSA64\0\0"
        # Bootable CHS-saturated FAT16 LBA partition, matching the probe contract.
        mbr[446:462] = bytes.fromhex("80feffff06feffff") + struct.pack("<II", partition_start, partition_sectors)
        mbr[510:512] = b"\x55\xaa"
        stream.write(mbr)
        stream.seek(partition_start * sector_size)
        stream.write(partition.read_bytes())
print(f"Created {output} ({output.stat().st_size} bytes)")
