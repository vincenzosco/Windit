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
import math
import os
import random
import re
import sys
import xml.etree.ElementTree as ET

from PIL import Image, ImageChops
from svglib.svglib import svg2rlg
from reportlab.graphics import renderPM

from extract_assets import mat_mul

ANDROID = "{http://schemas.android.com/apk/res/android}"


def render(paths, size=240, viewport=20.0, viewport_h=0.0):
    """paths: list of (path_data, fill_rule[, matrix]) rendered as separate
    elements, exactly like Android draws multiple <path> nodes in one vector.
    An optional matrix wraps the element in a transformed <g>, mirroring the
    VectorDrawable <group> transform Android applies when drawing."""
    body = ""
    for item in paths:
        d, r = item[0], item[1]
        el = '<path d="%s" fill="black" fill-rule="%s"/>' % (d, r)
        if len(item) > 2 and item[2] != (1.0, 0.0, 0.0, 1.0, 0.0, 0.0):
            el = ('<g transform="matrix(%g %g %g %g %g %g)">%s</g>'
                  % (item[2][0], item[2][1], item[2][2], item[2][3], item[2][4], item[2][5], el))
        body += el
    vh = viewport_h or viewport  # second viewBox axis, falls back to width
    svg = ('<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="0 0 %g %g">%s</svg>'
           % (size, size, viewport, vh, body))
    drawing = svg2rlg(io.StringIO(svg))
    png = renderPM.drawToString(drawing, fmt="PNG", bg=0xFFFFFF)
    return Image.open(io.BytesIO(png)).convert("L")


def diff_ratio(a, b):
    d = ImageChops.difference(a, b)
    hist = d.histogram()
    total = a.width * a.height
    changed = sum(hist[16:])  # ignore tiny anti-aliasing deltas (<=15)
    return changed / float(total)


def collect_originals(root):
    """Per-path (pathData, fillType, transform) from the source XML, mirroring
    extract_assets.parse_vector: group transforms are composed down the tree and
    the fill rule falls back from the path attribute to the vector root, then to
    nonZero."""
    out = []

    def walk(node, m):
        for child in node:
            tag = child.tag
            if tag.endswith("group"):
                tx = float(child.get(ANDROID + "translateX", "0"))
                ty = float(child.get(ANDROID + "translateY", "0"))
                sx = float(child.get(ANDROID + "scaleX", "1"))
                sy = float(child.get(ANDROID + "scaleY", "1"))
                rot = float(child.get(ANDROID + "rotation", "0"))
                pivot_x = float(child.get(ANDROID + "pivotX", "0"))
                pivot_y = float(child.get(ANDROID + "pivotY", "0"))
                gm = (sx, 0.0, 0.0, sy, pivot_x - pivot_x * sx, pivot_y - pivot_y * sy)
                if rot:
                    rad = math.radians(rot)
                    cos_r, sin_r = math.cos(rad), math.sin(rad)
                    rotm = (cos_r, sin_r, -sin_r, cos_r,
                            pivot_x - (cos_r * pivot_x - sin_r * pivot_y),
                            pivot_y - (sin_r * pivot_x + cos_r * pivot_y))
                    gm = mat_mul(gm, rotm)
                gm = mat_mul(gm, (1.0, 0.0, 0.0, 1.0, tx, ty))
                walk(child, mat_mul(m, gm))
            elif tag.endswith("path"):
                data = child.get(ANDROID + "pathData")
                if not data:
                    continue
                rule = (child.get(ANDROID + "fillType") or root.get(ANDROID + "fillType") or "nonZero")
                out.append((data, rule, m))

    walk(root, (1.0, 0.0, 0.0, 1.0, 0.0, 0.0))
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--res", required=True)
    ap.add_argument("--geometry", required=True)
    ap.add_argument("--sample", type=int, default=25)
    ap.add_argument("--seed", type=int, default=7)
    args = ap.parse_args()
    if args.sample < 1:
        ap.error("--sample must be >= 1")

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

    # a run that compares nothing must not report success (empty sample,
    # wrong --res path or an empty drawable dir)
    if not sample:
        print("FAIL: nothing verified (empty sample; check --res and --geometry)", file=sys.stderr)
        sys.exit(1)

    failures = []
    worst = (0.0, None)
    for key in sample:
        src = os.path.join(drawable, key + ".xml")
        try:
            root = ET.parse(src).getroot()
            # originals keep their raw path data but are rendered with the same
            # composed group transforms and per-path fill rule that
            # extract_assets.py baked into the converted geometry
            orig = collect_originals(root)
            conv = [(p["data"], p.get("fillType", "nonZero")) for p in icons[key]["paths"]]
            vp = icons[key]["viewport"]
            vp_w = vp[0] or 24.0
            vp_h = (vp[1] if len(vp) > 1 else 0) or vp_w
            img_a = render(orig, viewport=vp_w, viewport_h=vp_h)
            img_b = render(conv, viewport=vp_w, viewport_h=vp_h)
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