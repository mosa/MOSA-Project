#!/usr/bin/env python3
"""Convert licensed font glyphs into MOSA binary raster font resources.

This host-only tool requires Pillow with FreeType and libraqm. It emits only
requested Unicode scalar values and measures pair kerning with Pillow's layout
engine. Supply the original license for redistribution with the generated files.
"""

import argparse
import math
from pathlib import Path
import shutil
import struct

from PIL import ImageFont, features


def rounded(value):
    return math.floor(value + 0.5) if value >= 0 else math.ceil(value - 0.5)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--font", required=True, type=Path)
    parser.add_argument("--license", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--binary-output", required=True, type=Path, help="Directory for binary subsets")
    parser.add_argument("--license-output", required=True, type=Path)
    parser.add_argument("--family", required=True)
    parser.add_argument("--class-name", required=True)
    parser.add_argument("--sizes", required=True, help="Comma-separated pixel sizes")
    parser.add_argument("--weights", default="Regular,Bold", help="Variable font instance names")
    parser.add_argument("--characters", required=True, help="All characters needed, including fallback ?")
    args = parser.parse_args()
    if not features.check_feature("raqm"):
        parser.error("Pillow must be built with libraqm for kerning")
    if not args.class_name.isidentifier() or not args.class_name.isascii():
        parser.error("class name must be an ASCII identifier")
    if not args.family or any(ord(c) < 32 or ord(c) > 126 or c in '\\"' for c in args.family):
        parser.error("family must contain plain printable ASCII characters")
    sizes = [int(size) for size in args.sizes.split(",")]
    weights = args.weights.split(",")
    if not sizes or any(size <= 0 or size > 512 for size in sizes) or len(set(sizes)) != len(sizes):
        parser.error("sizes must be distinct integers from 1 to 512")
    if any(weight not in ("Regular", "Bold", "Light") for weight in weights) or len(set(weights)) != len(weights):
        parser.error("supported distinct weights are Regular, Bold and Light")
    chars = sorted(set(args.characters))
    if "?" not in chars or any(0xD800 <= ord(c) <= 0xDFFF for c in chars):
        parser.error("characters must include ? and contain only Unicode scalars")
    variants = [(size, {"Light": 300, "Regular": 400, "Bold": 700}[weight], weight)
                for weight in weights for size in sizes]
    outputs = [args.output, args.license_output] + [args.binary_output / f"{args.class_name}_{size}_{number}.bin"
                                                     for size, number, _ in variants]
    resolved = [path.resolve() for path in outputs]
    if len(set(resolved)) != len(resolved) or args.license.resolve() in resolved or args.font.resolve() in resolved:
        parser.error("output paths must not overwrite an input or each other")
    if any(path.exists() for path in outputs):
        parser.error("refusing to overwrite an existing output")
    result = ["// Copyright (c) MOSA Project. Licensed under the New BSD License.",
              "// Glyph data is derived from licensed font software; see the accompanying license.",
              "using System;", "using Mosa.Windows.Graphics;", "", "namespace Mosa.Windows;", "",
              "public static class @" + args.class_name, "{", "\tpublic static RasterFont Create(int size, int weight)", "\t{"]
    for size, number, _ in variants:
        result.append(f'\t\tif (size == {size} && weight == {number}) return PackedRasterFont.Load(FontResources.{args.class_name}_{size}_{number}(), "{args.family}");')
    result.extend(["\t\tthrow new ArgumentOutOfRangeException();", "\t}", "}", ""])
    resources = []
    for size, number, weight in variants:
        font = ImageFont.truetype(str(args.font), size, layout_engine=ImageFont.Layout.RAQM)
        if hasattr(font, "set_variation_by_name"):
            try:
                font.set_variation_by_name(weight)
            except OSError:
                if weight != "Regular":
                    raise ValueError(f"font does not have instance {weight}")
        ascent, descent = font.getmetrics()
        glyphs = bytearray()
        for char in chars:
            mask, offset = font.getmask2(char, mode="L", anchor="ls")
            width, height = mask.size
            glyphs.extend(struct.pack("<6i", ord(char), width, height, offset[0], -offset[1], rounded(font.getlength(char))))
            glyphs.extend(bytes(mask))
        pairs = []
        for left in chars:
            for right in chars:
                amount = rounded(font.getlength(left + right) - font.getlength(left) - font.getlength(right))
                if amount:
                    pairs.append((ord(left), ord(right), amount))
        family = args.family.encode("ascii")
        data = bytearray(b"MRF1")
        data.extend(struct.pack("<8i", len(family), size, number, ascent, descent, 0, len(chars), len(pairs)))
        data.extend(family)
        data.extend(glyphs)
        for pair in pairs:
            data.extend(struct.pack("<3i", *pair))
        resources.append((args.binary_output / f"{args.class_name}_{size}_{number}.bin", data))
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.license_output.parent.mkdir(parents=True, exist_ok=True)
    args.binary_output.mkdir(parents=True, exist_ok=True)
    with args.output.open("w", encoding="utf-8", newline="\n") as output:
        output.write("\n".join(result))
    for path, data in resources:
        path.write_bytes(data)
    shutil.copyfile(args.license, args.license_output)


if __name__ == "__main__":
    main()
