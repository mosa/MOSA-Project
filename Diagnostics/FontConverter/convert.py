#!/usr/bin/env python3
"""Convert licensed font glyphs into MOSA RasterFont C# resources.

This host-only tool requires Pillow with FreeType and libraqm. It emits only
requested Unicode scalar values and measures pair kerning with Pillow's layout
engine. Supply the original license for redistribution with the generated file.
"""

import argparse
import base64
import math
from pathlib import Path
import shutil

from PIL import ImageFont, features


def rounded(value):
    return math.floor(value + 0.5) if value >= 0 else math.ceil(value - 0.5)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--font", required=True, type=Path)
    parser.add_argument("--license", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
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
    if not args.family or any(c in args.family for c in '\\"\r\n'):
        parser.error("family must be a nonempty plain string")
    sizes = [int(size) for size in args.sizes.split(",")]
    weights = args.weights.split(",")
    if not sizes or any(size <= 0 or size > 512 for size in sizes) or len(set(sizes)) != len(sizes):
        parser.error("sizes must be distinct integers from 1 to 512")
    if any(weight not in ("Regular", "Bold", "Light") for weight in weights) or len(set(weights)) != len(weights):
        parser.error("supported distinct weights are Regular, Bold and Light")
    chars = sorted(set(args.characters))
    if "?" not in chars or any(0xD800 <= ord(c) <= 0xDFFF for c in chars):
        parser.error("characters must include ? and contain only Unicode scalars")
    if args.output.resolve() == args.license_output.resolve() or args.license.resolve() == args.license_output.resolve():
        parser.error("output paths must not overwrite the input license or each other")
    if args.output.exists() or args.license_output.exists():
        parser.error("refusing to overwrite an existing output")
    result = ["// Copyright (c) MOSA Project. Licensed under the New BSD License.",
              "// Glyph data is derived from licensed font software; see the accompanying license.",
              "using System;", "using Mosa.Windows.Graphics;", "", "namespace Mosa.Windows;", "",
              "public static class " + args.class_name, "{", "\tpublic static RasterFont Create(int size, int weight)", "\t{"]
    for weight in weights:
        for size in sizes:
            number = {"Light": 300, "Regular": 400, "Bold": 700}[weight]
            result.append(f'\t\tif (size == {size} && weight == {number}) return Create{size}Weight{number}();')
    result.extend(["\t\tthrow new ArgumentOutOfRangeException();", "\t}"])
    for weight in weights:
        for size in sizes:
            number = {"Light": 300, "Regular": 400, "Bold": 700}[weight]
            font = ImageFont.truetype(str(args.font), size, layout_engine=ImageFont.Layout.RAQM)
            if hasattr(font, "set_variation_by_name"):
                try:
                    font.set_variation_by_name(weight)
                except OSError:
                    if weight != "Regular":
                        raise ValueError(f"font does not have instance {weight}")
            ascent, descent = font.getmetrics()
            result.extend(["", f'\tprivate static RasterFont Create{size}Weight{number}()', "\t{"])
            result.append(f'\t\treturn new RasterFont("{args.family}", {size}, {number}, {ascent}, {descent}, 0, new RasterGlyph[]')
            result.append("\t\t\t{")
            advances = {}
            for char in chars:
                mask, offset = font.getmask2(char, mode="L", anchor="ls")
                width, height = mask.size
                advance = rounded(font.getlength(char))
                advances[char] = advance
                encoded = base64.b64encode(bytes(mask)).decode("ascii")
                coverage = f'Convert.FromBase64String("{encoded}")' if encoded else "new byte[0]"
                result.append(f"\t\t\t\tnew RasterGlyph({ord(char)}, {width}, {height}, {offset[0]}, {-offset[1]}, {advance}, {coverage}),")
            result.append("\t\t\t}, new KerningPair[]")
            result.append("\t\t\t{")
            for left in chars:
                for right in chars:
                    amount = rounded(font.getlength(left + right) - font.getlength(left) - font.getlength(right))
                    if amount:
                        result.append(f"\t\t\t\tnew KerningPair({ord(left)}, {ord(right)}, {amount}),")
            result.extend(["\t\t\t}, 63);", "\t}"])
    result.extend(["}", ""])
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.license_output.parent.mkdir(parents=True, exist_ok=True)
    with args.output.open("w", encoding="utf-8", newline="\n") as output:
        output.write("\n".join(result))
    shutil.copyfile(args.license, args.license_output)


if __name__ == "__main__":
    main()
