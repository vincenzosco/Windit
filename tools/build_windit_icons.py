"""Regenerate WinditIcons.xaml icon geometry from the Modern UI Icons set
(https://github.com/Templarian/WindowsIcons, CC BY 3.0) and refresh the
ApplicationBar PNGs from the pack's white ("dark") 76x76 appbar icons.

The app keeps the Reddit-app design (layout/colours/typography); only the
iconography switches to the native Windows icon pack, as requested.
"""
import os
import re

WI = r"C:\Users\Vincenzo\AppData\Local\Temp\windowsicons\WindowsPhone"
ROOT = r"C:\Users\Vincenzo\Documents\Windit\Windit"
OUT = os.path.join(ROOT, "Themes", "WinditIcons.xaml")

# app key -> Modern UI Icons file (without appbar. prefix / .xaml)
MAP = {
    "IconAdd": "add",
    "IconAll": "list",
    "IconAppearance": "settings",
    "IconBest": "star",
    "IconBlock": "cancel",
    "IconBrowser": "globe",
    "IconCake": "food.cupcake",
    "IconChat": "chat",
    "IconCheckmark": "checkmark",
    "IconClose": "close",
    "IconComment": "chat",
    "IconCommentFill": "chat",
    "IconCommunity": "home.people",
    "IconCommunityFill": "home.people",
    "IconDownvote": "thumbs.down",
    "IconDownvoteFill": "thumbs.down",
    "IconEdit": "edit",
    "IconExternal": "arrow.corner.up.right",
    "IconFilter": "filter",
    "IconGif": "image.multiple",
    "IconHome": "home",
    "IconHomeFill": "home",
    "IconHot": "lightning",
    "IconImage": "image",
    "IconLink": "link",
    "IconMenu": "interface.list",
    "IconMod": "shield",
    "IconNew": "clock",
    "IconPlay": "control.play",
    "IconPopular": "graph.bar",
    "IconProfile": "user",
    "IconRefresh": "refresh",
    "IconReply": "reply.email",
    "IconReport": "flag",
    "IconRising": "graph.line.up",
    "IconSave": "save",
    "IconSaveFill": "save",
    "IconSearch": "magnify",
    "IconSend": "message.send",
    "IconSettings": "cog",
    "IconShare": "share",
    "IconSort": "sort",
    "IconStar": "notification.star",
    "IconTop": "trophy",
    "IconUpvote": "thumbs.up",
    "IconUpvoteFill": "thumbs.up",
    "IconUser": "user",
    "IconVideo": "video",
}

def geometry(icon):
    path = os.path.join(WI, "xaml", "appbar." + icon + ".xaml")
    text = open(path, encoding="utf-8-sig").read()
    datas = re.findall(r'Data="([^"]+)"', text)
    if not datas:
        raise SystemExit("no Data in " + path)
    data = " ".join(d.strip() for d in datas)
    # The WP8.1 Silverlight XAML parser rejects the "F0"/"F1" fill-rule
    # prefix and comma separators in Path.Data strings (verified on device:
    # "Failed to assign to property 'System.Windows.Shapes.Path.Data'").
    # Strip the rule (Nonzero == F1 default) and use spaces only.
    data = re.sub(r"\bF[01]\s+", "", data)
    data = data.replace(",", " ")
    data = re.sub(r"(?<=[0-9.])(?=[MLCZQHAmlczqha])", " ", data)
    data = re.sub(r"\s+", " ", data).strip()
    return data

lines = [
    '<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
    '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"',
    '                    xmlns:sys="clr-namespace:System;assembly=mscorlib">',
    '    <!-- Icon geometry from the Modern UI Icons pack (Templarian/WindowsIcons,',
    '         https://github.com/Templarian/WindowsIcons, Creative Commons BY 3.0).',
    '         Form proven on the device: single-figure PathGeometry with the',
    '         Figures attribute, GeometryGroup of single-figure PathGeometry for',
    '         multi-figure icons (see tools/build_windit_icons.py). -->',
]
missing = []
keys = []
for key in sorted(MAP):
    try:
        data = geometry(MAP[key])
    except FileNotFoundError:
        missing.append(MAP[key])
        continue
    keys.append(key)
    # WP8.1 Silverlight notes (verified on device with a diagnostic probe):
    #  - <Geometry>text</Geometry> silently yields an empty PathGeometry that
    #    Path.Data rejects ("Value does not fall within the expected range");
    #  - <PathGeometry Figures="..."> breaks the dictionary parse
    #    (PathFigureCollection converter missing);
    #  - a plain <sys:String> resource parses fine and the SAME mini-language
    #    parses fine when written inline as <Path Data="...">.
    # Pages therefore carry the geometry strings inline (see below); this
    # dictionary keeps the strings as the single source of truth + sizes.
    lines.append(f'    <sys:String x:Key="{key}">{data}</sys:String>')
for key in keys:
    lines.append(f'    <sys:Double x:Key="{key}Size">20</sys:Double>')
lines.append("</ResourceDictionary>")

if missing:
    raise SystemExit("missing icon files: " + ", ".join(sorted(set(missing))))

# ---- ApplicationBar PNGs: white icons from the pack ("dark" folder) ---------
APPBAR = {
    "appbar_add.png": "add",
    "appbar_browser.png": "globe",
    "appbar_check.png": "checkmark",
    "appbar_close.png": "close",
    "appbar_edit.png": "edit",
    "appbar_filter.png": "filter",
    "appbar_refresh.png": "refresh",
    "appbar_save.png": "save",
    "appbar_search.png": "magnify",
    "appbar_settings.png": "cog",
    "appbar_share.png": "share",
    "appbar_sort.png": "sort",
}
dst_dir = os.path.join(ROOT, "Assets", "AppBar")
# Pre-flight: read every PNG source before writing ANY output, so one missing
# source aborts cleanly instead of leaving a regenerated dictionary plus a
# half-updated AppBar PNG set behind.
pngs = {}
png_missing = []
for dst, icon in APPBAR.items():
    src = os.path.join(WI, "dark", "appbar." + icon + ".png")
    try:
        pngs[dst] = open(src, "rb").read()
    except FileNotFoundError:
        png_missing.append(src)
if png_missing:
    raise SystemExit("missing appbar PNG files: " + ", ".join(sorted(png_missing)))

open(OUT, "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")
print("WinditIcons.xaml:", len(MAP), "icons written")

for dst, data in pngs.items():
    open(os.path.join(dst_dir, dst), "wb").write(data)
print("appbar PNGs:", len(APPBAR), "copied (76x76 white)")