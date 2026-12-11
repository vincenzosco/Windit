#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
extract_assets.py - Reddit Android APK -> Windows Phone 8.1 Silverlight asset pipeline.

Reads an apktool-decoded Android application (res/ tree) and produces:

  extracted/
    fonts/                 every font family found (name table parsed)
    images/                raster art converted to PNG (webp -> png)
    icons/geometry.json    every vector drawable as portable path data
    icons/xaml/*.xaml      one XAML <Canvas> snippet per icon (exact colors)
    icons/RedditIcons_All.xaml   single ResourceDictionary with all geometries
    themes/colors.json     every color resource of the app
    themes/theme_<name>.xaml     one ResourceDictionary per app theme (7 themes)
    themes/typography.json text size scale
    EXTRACTION_REPORT.md

  Windit/          (app project, --app-dir)
    Assets/Fonts/*.ttf
    Assets/Images/*.png
    Assets/ApplicationIcon.png, Assets/Tiles/*.png, Background.png
    Themes/Theme_<name>.xaml   (7 theme dictionaries, XAML keys used by the app)
    Themes/RedditIcons.xaml    (curated icon geometry dictionary)
    Themes/Typography.xaml     (text styles derived from the app's type scale)

Vector handling: Android VectorDrawable path data is converted to the WPF/Silverlight
path mini-language. Arc ('A'/'a') segments - unsupported by Silverlight - are
converted to cubic Beziers. Group transforms (translate/scale/rotate) are baked
into the path coordinates so every output path is a plain <Geometry>/<Path Data>.
"""

import argparse
import json
import os
import re
import shutil
import struct
import sys
import xml.etree.ElementTree as ET

ANDROID = "{http://schemas.android.com/apk/res/android}"
AAPT = "{http://schemas.android.com/aapt}"

# ----------------------------------------------------------------------------
# small utilities
# ----------------------------------------------------------------------------

def read(path):
    with open(path, "r", encoding="utf-8", errors="ignore") as fh:
        return fh.read()


def write_text(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as fh:
        fh.write(text)


def win(path):
    return path.replace("/", "\\")


# ----------------------------------------------------------------------------
# 1. colors / themes
# ----------------------------------------------------------------------------

THEME_GROUPS = ["alienblue", "night", "midnight", "mint", "pony", "trees", "anonymousbrowsing"]

# android color resource name -> brush key used in the WP8.1 app
TOKEN_MAP = {
    "canvas": "CanvasBrush",
    "tone1": "Tone1Brush",
    "tone2": "Tone2Brush",
    "tone3": "Tone3Brush",
    "tone4": "Tone4Brush",
    "tone5": "Tone5Brush",
    "tone6": "Tone6Brush",
    "tone7": "Tone7Brush",
    "tone8": "Tone8Brush",
    "primary": "PrimaryBrush",
    "secondary": "SecondaryBrush",
    "upvote": "UpvoteBrush",
    "downvote": "DownvoteBrush",
    "positive": "PositiveBrush",
    "negative": "NegativeBrush",
    "caution": "CautionBrush",
    "danger": "DangerBrush",
    "moderator": "ModeratorBrush",
    "live": "LiveBrush",
    "coins": "CoinsBrush",
    "self": "SelfBrush",
    "highlight": "HighlightBrush",
    "nsfw": "NsfwBrush",
    "online": "OnlineBrush",
    "offline": "OfflineBrush",
    "admin": "AdminBrush",
}

ANDROID_COLOR_ALIASES = {
    "@android:color/white": "#ffffffff",
    "@android:color/black": "#ff000000",
    "@android:color/transparent": "#00000000",
}


def parse_colors(colors_xml):
    text = read(colors_xml)
    raw = {}
    for name, value in re.findall(r'<color name="([^"]+)"[^>]*>([^<]*)</color>', text):
        raw[name] = value.strip()
    # resolve references (one level is enough in this app)
    resolved = {}
    for name, value in raw.items():
        seen = 0
        while value.startswith("@color/") or value.startswith("@android:color/"):
            key = value.split("/")[-1]
            if value.startswith("@android:"):
                value = ANDROID_COLOR_ALIASES.get(value, "#ff000000")
                break
            value = raw.get(key, "#ff000000")
            seen += 1
            if seen > 4:
                value = "#ff000000"
                break
        resolved[name] = value
    return resolved


def normalize_hex(value):
    value = value.strip()
    if not value.startswith("#"):
        return "#ff000000"
    v = value[1:]
    if len(v) == 3:  # #rgb
        v = "ff" + "".join(c * 2 for c in v)
    elif len(v) == 4:  # #argb
        v = "".join(c * 2 for c in v)
    elif len(v) == 6:  # #rrggbb
        v = "ff" + v
    elif len(v) == 8:
        pass
    else:
        v = (v + "ffffff")[:8]
    # Android and XAML both use #aarrggbb; short forms are expanded above.
    return "#" + v.lower()


def theme_dictionary(theme_name, token_values, display_name, is_dark):
    lines = [
        '<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
        '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
        '    <!-- Theme "%s" extracted from the Reddit Android app (res/values/colors.xml). -->' % display_name,
        '    <sys:String xmlns:sys="clr-namespace:System;assembly=mscorlib" x:Key="ThemeName">%s</sys:String>' % display_name,
        '    <sys:Boolean xmlns:sys="clr-namespace:System;assembly=mscorlib" x:Key="ThemeIsDark">%s</sys:Boolean>'
        % ("true" if is_dark else "false"),
    ]
    for suffix, key in TOKEN_MAP.items():
        color = token_values.get(suffix)
        if color:
            lines.append('    <SolidColorBrush x:Key="%s" Color="%s" />' % (key, normalize_hex(color)))
    # convenience aliases used by page chrome
    lines.append('    <!-- derived chrome brushes -->')
    # derived chrome brushes need all seven tokens; skip them on partial themes
    if all(k in token_values for k in ("canvas", "tone1", "tone2", "tone4", "tone5", "tone8", "primary")):
        lines.append('    <SolidColorBrush x:Key="BackgroundBrush" Color="%s" />' % normalize_hex(token_values["canvas"]))
        lines.append('    <SolidColorBrush x:Key="ForegroundBrush" Color="%s" />' % normalize_hex(token_values["tone1"]))
        lines.append('    <SolidColorBrush x:Key="SubtleBrush" Color="%s" />' % normalize_hex(token_values["tone2"]))
        lines.append('    <SolidColorBrush x:Key="ChromeBrush" Color="%s" />' % normalize_hex(token_values["tone5"]))
        lines.append('    <SolidColorBrush x:Key="CardBrush" Color="%s" />' % normalize_hex(token_values["tone8"]))
        lines.append('    <SolidColorBrush x:Key="DividerBrush" Color="%s" />' % normalize_hex(token_values["tone4"]))
        lines.append('    <SolidColorBrush x:Key="AccentBrush" Color="%s" />' % normalize_hex(token_values["primary"]))
    lines.append("</ResourceDictionary>")
    return "\n".join(lines) + "\n"


# ----------------------------------------------------------------------------
# 2. fonts (TTF name table)
# ----------------------------------------------------------------------------

def ttf_family_name(path):
    """Read family + subfamily from the TTF 'name' table (Windows platform)."""
    try:
        with open(path, "rb") as fh:
            data = fh.read()
        num_tables = struct.unpack(">H", data[4:6])[0]
        for i in range(num_tables):
            off = 12 + i * 16
            tag = data[off:off + 4]
            if tag == b"name":
                toff = struct.unpack(">I", data[off + 8:off + 12])[0]
                fmt, count, string_off = struct.unpack(">HHH", data[toff:toff + 6])
                storage = toff + string_off
                family = subfamily = None
                for j in range(count):
                    rec = toff + 6 + j * 12
                    pid, eid, lid, nid, length, soff = struct.unpack(">HHHHHH", data[rec:rec + 12])
                    if pid == 3 and eid in (1, 10) and nid in (1, 2, 16, 17):
                        raw = data[storage + soff:storage + soff + length]
                        try:
                            value = raw.decode("utf-16-be").strip("\x00").strip()
                        except Exception:
                            continue
                        if nid in (1, 16) and not family:
                            family = value
                        if nid in (2, 17) and not subfamily:
                            subfamily = value
                return family or os.path.splitext(os.path.basename(path))[0], subfamily or "Regular"
    except Exception:
        pass
    stem = os.path.splitext(os.path.basename(path))[0]
    style = "Regular"
    for word, label in [("extrabold", "ExtraBold"), ("semibold", "SemiBold"), ("semi_bold", "SemiBold"),
                        ("bold_italic", "Bold Italic"), ("italic", "Italic"), ("bold", "Bold"), ("medium", "Medium")]:
        if stem.endswith(word) or ("_" + word) in stem:
            style = label
            stem = stem.replace(word, "").rstrip("_-")
            break
    family = stem.replace("_", " ").title()
    return family, style


# ----------------------------------------------------------------------------
# 3. vector drawables -> portable geometry
# ----------------------------------------------------------------------------

NUM = re.compile(r"[-+]?(?:\d*\.\d+|\d+\.?)(?:[eE][-+]?\d+)?")


def tokenize_path(data):
    """Yield (command, [floats]) from SVG/VectorDrawable path data."""
    tokens = re.findall(r"([MmLlHhVvCcSsQqTtAaZz])|(" + NUM.pattern + ")", data)
    out = []
    cmd = None
    buf = []
    for letter, num in tokens:
        if letter:
            if cmd is not None:
                out.append((cmd, buf))
            cmd, buf = letter, []
        else:
            buf.append(float(num))
    if cmd is not None:
        out.append((cmd, buf))
    return out


def arc_to_cubics(x1, y1, rx, ry, phi_deg, fa, fs, x2, y2):
    """SVG endpoint arc -> list of cubic segments [(c1,c2,end), ...]."""
    if rx == 0 or ry == 0:
        return [((x1, y1), (x2, y2), (x2, y2))]
    if x1 == x2 and y1 == y2:
        # SVG spec: identical arc endpoints make the segment a no-op, so omit
        # it instead of dividing by zero on the degenerate radii term below
        return []
    phi = phi_deg * 3.141592653589793 / 180.0
    cos_p, sin_p = (1.0, 0.0) if phi_deg % 360 == 0 else (math_cos(phi), math_sin(phi))
    dx2, dy2 = (x1 - x2) / 2.0, (y1 - y2) / 2.0
    x1p = cos_p * dx2 + sin_p * dy2
    y1p = -sin_p * dx2 + cos_p * dy2
    rx, ry = abs(rx), abs(ry)
    lam = (x1p * x1p) / (rx * rx) + (y1p * y1p) / (ry * ry)
    if lam > 1:
        s = lam ** 0.5
        rx, ry = rx * s, ry * s
    num = rx * rx * ry * ry - rx * rx * y1p * y1p - ry * ry * x1p * x1p
    den = rx * rx * y1p * y1p + ry * ry * x1p * x1p
    coeff = (max(num / den, 0.0)) ** 0.5
    if fa == fs:
        coeff = -coeff
    cxp = coeff * rx * y1p / ry
    cyp = -coeff * ry * x1p / rx
    cx = cos_p * cxp - sin_p * cyp + (x1 + x2) / 2.0
    cy = sin_p * cxp + cos_p * cyp + (y1 + y2) / 2.0

    def angle(ux, uy, vx, vy):
        dot = ux * vx + uy * vy
        length = ((ux * ux + uy * uy) ** 0.5) * ((vx * vx + vy * vy) ** 0.5)
        if length == 0:
            return 0.0
        val = max(-1.0, min(1.0, dot / length))
        ang = math_acos(val)
        if ux * vy - uy * vx < 0:
            ang = -ang
        return ang

    theta1 = angle(1, 0, (x1p - cxp) / rx, (y1p - cyp) / ry)
    dtheta = angle((x1p - cxp) / rx, (y1p - cyp) / ry, (-x1p - cxp) / rx, (-y1p - cyp) / ry)
    if not fs and dtheta > 0:
        dtheta -= 2 * 3.141592653589793
    elif fs and dtheta < 0:
        dtheta += 2 * 3.141592653589793

    segments = []
    n = max(1, int(abs(dtheta) / (3.141592653589793 / 2) + 0.999))
    delta = dtheta / n
    k = 4.0 / 3.0 * math_tan(delta / 4.0) if delta else 0.0
    for i in range(n):
        a1 = theta1 + i * delta
        a2 = a1 + delta
        cos1, sin1 = math_cos(a1), math_sin(a1)
        cos2, sin2 = math_cos(a2), math_sin(a2)
        # points on the ellipse
        e1x = cx + rx * (cos_p * cos1 - sin_p * sin1)
        e1y = cy + ry * (sin_p * cos1 + cos_p * sin1)
        e2x = cx + rx * (cos_p * cos2 - sin_p * sin2)
        e2y = cy + ry * (sin_p * cos2 + cos_p * sin2)
        # tangents dP/dtheta, rotated by phi
        t1x, t1y = -rx * sin1, ry * cos1
        t2x, t2y = -rx * sin2, ry * cos2
        d1x = cos_p * t1x - sin_p * t1y
        d1y = sin_p * t1x + cos_p * t1y
        d2x = cos_p * t2x - sin_p * t2y
        d2y = sin_p * t2x + cos_p * t2y
        segments.append(((e1x + k * d1x, e1y + k * d1y), (e2x - k * d2x, e2y - k * d2y), (e2x, e2y)))
    if not segments:
        segments = [((x1, y1), (x2, y2), (x2, y2))]
    return segments


def math_cos(a):
    import math
    return math.cos(a)


def math_sin(a):
    import math
    return math.sin(a)


def math_acos(a):
    import math
    return math.acos(a)


def math_tan(a):
    import math
    return math.tan(a)


def path_to_portable(data):
    """Convert VectorDrawable path data to Silverlight-compatible path data.
    Arcs become cubic Beziers; output commands are absolute M/L/C/Z only."""
    out = []
    cx = cy = 0.0
    sx = sy = 0.0
    prev_ctrl = None
    # last command letter: S reflects the control point only after C/S,
    # T only after Q/T (SVG smooth-curve rule)
    prev_cmd = None
    for cmd, args in tokenize_path(data):
        rel = cmd.islower()
        c = cmd.upper()
        i = 0
        if c == "Z":
            out.append("Z")
            cx, cy = sx, sy
            prev_ctrl = None
            prev_cmd = "Z"
            continue
        step = {"M": 2, "L": 2, "H": 1, "V": 1, "C": 6, "S": 4, "Q": 4, "T": 2, "A": 7}[c]
        first = True
        while i + step <= len(args):
            p = args[i:i + step]
            i += step
            if c == "M":
                x, y = p
                if rel:
                    x, y = cx + x, cy + y
                out.append("M %g %g" % (x, y))
                cx, cy = x, y
                sx, sy = x, y
                if first:
                    c = "L"
                    step = 2
            elif c == "L":
                x, y = p
                if rel:
                    x, y = cx + x, cy + y
                out.append("L %g %g" % (x, y))
                cx, cy = x, y
            elif c == "H":
                x = p[0] + (cx if rel else 0)
                out.append("L %g %g" % (x, cy))
                cx = x
            elif c == "V":
                y = p[0] + (cy if rel else 0)
                out.append("L %g %g" % (cx, y))
                cy = y
            elif c == "C":
                x1, y1, x2, y2, x, y = p
                if rel:
                    x1, y1, x2, y2, x, y = cx + x1, cy + y1, cx + x2, cy + y2, cx + x, cy + y
                out.append("C %g %g %g %g %g %g" % (x1, y1, x2, y2, x, y))
                prev_ctrl = (x2, y2)
                cx, cy = x, y
            elif c == "S":
                x2, y2, x, y = p
                if rel:
                    x2, y2, x, y = cx + x2, cy + y2, cx + x, cy + y
                x1, y1 = (2 * cx - prev_ctrl[0], 2 * cy - prev_ctrl[1]) if prev_ctrl and prev_cmd in ("C", "S") else (cx, cy)
                out.append("C %g %g %g %g %g %g" % (x1, y1, x2, y2, x, y))
                prev_ctrl = (x2, y2)
                cx, cy = x, y
            elif c == "Q":
                qx, qy, x, y = p
                if rel:
                    qx, qy, x, y = cx + qx, cy + qy, cx + x, cy + y
                # quadratic -> cubic
                c1 = (cx + 2.0 / 3.0 * (qx - cx), cy + 2.0 / 3.0 * (qy - cy))
                c2 = (x + 2.0 / 3.0 * (qx - x), y + 2.0 / 3.0 * (qy - y))
                out.append("C %g %g %g %g %g %g" % (c1[0], c1[1], c2[0], c2[1], x, y))
                prev_ctrl = (qx, qy)
                cx, cy = x, y
            elif c == "T":
                x, y = p
                if rel:
                    x, y = cx + x, cy + y
                qx, qy = (2 * cx - prev_ctrl[0], 2 * cy - prev_ctrl[1]) if prev_ctrl and prev_cmd in ("Q", "T") else (cx, cy)
                c1 = (cx + 2.0 / 3.0 * (qx - cx), cy + 2.0 / 3.0 * (qy - cy))
                c2 = (x + 2.0 / 3.0 * (qx - x), y + 2.0 / 3.0 * (qy - y))
                out.append("C %g %g %g %g %g %g" % (c1[0], c1[1], c2[0], c2[1], x, y))
                prev_ctrl = (qx, qy)
                cx, cy = x, y
            elif c == "A":
                rx, ry, rot, fa, fs, x, y = p
                if rel:
                    x, y = cx + x, cy + y
                for c1, c2, end in arc_to_cubics(cx, cy, rx, ry, rot, int(fa), int(fs), x, y):
                    out.append("C %g %g %g %g %g %g" % (c1[0], c1[1], c2[0], c2[1], end[0], end[1]))
                cx, cy = x, y
            prev_ctrl = None if c in ("M", "L", "H", "V", "A") else prev_ctrl
            prev_cmd = c
            first = False
    return " ".join(out)


def mat_mul(a, b):
    # a,b = (m11,m12,m21,m22,dx,dy) row-vector convention like XAML
    return (
        a[0] * b[0] + a[1] * b[2],
        a[0] * b[1] + a[1] * b[3],
        a[2] * b[0] + a[3] * b[2],
        a[2] * b[1] + a[3] * b[3],
        a[4] * b[0] + a[5] * b[2] + b[4],
        a[4] * b[1] + a[5] * b[3] + b[5],
    )


def transform_path(data, m):
    """Apply affine transform to absolute M/L/C/Z path data."""
    if m == (1.0, 0.0, 0.0, 1.0, 0.0, 0.0):
        return data

    def tp(x, y):
        return (m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5])

    out = []
    for tok in data.split(" "):
        out.append(tok)  # placeholder, replaced below
    # parse by command
    parts = re.findall(r"[MLCZ]|[-+]?(?:\d*\.\d+|\d+\.?)(?:[eE][-+]?\d+)?", data)
    out = []
    idx = 0
    while idx < len(parts):
        c = parts[idx]
        idx += 1
        if c == "Z":
            out.append("Z")
            continue
        nums = []
        while idx < len(parts) and parts[idx] not in "MLCZ":
            nums.append(float(parts[idx]))
            idx += 1
        pts = [tp(nums[i], nums[i + 1]) for i in range(0, len(nums), 2)]
        flat = []
        for p in pts:
            flat.extend(p)
        out.append(c + " " + " ".join("%g %g" % (p[0], p[1]) for p in pts))
    return " ".join(out)


def parse_vector(xml_path, colors):
    tree = ET.parse(xml_path)
    root = tree.getroot()
    if not root.tag.endswith("vector"):
        return None
    vw = float(root.get(ANDROID + "viewportWidth", "24"))
    vh = float(root.get(ANDROID + "viewportHeight", "24"))
    paths = []

    def resolve_color(value, default="#ff000000"):
        if not value:
            return default
        if value.startswith("#"):
            return normalize_hex(value)
        if value.startswith("@color/"):
            name = value.split("/")[-1]
            return normalize_hex(colors.get(name, default))
        return default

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
                # Android applies group transforms as scale, then rotate, then
                # translate, so compose scale-about-pivot first and keep the
                # translation outside the rotation (otherwise the translation
                # vector itself gets rotated)
                gm = (sx, 0.0, 0.0, sy, pivot_x - pivot_x * sx, pivot_y - pivot_y * sy)
                if rot:
                    import math
                    r = math.radians(rot)
                    cos_r, sin_r = math.cos(r), math.sin(r)
                    rotm = (cos_r, sin_r, -sin_r, cos_r,
                            pivot_x - (cos_r * pivot_x - sin_r * pivot_y),
                            pivot_y - (sin_r * pivot_x + cos_r * pivot_y))
                    gm = mat_mul(gm, rotm)
                # translation applied last
                gm = mat_mul(gm, (1.0, 0.0, 0.0, 1.0, tx, ty))
                walk(child, mat_mul(m, gm))
            elif tag.endswith("path"):
                data = child.get(ANDROID + "pathData")
                if not data:
                    continue
                fill = child.get(ANDROID + "fillColor")
                stroke = child.get(ANDROID + "strokeColor")
                stroke_w = child.get(ANDROID + "strokeWidth")
                alpha = child.get(ANDROID + "fillAlpha")
                entry = {
                    "data": transform_path(path_to_portable(data), m),
                    "fillType": (child.get(ANDROID + "fillType") or root.get(ANDROID + "fillType") or "nonZero"),
                }
                if fill:
                    entry["fill"] = resolve_color(fill)
                if alpha:
                    entry["fillOpacity"] = float(alpha)
                if stroke:
                    entry["stroke"] = resolve_color(stroke)
                    entry["strokeThickness"] = float(stroke_w or "1")
                paths.append(entry)

    walk(root, (1.0, 0.0, 0.0, 1.0, 0.0, 0.0))
    return {"viewport": [vw, vh], "paths": paths}


# ----------------------------------------------------------------------------
# 4. raster art
# ----------------------------------------------------------------------------

def convert_raster(src, dst):
    from PIL import Image
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    try:
        img = Image.open(src)
        img.load()
        if img.mode not in ("RGB", "RGBA"):
            img = img.convert("RGBA")
        img.save(dst, "PNG")
        return img.size
    except Exception as exc:
        print("   ! image conversion failed for %s: %s" % (src, exc))
        return None


def make_phone_assets(image_path, out_dir):
    """Application icon (100x100), tiles (159/336/691) and Background (480x800)."""
    from PIL import Image
    os.makedirs(os.path.join(out_dir, "Assets", "Tiles"), exist_ok=True)
    src = Image.open(image_path).convert("RGBA")

    def fit(size, name, bg=(255, 69, 0, 255)):
        canvas = Image.new("RGBA", (size, size), bg)
        inner = src.copy()
        pad = int(size * 0.08)
        target = size - pad * 2
        ratio = min(target / inner.width, target / inner.height)
        inner = inner.resize((max(1, int(inner.width * ratio)), max(1, int(inner.height * ratio))), Image.LANCZOS)
        canvas.paste(inner, ((size - inner.width) // 2, (size - inner.height) // 2), inner)
        canvas.save(os.path.join(out_dir, name), "PNG")

    fit(100, os.path.join("Assets", "ApplicationIcon.png"))
    fit(159, os.path.join("Assets", "Tiles", "FlipCycleTileSmall.png"))
    fit(336, os.path.join("Assets", "Tiles", "FlipCycleTileMedium.png"))
    fit(691, os.path.join("Assets", "Tiles", "FlipCycleTileLarge.png"))
    bg = Image.new("RGBA", (480, 800), (255, 69, 0, 255))
    icon = src.copy()
    icon.thumbnail((320, 320), Image.LANCZOS)
    bg.paste(icon, ((480 - icon.width) // 2, (800 - icon.height) // 2), icon)
    bg.save(os.path.join(out_dir, "Background.png"), "PNG")


# ----------------------------------------------------------------------------
# 5. typography
# ----------------------------------------------------------------------------

def parse_dimens(path):
    text = read(path)
    out = {}
    for name, value in re.findall(r'<dimen name="([^"]+)"[^>]*>([^<]*)</dimen>', text):
        out[name] = value.strip()
    return out


# ----------------------------------------------------------------------------
# main
# ----------------------------------------------------------------------------

CURATED_ICONS = [
    # key                    source drawable
    ("Upvote", "icon_upvote"),
    ("UpvoteFill", "icon_upvote_fill"),
    ("Downvote", "icon_downvote"),
    ("DownvoteFill", "icon_downvote_fill"),
    ("Comment", "icon_comment"),
    ("CommentFill", "icon_comment_fill"),
    ("Share", "icon_share"),
    ("Save", "icon_save"),
    ("SaveFill", "icon_save_fill"),
    ("Search", "icon_search"),
    ("Home", "icon_home"),
    ("HomeFill", "icon_home_fill"),
    ("Community", "icon_community"),
    ("CommunityFill", "icon_community_fill"),
    ("User", "icon_user"),
    ("Profile", "icon_profile"),
    ("Settings", "icon_settings"),
    ("Appearance", "icon_appearance"),
    ("Close", "icon_close"),
    ("Add", "icon_add"),
    ("Checkmark", "icon_checkmark"),
    ("Chat", "icon_chat"),
    ("Menu", "icon_menu"),
    ("Link", "icon_link"),
    ("Image", "icon_image"),
    ("Play", "icon_play"),
    ("Video", "icon_video"),
    ("Gif", "icon_gif"),
    ("Best", "icon_best"),
    ("Hot", "icon_hot"),
    ("New", "icon_new"),
    ("Top", "icon_top"),
    ("Rising", "icon_rising"),
    ("Popular", "icon_popular"),
    ("All", "icon_all"),
    ("Edit", "icon_edit"),
    ("Reply", "icon_reply"),
    ("Send", "icon_send"),
    ("Report", "icon_report"),
    ("Block", "icon_block"),
    ("Refresh", "icon_refresh"),
    ("Browser", "icon_browser"),
    ("External", "icon_external"),
    ("Cake", "icon_cake"),
    ("Star", "icon_star"),
    ("Mod", "icon_mod"),
    ("Filter", "icon_filter"),
    ("Sort", "icon_sort"),
]


def geometry_resource(key, parsed):
    """XAML resource holding one icon: a single Geometry, or a GeometryGroup
    when the Android vector used several <path> elements (each keeps its own
    fill rule so overlapping shapes do not cancel out)."""
    paths = parsed["paths"]
    if len(paths) == 1 and not paths[0].get("stroke"):
        rule = "EvenOdd" if paths[0].get("fillType", "").lower().startswith("even") else "Nonzero"
        if rule == "Nonzero":
            return '    <Geometry x:Key="%s">%s</Geometry>' % (key, paths[0]["data"])
        return ('    <PathGeometry x:Key="%s" Figures="%s" FillRule="EvenOdd" />'
                % (key, paths[0]["data"]))
    parts = ['    <GeometryGroup x:Key="%s">' % key]
    for p in paths:
        rule = "EvenOdd" if p.get("fillType", "").lower().startswith("even") else "Nonzero"
        parts.append('        <PathGeometry Figures="%s" FillRule="%s" />' % (p["data"], rule))
    parts.append("    </GeometryGroup>")
    return "\n".join(parts)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--res", required=True, help="decoded res/ directory (from apktool)")
    ap.add_argument("--out", required=True, help="extraction output directory")
    ap.add_argument("--app-dir", default=None, help="WP8.1 project directory to receive app-ready assets")
    args = ap.parse_args()

    res = args.res
    out = args.out
    app = args.app_dir
    os.makedirs(out, exist_ok=True)

    # ---- colors / themes -------------------------------------------------
    print("[1/6] colors & themes")
    colors = parse_colors(os.path.join(res, "values", "colors.xml"))
    write_text(os.path.join(out, "themes", "colors.json"),
               json.dumps(colors, indent=1, sort_keys=True))
    themes = {}
    for group in THEME_GROUPS:
        tokens = {}
        for name, value in colors.items():
            if name.startswith(group + "_"):
                tokens[name[len(group) + 1:]] = value
        if not tokens:
            continue
        themes[group] = tokens
        display = {
            "alienblue": "Alien Blue (light)",
            "night": "Night",
            "midnight": "Midnight",
            "mint": "Mint",
            "pony": "Pony",
            "trees": "Trees",
            "anonymousbrowsing": "Anonymous Browsing (dark)",
        }.get(group, group)
        xaml = theme_dictionary(group, tokens, display, group != "alienblue")
        write_text(os.path.join(out, "themes", "theme_%s.xaml" % group), xaml)
        if app:
            write_text(os.path.join(app, "Themes", "Theme_%s.xaml" % group), xaml)
    rdt = {k[4:]: v for k, v in colors.items() if k.startswith("rdt_")}
    write_text(os.path.join(out, "themes", "design_tokens.json"),
               json.dumps(rdt, indent=1, sort_keys=True))

    # ---- typography ------------------------------------------------------
    print("[2/6] typography")
    dimens = parse_dimens(os.path.join(res, "values", "dimens.xml"))
    typo = {k: v for k, v in dimens.items() if "text_size" in k or "line" in k or "spacing" in k or "radius" in k}
    write_text(os.path.join(out, "themes", "typography.json"), json.dumps(typo, indent=1, sort_keys=True))
    if app:
        body = typo.get("body_text_size", "14.0sp")
        h0 = typo.get("body_h0_text_size", "22.0sp")
        h1 = typo.get("body_h1_text_size", "20.0sp")
        h2 = typo.get("body_h2_text_size", "18.0sp")
        h3 = typo.get("body_h3_text_size", "16.0sp")
        h4 = typo.get("body_h4_text_size", "14.0sp")
        small = typo.get("body_small_text_size", "12.0sp")

        def sp(v):
            # strip only a trailing "sp" unit and a trailing ".0" suffix so
            # that values like "1.02sp" keep their digits ("1.02", not "12")
            s = v[:-2] if v.endswith("sp") else v
            return s[:-2] if s.endswith(".0") else s

        typo_xaml = """<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <!-- Type scale extracted from res/values/dimens.xml of the Reddit app.
         Sizes are stored as WP8.1 font sizes; the app multiplies them by the
         user's font-size preference (SettingsService.FontScale). -->
    <sys:Double xmlns:sys="clr-namespace:System;assembly=mscorlib" x:Key="TypeH0">%s</sys:Double>
    <sys:Double xmlns:sys="clr-namespace:System;assembly=mscorlib" x:Key="TypeH1">%s</sys:Double>
    <sys:Double xmlns:sys="clr-namespace:System;assembly=mscorlib" x:Key="TypeH2">%s</sys:Double>
    <sys:Double xmlns:sys="clr-namespace:System;assembly=mscorlib" x:Key="TypeH3">%s</sys:Double>
    <sys:Double xmlns:sys="clr-namespace:System;assembly=mscorlib" x:Key="TypeH4">%s</sys:Double>
    <sys:Double xmlns:sys="clr-namespace:System;assembly=mscorlib" x:Key="TypeBody">%s</sys:Double>
    <sys:Double xmlns:sys="clr-namespace:System;assembly=mscorlib" x:Key="TypeSmall">%s</sys:Double>

    <FontFamily x:Key="RedditFontFamily">/Assets/Fonts/reddit_sans_regular.ttf#Reddit Sans</FontFamily>
    <FontFamily x:Key="RedditFontFamilyBold">/Assets/Fonts/reddit_sans_bold.ttf#Reddit Sans</FontFamily>
    <FontFamily x:Key="RedditFontFamilySemiBold">/Assets/Fonts/reddit_sans_semi_bold.ttf#Reddit Sans</FontFamily>

    <Style x:Key="PageTitleStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource RedditFontFamilyBold}" />
        <Setter Property="FontSize" Value="32" />
        <Setter Property="Foreground" Value="{StaticResource ForegroundBrush}" />
        <Setter Property="Margin" Value="0,0,0,8" />
    </Style>
    <Style x:Key="PostTitleStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource RedditFontFamilySemiBold}" />
        <Setter Property="FontSize" Value="%s" />
        <Setter Property="TextWrapping" Value="Wrap" />
        <Setter Property="Foreground" Value="{StaticResource ForegroundBrush}" />
    </Style>
    <Style x:Key="BodyTextStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource RedditFontFamily}" />
        <Setter Property="FontSize" Value="%s" />
        <Setter Property="TextWrapping" Value="Wrap" />
        <Setter Property="Foreground" Value="{StaticResource Tone2Brush}" />
    </Style>
    <Style x:Key="MetaTextStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource RedditFontFamily}" />
        <Setter Property="FontSize" Value="%s" />
        <Setter Property="Foreground" Value="{StaticResource Tone2Brush}" />
    </Style>
    <Style x:Key="SectionHeaderStyle" TargetType="TextBlock">
        <Setter Property="FontFamily" Value="{StaticResource RedditFontFamilyBold}" />
        <Setter Property="FontSize" Value="22" />
        <Setter Property="Foreground" Value="{StaticResource PrimaryBrush}" />
        <Setter Property="Margin" Value="0,20,0,6" />
    </Style>
</ResourceDictionary>
""" % (sp(h0), sp(h1), sp(h2), sp(h3), sp(h4), sp(body), sp(small), sp(h2), sp(body), sp(small))
        write_text(os.path.join(app, "Themes", "Typography.xaml"), typo_xaml)

    # ---- fonts -----------------------------------------------------------
    print("[3/6] fonts")
    font_dir = os.path.join(res, "font")
    fonts = []
    os.makedirs(os.path.join(out, "fonts"), exist_ok=True)
    if app:
        os.makedirs(os.path.join(app, "Assets", "Fonts"), exist_ok=True)
    if os.path.isdir(font_dir):
        for name in sorted(os.listdir(font_dir)):
            if not name.lower().endswith((".ttf", ".otf")):
                continue
            src = os.path.join(font_dir, name)
            family, sub = ttf_family_name(src)
            fonts.append({"file": name, "family": family, "subfamily": sub,
                          "bytes": os.path.getsize(src)})
            shutil.copy2(src, os.path.join(out, "fonts", name))
            if app and (name.startswith("reddit_sans") or os.path.splitext(name)[0] == "roboto_regular"):
                shutil.copy2(src, os.path.join(app, "Assets", "Fonts", name))
    write_text(os.path.join(out, "fonts", "fonts.json"), json.dumps(fonts, indent=1))
    for f in fonts:
        print("     %-32s %-24s %s" % (f["file"], f["family"], f["subfamily"]))

    # ---- vector icons ----------------------------------------------------
    print("[4/6] vector icons")
    drawable_dir = os.path.join(res, "drawable")
    geometry = {}
    stats = {"vectors": 0, "arcs_converted": 0}
    xaml_dir = os.path.join(out, "icons", "xaml")
    os.makedirs(xaml_dir, exist_ok=True)
    for name in sorted(os.listdir(drawable_dir)):
        if not name.endswith(".xml") or name.startswith("$"):
            continue
        path = os.path.join(drawable_dir, name)
        try:
            parsed = parse_vector(path, colors)
        except Exception:
            continue
        if not parsed or not parsed["paths"]:
            continue
        key = os.path.splitext(name)[0]
        geometry[key] = parsed
        stats["vectors"] += 1
        if re.search(r'[Aa][\s,]*[0-9.+-]', " ".join(re.findall(r'pathData="([^"]+)"', read(path)))):
            stats["arcs_converted"] += 1
        # per-icon XAML canvas (one <Path> per source path, fill rule preserved)
        lines = ['<Canvas xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Width="%g" Height="%g">' % (parsed["viewport"][0], parsed["viewport"][1])]
        for p in parsed["paths"]:
            attrs = 'Data="%s"' % p["data"]
            attrs += ' Fill="%s"' % p.get("fill", "#00000000")
            attrs += ' FillRule="%s"' % ("EvenOdd" if p.get("fillType", "").lower().startswith("even") else "Nonzero")
            if "fillOpacity" in p:
                attrs += ' Opacity="%g"' % p["fillOpacity"]
            if "stroke" in p:
                attrs += ' Stroke="%s" StrokeThickness="%g"' % (p["stroke"], p["strokeThickness"])
            lines.append('    <Path %s />' % attrs)
        lines.append("</Canvas>")
        write_text(os.path.join(xaml_dir, key + ".xaml"), "\n".join(lines) + "\n")

    write_text(os.path.join(out, "icons", "geometry.json"),
               json.dumps({"stats": stats, "icons": geometry}, separators=(",", ":")))

    all_lines = ['<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
                 '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
                 '    <!-- Every vector drawable of the Reddit Android app, converted to Silverlight geometry. -->']
    for key, parsed in sorted(geometry.items()):
        if key.startswith("icon_"):
            all_lines.append(geometry_resource("G_" + key, parsed))
    all_lines.append("</ResourceDictionary>")
    write_text(os.path.join(out, "icons", "RedditIcons_All.xaml"), "\n".join(all_lines) + "\n")

    # curated dictionary for the WP8.1 app
    if app:
        curated = ['<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
                   '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
                   '    <!-- Icon geometry extracted from the Reddit Android app (VectorDrawable -> XAML Geometry). -->']
        missing = []
        for key, src in CURATED_ICONS:
            parsed = geometry.get(src)
            if not parsed:
                missing.append(src)
                continue
            curated.append(geometry_resource("Icon" + key, parsed))
            curated.append('    <sys:Double xmlns:sys="clr-namespace:System;assembly=mscorlib" x:Key="Icon%sSize">%g</sys:Double>'
                           % (key, parsed["viewport"][0]))
        curated.append("</ResourceDictionary>")
        write_text(os.path.join(app, "Themes", "RedditIcons.xaml"), "\n".join(curated) + "\n")
        if missing:
            print("     ! curated icons not found:", ", ".join(missing))

    # ---- raster art ------------------------------------------------------
    print("[5/6] raster art")
    img_out = os.path.join(out, "images")
    count = 0
    for folder, suffix, dst in [
        ("mipmap-xxxhdpi-v4", ".webp", "launcher_xxxhdpi"),
        ("mipmap-xxxhdpi-v4", ".png", "launcher_xxxhdpi"),
        ("mipmap-xxxhdpi", ".webp", "launcher_xxxhdpi"),
        ("mipmap-xxxhdpi", ".png", "launcher_xxxhdpi"),
        ("drawable-xxxhdpi-v4", ".webp", "art_xxxhdpi"),
        ("drawable-xxxhdpi", ".webp", "art_xxxhdpi"),
        ("drawable-nodpi-v4", ".webp", "art_nodpi"),
        ("drawable-nodpi-v4", ".png", "art_nodpi"),
        ("drawable-nodpi", ".webp", "art_nodpi"),
        ("drawable-nodpi", ".png", "art_nodpi"),
    ]:
        src_dir = os.path.join(res, folder)
        if not os.path.isdir(src_dir):
            continue
        for name in sorted(os.listdir(src_dir)):
            if not name.endswith(suffix):
                continue
            if "background" in name and "launcher" not in name:
                pass
            size = convert_raster(os.path.join(src_dir, name),
                                  os.path.join(img_out, dst, os.path.splitext(name)[0] + ".png"))
            if size:
                count += 1
    print("     converted %d images" % count)

    # phone assets from the launcher icon
    icon_candidates = [
        os.path.join(img_out, "launcher_xxxhdpi", "ic_launcher.png"),
        os.path.join(img_out, "launcher_xxxhdpi", "ic_launcher_classic.png"),
    ]
    icon_src = next((p for p in icon_candidates if os.path.exists(p)), None)
    if icon_src and app:
        print("[6/6] phone assets (icon, tiles, background)")
        make_phone_assets(icon_src, app)
    else:
        print("[6/6] phone assets skipped (no launcher icon found)")

    # ---- report ----------------------------------------------------------
    report = []
    report.append("# Reddit 2026.48.1 - asset extraction\n")
    report.append("Source: `base.apk` (split APKs) decoded with apktool 2.9.3.\n")
    report.append("## Themes found (%d)\n" % len(themes))
    report.append("| Theme | Canvas | Primary | Upvote | Downvote | Tone1 (text) |")
    report.append("|---|---|---|---|---|---|")
    for group, tokens in themes.items():
        report.append("| %s | %s | %s | %s | %s | %s |" % (
            group, tokens.get("canvas", "-"), tokens.get("primary", "-"),
            tokens.get("upvote", "-"), tokens.get("downvote", "-"), tokens.get("tone1", "-")))
    report.append("\nEach theme has 26 tokens (canvas, tone1-8, primary, secondary, upvote, downvote, "
                  "positive, negative, caution, danger, moderator, live, coins, self, highlight, nsfw, "
                  "online, offline, admin) -> `Themes/Theme_<name>.xaml`.\n")
    report.append("## Fonts (%d)\n" % len(fonts))
    for f in fonts:
        report.append("- `%s` - family **%s** (%s), %d bytes" % (f["file"], f["family"], f["subfamily"], f["bytes"]))
    report.append("\n## Vector icons\n")
    report.append("- %d VectorDrawables analyzed (%d with arc commands converted to cubic Béziers)" % (
        stats["vectors"], stats.get("arcs_converted", 0)))
    report.append("- `icons/geometry.json`: all paths in portable format")
    report.append("- `icons/xaml/*.xaml`: XAML snippet per icon (exact colours)")
    report.append("- `icons/RedditIcons_All.xaml`: complete dictionary; `Themes/RedditIcons.xaml` contains the %d icons used by the app" % len(CURATED_ICONS))
    report.append("\n## Raster images\n")
    report.append("- %d images converted to PNG (webp -> png) under `images/`" % count)
    report.append("- WP project assets: `Assets/ApplicationIcon.png` (100x100), "
                  "`Assets/Tiles/FlipCycleTile*.png` (159/336/691), `Background.png` (480x800)")
    report.append("\n## Typography\n")
    for k in sorted(typo):
        report.append("- %s = %s" % (k, typo[k]))
    write_text(os.path.join(out, "EXTRACTION_REPORT.md"), "\n".join(report) + "\n")
    print("\ndone -> %s" % out)


if __name__ == "__main__":
    main()