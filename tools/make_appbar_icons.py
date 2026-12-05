#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
make_appbar_icons.py - renders Windows Phone ApplicationBar icons (62x62 white
PNG with transparency) from the icon geometry extracted from the Reddit
Android app (extracted/icons/geometry.json).
"""
import io
import json
import os
import sys

from PIL import Image
from svglib.svglib import svg2rlg
from reportlab.graphics import renderPM

ICONS = {
    "appbar_refresh": "icon_refresh",
    "appbar_add": "icon_add",
    "appbar_settings": "icon_settings",
    "appbar_share": "icon_share",
    "appbar_save": "icon_save",
    "appbar_search": "icon_search",
    "appbar_filter": "icon_filter",
    "appbar_sort": "icon_sort",
    "appbar_edit": "icon_edit",
    "appbar_close": "icon_close",
    "appbar_check": "icon_checkmark",
    "appbar_browser": "icon_browser",
}


def main():
    geometry_path = sys.argv[1]
    out_dir = sys.argv[2]
    os.makedirs(out_dir, exist_ok=True)
    data = json.load(open(geometry_path, encoding="utf-8"))
    icons = data["icons"]
    size = 62

    for out_name, source in ICONS.items():
        entry = icons.get(source)
        if not entry:
            print("! missing geometry:", source)
            continue
        body = "".join('<path d="%s" fill="black" fill-rule="%s"/>' %
                       (p["data"], "evenodd" if p.get("fillType", "").lower().startswith("even") else "nonzero")
                       for p in entry["paths"])
        # use both viewport axes so non-square glyphs keep their aspect ratio
        vp = entry["viewport"]
        vp_w = vp[0] or 24.0
        vp_h = (vp[1] if len(vp) > 1 else 0) or vp_w
        svg = ('<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="0 0 %g %g">%s</svg>'
               % (size, size, vp_w, vp_h, body))
        drawing = svg2rlg(io.StringIO(svg))
        png = renderPM.drawToString(drawing, fmt="PNG", bg=0xFFFFFF)
        img = Image.open(io.BytesIO(png)).convert("RGBA")

        # black glyph on white -> white glyph on transparent
        pixels = img.load()
        for y in range(img.height):
            for x in range(img.width):
                r, g, b, a = pixels[x, y]
                lum = (r + g + b) / 3.0
                alpha = int(255 - lum)  # dark glyph -> opaque
                pixels[x, y] = (255, 255, 255, alpha)
        img.save(os.path.join(out_dir, out_name + ".png"), "PNG")
        print("  %s.png  <- %s" % (out_name, source))


if __name__ == "__main__":
    main()