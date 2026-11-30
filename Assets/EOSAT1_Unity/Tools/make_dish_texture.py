#!/usr/bin/env python3
"""
make_dish_texture.py - the face of the folding dish antenna (Scripts/Unity/DishAntenna.cs).

    python3 make_dish_texture.py        # writes ../Assets/EOSAT1/Resources/EosatDishReflector.png

The picture covers the whole open dish seen from the front: u = 0.5 + x / D, v = 0.5 + z / D
(x across the dish, towards the wings; z along the centre strip). White paint, as on real
space reflectors (a shiny dish would focus the Sun onto the feed), with rows of rivets where
the ribs sit behind it, like the dotted lines on the client's reference picture, and a soft
line along each hinge seam. It loads from Resources at run time, so no scene rebuild is needed.
Keep the rib positions in step with dish_model.py and DishAntenna.cs.
"""
import math
import os

import numpy as np
from PIL import Image, ImageDraw

from dish_model import CROSS_RIB_Z, HUB_R, STRIP, STRIP_RIB_X, WING_RIB_X

N = 1024
SS = 3
PAINT = (222, 221, 215)
RIVET = (128, 130, 134)
RIVET_RIM = (92, 94, 98)
SEAM = (176, 176, 172)


def main():
    out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "EOSAT1", "Resources", "EosatDishReflector.png")
    W = N * SS
    img = Image.new("RGB", (W, W), PAINT)
    d = ImageDraw.Draw(img)

    def px(u, v):
        return (u * W, (1 - v) * W)        # image row 0 is v = 1

    def dot(u, v, r, fill):
        x, y = px(u, v)
        rr = r * W
        d.ellipse([x - rr, y - rr, x + rr, y + rr], fill=fill)

    R = 0.5
    rivet_r, pitch = 0.0036, 0.034
    # hinge seams: a soft grey line either side of each gap
    for sx in (-1, 1):
        u = 0.5 + sx * STRIP / 2
        zr = math.sqrt(R * R - (STRIP / 2) ** 2)
        for off in (-0.004, 0.004):
            x0, y0 = px(u + off, 0.5 - zr)
            x1, y1 = px(u + off, 0.5 + zr)
            d.line([x0, y0, x1, y1], fill=SEAM, width=SS * 2)
    # rivets along the ribs behind the face
    for x in (-STRIP_RIB_X, STRIP_RIB_X, -WING_RIB_X, WING_RIB_X):
        zr = math.sqrt(R * R - x * x) - 0.03
        n = int(2 * zr / pitch)
        for k in range(n + 1):
            dot(0.5 + x, 0.5 - zr + 2 * zr * k / n, rivet_r, RIVET)
    for z in (-CROSS_RIB_Z, CROSS_RIB_Z):
        xr = math.sqrt(R * R - z * z) - 0.03
        n = int(2 * xr / pitch)
        for k in range(n + 1):
            x = -xr + 2 * xr * k / n
            if abs(abs(x) - STRIP / 2) < 0.012:      # not on the seam itself
                continue
            dot(0.5 + x, 0.5 + z, rivet_r, RIVET)
    # a ring of rivets near the rim, and round the hub
    for r, count, col in ((0.47, 72, RIVET_RIM), (HUB_R * 0.85, 16, RIVET)):
        for k in range(count):
            a = 2 * math.pi * (k + 0.5) / count
            u, v = 0.5 + r * math.cos(a), 0.5 + r * math.sin(a)
            if r > 0.3 and min(abs(abs(u - 0.5) - STRIP / 2), 1) < 0.012:
                continue
            dot(u, v, rivet_r, col)

    img = img.resize((N, N), Image.Resampling.LANCZOS)
    a = np.asarray(img).astype(np.float32)
    # faint mottling in the paint, so a large white face doesn't look like plastic
    rng = np.random.default_rng(11)
    noise = rng.normal(0, 1, (N // 32, N // 32)).astype(np.float32)
    noise = np.asarray(Image.fromarray(noise, "F").resize((N, N), Image.Resampling.BICUBIC))
    a *= (1.0 + 0.006 * noise)[..., None]
    # outside the dish's circle: the same paint (the edge band of the mesh samples it)
    Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGB").save(out, optimize=True)
    print("wrote", os.path.abspath(out))


if __name__ == "__main__":
    main()
