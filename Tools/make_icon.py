"""Draw PlayroomNative's own icon (original artwork: a play button over toy blocks; no game or console art).

Usage: python -I Tools/make_icon.py <out_dir>   -> icon-1024.png, icon-512.png, icon-256.png
"""
import os
import sys

from PIL import Image, ImageDraw, ImageFilter

S = 2048  # drawn at 2x and scaled down for smooth edges


def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))


def rounded_mask(size, radius):
    mask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, size - 1, size - 1), radius=radius, fill=255)
    return mask


def main(out_dir):
    os.makedirs(out_dir, exist_ok=True)
    # Background: diagonal gradient, deep indigo to bright blue.
    top, bottom = (24, 30, 92), (40, 140, 235)
    bg = Image.new("RGB", (S, S))
    px = bg.load()
    for y in range(S):
        for x in range(0, S):
            t = min(1.0, max(0.0, (x * 0.35 + y * 0.65) / S))
            px[x, y] = lerp(top, bottom, t)
    icon = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    icon.paste(bg, (0, 0), rounded_mask(S, int(S * 0.22)))

    layer = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    # Three toy blocks along the bottom (orange, green, pink), slightly offset like a stack on the floor.
    blocks = [
        ((S * 0.17, S * 0.66, S * 0.39, S * 0.88), (255, 159, 67)),
        ((S * 0.39, S * 0.70, S * 0.61, S * 0.92), (46, 204, 113)),
        ((S * 0.61, S * 0.66, S * 0.83, S * 0.88), (255, 99, 146)),
    ]
    for (x0, y0, x1, y1), color in blocks:
        d.rounded_rectangle((x0 + S * 0.012, y0, x1 - S * 0.012, y1), radius=int(S * 0.035), fill=color + (255,))
        # a lighter top face for a little depth
        d.rounded_rectangle((x0 + S * 0.03, y0 + S * 0.02, x1 - S * 0.03, y0 + S * 0.07), radius=int(S * 0.02),
                            fill=lerp(color, (255, 255, 255), 0.45) + (255,))
    # Play button: a white triangle with rounded corners (mask blurred and thresholded), with a soft shadow.
    tri = [(S * 0.37, S * 0.13), (S * 0.37, S * 0.57), (S * 0.74, S * 0.35)]
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).polygon(tri, fill=255)
    mask = mask.filter(ImageFilter.GaussianBlur(S * 0.03)).point(lambda v: 255 if v > 110 else 0)
    mask = mask.filter(ImageFilter.GaussianBlur(2))
    shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    shadow.putalpha(mask.point(lambda v: v * 100 // 255))
    shadow = shadow.transform((S, S), Image.AFFINE, (1, 0, -S * 0.012, 0, 1, -S * 0.022)).filter(ImageFilter.GaussianBlur(S * 0.018))
    play = Image.new("RGBA", (S, S), (255, 255, 255, 0))
    play.putalpha(mask)
    for part in (layer, shadow, play):
        icon = Image.alpha_composite(icon, part)
    # Keep everything inside the rounded square.
    alpha = rounded_mask(S, int(S * 0.22))
    icon.putalpha(Image.composite(icon.getchannel("A"), Image.new("L", (S, S), 0), alpha))

    for size in (1024, 512, 256):
        icon.resize((size, size), Image.LANCZOS).save(os.path.join(out_dir, f"icon-{size}.png"))
    print("written:", ", ".join(f"icon-{s}.png" for s in (1024, 512, 256)))


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else ".")
