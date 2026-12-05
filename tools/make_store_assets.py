"""Generate WP8.1 Store packaging assets (Package.appxmanifest) from ApplicationIcon."""
import os
from PIL import Image

root = r"C:\Users\Vincenzo\Documents\Windit\Windit"
icon = Image.open(os.path.join(root, "Assets", "ApplicationIcon.png")).convert("RGBA")
bg = Image.new("RGBA", icon.size, (10, 10, 10, 255))
bg.alpha_composite(icon)
icon = bg

def save(name, size, scale_to_fill=True):
    out = os.path.join(root, "Assets", name)
    if scale_to_fill:
        img = icon.resize(size, Image.LANCZOS)
    else:
        img = Image.new("RGBA", size, (10, 10, 10, 255))
        s = min(size)
        small = icon.resize((s, s), Image.LANCZOS)
        img.alpha_composite(small, ((size[0] - s) // 2, (size[1] - s) // 2))
    img.save(out)
    print(name, size, "->", os.path.getsize(out), "bytes")

save("StoreLogo.png", (50, 50))
save("Logo.png", (44, 44))
save("SquareTile71x71.png", (71, 71))
save("SquareTile150x150.png", (150, 150))
save("SplashScreen.png", (480, 800), scale_to_fill=False)