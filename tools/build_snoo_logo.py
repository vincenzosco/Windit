# -*- coding: utf-8 -*-
"""Generates Windit/Controls/SnooLogo.xaml from extracted/icons/RedditIcons_All.xaml
(G_icon_snoo_logo) using the per-path colors of the Android source drawable
(re_base/res/drawable/icon_snoo_logo.xml). Flat colors approximate the original
radial gradients — imperceptible at 26-40px. Same SL grammar normalization as
tools/build_windit_icons.py (commas -> spaces, single spaces)."""
import re

ROOT = r"C:/Users/Vincenzo/Documents/Windit"
SRC = ROOT + "/extracted/icons/RedditIcons_All.xaml"
OUT = ROOT + "/Windit/Controls/SnooLogo.xaml"

# path index (in the 17 real paths, excluding the clip-path bbox) -> flat fill
# derived from res/drawable/icon_snoo_logo.xml + its gradient drawables.
COLORS = [
    "#FF4500",  # 0 badge
    "#FFFFFF",  # 1 left eye (white gradient)
    "#FFFFFF",  # 2 right eye
    "#FFFFFF",  # 3 face oval
    "#842123",  # 4 mouth
    "#842123",  # 5 mouth
    "#FFFFFF",  # 6 cheek highlight
    "#FF6101",  # 7 cheek blush
    "#BBCFDA",  # 8 mouth line
    "#FFFFFF",  # 9 mouth line highlight
    "#172E35",  # 10 mouth shadow
    "#FFFFFF",  # 11 antenna ball
    "#172E35",  # 12 antenna stalk
    "#FF6101",  # 13 mark
    "#FF6101",  # 14 mark
    "#FFC49C",  # 15 eye glint
    "#FFC49C",  # 16 eye glint
]

def normalize(fig):
    fig = fig.replace(",", " ")
    fig = re.sub(r"\s+", " ", fig).strip()
    # space before command letters (SL mini-language tolerance)
    fig = re.sub(r"(?<![ A-Z])([MLCZHVQSA])", r" \1", fig)
    return fig.strip()

txt = open(SRC, encoding="utf-8").read()
# Explicit checks (not assert): asserts are stripped by `python -O`, which
# would let a broken source silently overwrite the valid SnooLogo.xaml.
i = txt.find('<GeometryGroup x:Key="G_icon_snoo_logo">')
if i < 0:
    raise ValueError("G_icon_snoo_logo GeometryGroup not found in " + SRC)
j = txt.find("</GeometryGroup>", i)
if j < 0:
    raise ValueError("G_icon_snoo_logo GeometryGroup not closed in " + SRC)
figs = re.findall(r'Figures="([^"]+)"', txt[i:j])
if len(figs) != 18:
    raise ValueError("G_icon_snoo_logo: expected 18 Figures, got %d" % len(figs))
figs = figs[1:]  # drop clip-path bbox
if not figs or len(figs) != len(COLORS):
    raise ValueError("G_icon_snoo_logo: expected %d paths after clip drop, got %d"
                     % (len(COLORS), len(figs)))

paths = []
for k, (fig, fill) in enumerate(zip(figs, COLORS)):
    paths.append(
        '            <Path Data="%s" Fill="%s" />' % (normalize(fig), fill))

xaml = """<UserControl x:Class="Windit.Controls.SnooLogo"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">

    <!-- Reddit snoo logo (vector from the official Android app's
         icon_snoo_logo drawable, Reddit_2026.48.1). Brand mark: colors are
         intentionally fixed and do NOT follow app themes. -->
    <Viewbox Stretch="Uniform">
        <Grid Width="256" Height="256">
%s
        </Grid>
    </Viewbox>
</UserControl>
""" % "\n".join(paths)

open(OUT, "w", encoding="utf-8", newline="\r\n").write(xaml)
print("written", OUT, len(xaml), "bytes")
print("paths:", len(paths))