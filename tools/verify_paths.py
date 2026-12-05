#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
verify_paths.py - pixel-diff verification of the VectorDrawable -> XAML conversion.

For every sampled icon it renders twice at high resolution with svglib/reportlab:
  1. the ORIGINAL Android path data (with arc commands),
  2. the CONVERTED path data produced by extract_assets.py (M/L/C/Z only),
then compares the two rasterizations. A conversion is accepted when the
pixel difference is under a small threshold (anti-aliasing tolerance).

Usage:
  python verify_paths.py --res <decoded res dir> --geometry extracted/icons/geometry.json [--sample 25]
"""
import argparse
import io
import json
import os
import random
import re
import sys

from PIL import Image, ImageChops
from svglib.svglib import svg2rlg
from reportlab.graphics import renderPM


def render(paths, size=240, viewport=20.0):
    """paths: list of (path_data, fill_rule) rendered as separate elements,
    exactly like Android draws multiple <path> nodes in one vector."""
    body = "".join('<path d="%s" fill="black" fill-rule="%s"/>' % (d, r)
                  for d, r in paths)
    svg = ('<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="0 0 %g %g">%s</svg>'
           % (size, size, viewport, viewport, body))
    drawing = svg2rlg(io.StringIO(svg))
    png = renderPM.drawToString(drawing, fmt="PNG", bg=0xFFFFFF)
    return Image.open(io.BytesIO(png)).convert("L")


def diff_ratio(a, b):
    d = ImageChops.difference(a, b)
    hist = d.histogram()
    total = a.width * a.height
    changed = sum(hist[16:])  # ignore tiny anti-aliasing deltas (<=15)
    return changed / float(total)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--res", required=True)
    ap.add_argument("--geometry", required=True)
    ap.add_argument("--sample", type=int, default=25)
    ap.add_argument("--seed", type=int, default=7)
    args = ap.parse_args()

    data = json.load(open(args.geometry, encoding="utf-8"))
    icons = data["icons"]
    drawable = os.path.join(args.res, "drawable")

    # prefer icons whose source really contains arc commands
    arc_icons, plain_icons = [], []
    for key in sorted(icons):
        src = os.path.join(drawable, key + ".xml")
        if not os.path.exists(src):
            continue
        text = open(src, encoding="utf-8", errors="ignore").read()
        pd = " ".join(re.findall(r'pathData="([^"]+)"', text))
        if re.search(r'[Aa][\s,]*[0-9.+-]', pd):
            arc_icons.append(key)
        else:
            plain_icons.append(key)

    rng = random.Random(args.seed)
    sample = rng.sample(arc_icons, min(args.sample, len(arc_icons)))
    sample += rng.sample(plain_icons, min(args.sample // 3, len(plain_icons)))

    failures = []
    worst = (0.0, None)
    for key in sample:
        src = os.path.join(drawable, key + ".xml")
        text = open(src, encoding="utf-8", errors="ignore").read()
        original_paths = re.findall(r'pathData="([^"]+)"', text)
        fill_types = re.findall(r'android:fillType="([^"]+)"', text)
        default_rule = fill_types[0] if fill_types else "nonZero"
        orig = [(d, default_rule) for d in original_paths]
        conv = [(p["data"], p.get("fillType", "nonZero")) for p in icons[key]["paths"]]
        vp = icons[key]["viewport"][0] or 24.0
        try:
            img_a = render(orig, viewport=vp)
            img_b = render(conv, viewport=vp)
        except Exception as exc:
            failures.append((key, "render error: %s" % exc))
            continue
        if img_a.size != img_b.size:
            img_b = img_b.resize(img_a.size)
        ratio = diff_ratio(img_a, img_b)
        if ratio > worst[0]:
            worst = (ratio, key)
        status = "ok " if ratio < 0.02 else "FAIL"
        if ratio >= 0.02:
            failures.append((key, "pixel diff %.3f%%" % (ratio * 100)))
        print("  %s %-40s diff=%.4f%%" % (status, key, ratio * 100))

    print("\nsample: %d icons (of %d with arcs, %d plain)" % (len(sample), len(arc_icons), len(plain_icons)))
    print("worst: %.4f%% (%s)" % (worst[0] * 100, worst[1]))
    if failures:
        print("FAILURES:")
        for key, why in failures:
            print("  %s: %s" % (key, why))
        sys.exit(1)
    print("PASS: converted geometry matches the original rendering")


if __name__ == "__main__":
    main()