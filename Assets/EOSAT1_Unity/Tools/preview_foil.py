#!/usr/bin/env python3
"""
preview_foil.py - EOS SAT-1 as Unity's URP Lit shader would draw it in the simulation, for
tuning the gold foil without Unity.

    python3 preview_foil.py --out foil.png                     # the reference picture's view
    python3 preview_foil.py --sun side --out side.png          # another Sun direction
    python3 preview_foil.py --compare reference.png --out cmp.png

It builds the same triangles as preview_model.py and shades every pixel the way URP Lit
does (metallic workflow, GGX highlights, the normal map, the metal/smoothness mask) under
the simulation's lights: the Sun (directional, 1.5), Earthshine from below (0.35, blue), the
flat ambient, and the reflection probe of SpaceReflections.cs: the studio sky of
EosatReflectionSky.shader (reflection_sky below, the same sums), or with --real-sky the sky
objects themselves: the sunlit Earth filling the view below (68 degrees round the nadir from
500 km), its glow at the limb, the Sun, and empty space in the probe's "empty sky" colour. The spacecraft points its cameras
at the Earth (body +Z = nadir). No tonemapping, as in the scene (no post-processing).
Reflections of the rest of the spacecraft and shadows are left out.
"""
import argparse
import json
import math
import os

import numpy as np
from PIL import Image

import preview_model as pm

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.join(HERE, "..", "Assets", "EOSAT1", "Textures")


def srgb_to_lin(c):
    c = np.asarray(c, np.float32)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def lin_to_srgb(c):
    c = np.clip(c, 0.0, 1.0)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def nrm(v):
    return v / (np.linalg.norm(v, axis=-1, keepdims=True) + 1e-12)


class Tex:
    def __init__(self, path, srgb):
        a = np.asarray(Image.open(path).convert("RGBA"), np.float32) / 255.0
        if srgb:
            a[..., :3] = srgb_to_lin(a[..., :3])
        self.a = a
        self.h, self.w = a.shape[:2]

    def sample(self, uv, wrap=True):
        """Bilinear; uv (n, 2), v up (Unity)."""
        u = uv[:, 0] * self.w - 0.5
        v = (1.0 - uv[:, 1]) * self.h - 0.5
        x0 = np.floor(u).astype(int)
        y0 = np.floor(v).astype(int)
        fx = (u - x0)[:, None]
        fy = (v - y0)[:, None]
        if wrap:
            xa, xb = x0 % self.w, (x0 + 1) % self.w
            ya, yb = y0 % self.h, (y0 + 1) % self.h
        else:
            xa, xb = np.clip(x0, 0, self.w - 1), np.clip(x0 + 1, 0, self.w - 1)
            ya, yb = np.clip(y0, 0, self.h - 1), np.clip(y0 + 1, 0, self.h - 1)
        a = self.a
        top = a[ya, xa] * (1 - fx) + a[ya, xb] * fx
        bot = a[yb, xa] * (1 - fx) + a[yb, xb] * fx
        return top * (1 - fy) + bot * fy


class Material:
    """URP Lit, metallic workflow, as the scene builder sets it up from eosat1_model.json."""

    def __init__(self, d, texdir=TEX, overrides=None):
        d = dict(d)
        if overrides:
            d.update(overrides)
        self.color = srgb_to_lin(np.array(d.get("color", [0.8, 0.8, 0.8]), np.float32))
        self.metallic = float(d.get("metallic", 0.0))
        self.smoothness = float(d.get("smoothness", 0.5))
        self.uv_scale = float(d.get("uv_scale", 1.0))
        self.bump = float(d.get("normal_scale", 1.0))
        self.env = bool(d.get("environment_reflections", True))
        self.tex = self.normal = self.mask = None
        if d.get("texture_path"):
            self.tex = Tex(d["texture_path"], True)
        elif d.get("texture"):
            self.tex = Tex(os.path.join(texdir, d["texture"]), True)
        if d.get("normal"):
            self.normal = Tex(os.path.join(texdir, d["normal"]), False)
        if d.get("mask"):
            self.mask = Tex(os.path.join(texdir, d["mask"]), False)
        self.wrap = d.get("wrap", True)


# ------------------------------------------------------------------ the sky the probe sees
class Sky:
    """Radiance in every direction (body axes, nadir = +Z), and blurred copies for rough metal."""

    def __init__(self, sun, empty=(0.11, 0.115, 0.13), earth_tex=None, nlat=72, nlon=144, sun_on=1.0, studio=None):
        self.sun = nrm(np.asarray(sun, np.float32))
        self.empty = srgb_to_lin(np.array(empty, np.float32))
        self.studio = studio
        self.nlat, self.nlon = nlat, nlon
        th = (np.arange(nlat) + 0.5) / nlat * np.pi             # from +Z (nadir)
        ph = (np.arange(nlon) + 0.5) / nlon * 2 * np.pi
        TH, PH = np.meshgrid(th, ph, indexing="ij")
        self.dirs = np.stack([np.sin(TH) * np.cos(PH), np.sin(TH) * np.sin(PH), np.cos(TH)], -1).reshape(-1, 3)
        self.solid = (np.sin(TH) * (np.pi / nlat) * (2 * np.pi / nlon)).reshape(-1)
        self.base = self._radiance(self.dirs, earth_tex, sun_on)
        self.levels = {}

    def _radiance(self, d, earth_tex, sun_on):
        n = len(d)
        out = np.tile(self.empty, (n, 1)).astype(np.float32)
        if self.studio:
            # the probe draws only the reflection sky (EosatReflectionSky.shader), nothing else
            return reflection_sky(d, self.sun, np.array([0.0, 0.0, 1.0]), 6371.0 / 6871.0, self.studio, sun_on)
        # the Earth from 500 km fills the view up to 68 degrees from the nadir (+Z)
        R, h = 6371.0, 500.0
        C = np.array([0.0, 0.0, R + h])                          # the Earth's centre
        cos_lim = math.sqrt(1 - (R / (R + h)) ** 2)
        earth = d[:, 2] > cos_lim
        dd = d[earth]
        dc = dd @ C
        t = dc - np.sqrt(np.maximum(dc * dc - (C @ C - R * R), 0))
        hit = dd * t[:, None]
        g = (hit - C) / R                                        # the ground's outward normal there
        ndl = np.clip(g @ self.sun, 0, 1)
        if earth_tex is not None:
            # a patch of the real day map, the point below us on its equator
            lat = np.arcsin(np.clip(g[:, 0], -1, 1))
            lon = np.arctan2(g[:, 1], -g[:, 2])
            uv = np.stack([(lon / (2 * np.pi) + 0.47) % 1.0, 0.5 + lat / np.pi], -1)
            col = earth_tex.sample(uv)[:, :3]
        else:
            col = np.tile(np.array([0.10, 0.13, 0.22], np.float32), (len(dd), 1))
        warm = np.where((ndl * 6 + 0.25)[:, None] < 1, np.array([1.0, 0.72, 0.5], np.float32), 1.0)
        out[earth] = col * (ndl * 0.92)[:, None] * 1.1 * warm      # EosatPlanet: day colour x light x exposure
        # the atmosphere's glow along the limb
        ang = np.arccos(np.clip(d[:, 2], -1, 1))
        limb = np.exp(-((ang - math.acos(cos_lim) + math.radians(0.5)) / math.radians(1.2)) ** 2)
        out += (limb * 0.25)[:, None] * np.array([0.25, 0.45, 1.0], np.float32)
        # the Sun: a small hot disc and its glow (EosatSunGlow, intensity 6)
        if sun_on > 0:
            ang = np.arccos(np.clip(d @ self.sun, -1, 1))
            r = ang / math.radians(0.2666 * 24 / 2)
            glow = np.where(r < 1, (np.clip(1 - r, 0, 1) ** 5) * 0.5 + np.exp(-r * 9) * 0.5, 0)
            out += (glow * 0.55)[:, None] * srgb_to_lin(np.array([1, 0.86, 0.62])) * sun_on
            # the disc is far smaller than a cell here: put its light into the nearest cell
            k = int(np.argmax(d @ self.sun))
            omega_disc = math.pi * math.radians(0.2666) ** 2
            out[k] += 6.0 * omega_disc / self.solid[k] * np.array([1, 0.96, 0.87], np.float32) * sun_on
        return out

    def blurred(self, rough):
        """The sky seen by a metal of this perceptual roughness (URP picks a mip of the probe)."""
        key = round(float(rough), 2)
        if key in self.levels:
            return self.levels[key]
        if key < 0.03:
            self.levels[key] = self.base
            return self.base
        # GGX-ish lobe width for this roughness, as a cone of angle sigma
        a = max(key * key, 0.002)
        sigma = max(math.atan(a) * 1.2, math.radians(1.5))
        out = np.zeros_like(self.base)
        for i0 in range(0, len(self.dirs), 800):
            cosang = self.dirs[i0:i0 + 800] @ self.dirs.T
            w = np.exp(-(np.arccos(np.clip(cosang, -1, 1)) / sigma) ** 2) * self.solid[None, :]
            w /= w.sum(1, keepdims=True)
            out[i0:i0 + 800] = w @ self.base
        self.levels[key] = out.astype(np.float32)
        return self.levels[key]

    def lookup(self, d, rough):
        """Radiance along directions d (n, 3) for roughness per pixel (n,)."""
        th = np.arccos(np.clip(d[:, 2], -1, 1))
        ph = np.arctan2(d[:, 1], d[:, 0]) % (2 * np.pi)
        i = np.clip((th / np.pi * self.nlat).astype(int), 0, self.nlat - 1)
        j = np.clip((ph / (2 * np.pi) * self.nlon).astype(int), 0, self.nlon - 1)
        idx = i * self.nlon + j
        out = np.zeros((len(d), 3), np.float32)
        steps = np.array([0.0, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.8, 1.0])
        k = np.clip(np.searchsorted(steps, rough) - 1, 0, len(steps) - 2)
        f = np.clip((rough - steps[k]) / (steps[k + 1] - steps[k]), 0, 1)
        for kk in np.unique(k):
            sel = k == kk
            lo = self.blurred(steps[kk])[idx[sel]]
            hi = self.blurred(steps[kk + 1])[idx[sel]]
            out[sel] = lo * (1 - f[sel, None]) + hi * f[sel, None]
        return out


def reflection_sky(d, sun, earth_dir, sin_r, p, vis=1.0):
    """EosatReflectionSky.shader, line for line: what the spacecraft's metal mirrors. A broad warm
    key light round the Sun, a cooler fill from the other side, the Earth as a soft cloudy glow
    lit by the Sun (with a blue limb), a small hot Sun disc, and dark space. All of it fades
    with the Sun in an eclipse."""
    d = np.asarray(d, np.float32)
    sun = nrm(np.asarray(sun, np.float32))
    cs = np.clip(d @ sun, -1, 1)
    ang = np.arccos(cs)
    key = np.exp(-(ang / math.radians(p["key_width"])) ** 2) * p["key"]
    fill = np.exp(-((math.pi - ang) / math.radians(p["fill_width"])) ** 2) * p["fill"]
    core = np.exp(-(ang / math.radians(p.get("sun_size", 1.2))) ** 2) * p.get("sun", 8.0)
    sky = (key[:, None] * np.asarray(p["key_color"], np.float32) + fill[:, None] * np.asarray(p["fill_color"], np.float32)
           + core[:, None] * np.asarray(p["key_color"], np.float32))
    # the Earth
    ed = nrm(np.asarray(earth_dir, np.float32))
    ce = np.clip(d @ ed, -1, 1)
    cos_r = math.sqrt(1 - sin_r * sin_r)
    inside = ce > cos_r
    # ground normal where the ray lands (unit sphere scaled so the Earth's centre is 1 away)
    b = ce
    hdisc = np.maximum(b * b - (1 - sin_r * sin_r), 0)
    t = b - np.sqrt(hdisc)
    gn = nrm(d * t[:, None] - ed[None, :])
    lit = np.clip(gn @ sun, 0, 1)
    earth = np.asarray(p["earth_color"], np.float32)[None, :] * (p["earth"] * (0.15 + 0.85 * lit))[:, None]
    limb = np.exp(-((np.arccos(ce) - math.asin(sin_r)) / math.radians(2.0)) ** 2) * p.get("limb", 0.3)
    out = np.where(inside[:, None], earth, sky) + limb[:, None] * np.asarray(p.get("limb_color", [0.35, 0.55, 1.0]), np.float32)
    out = out * vis + np.asarray(p["base"], np.float32)[None, :]
    return out.astype(np.float32)


def studio_sky(d, sun, p):
    """The soft 'studio' sky the probe sees behind the Earth (EosatStudioSky.shader): a broad warm
    key light round the Sun, a cooler fill from the other side, a faint base (all linear)."""
    cs = np.clip(d @ sun, -1, 1)
    ang = np.arccos(cs)
    key = np.exp(-(ang / math.radians(p["key_width"])) ** 2) * p["key"]
    fill = np.exp(-((math.pi - ang) / math.radians(p["fill_width"])) ** 2) * p["fill"]
    out = (np.asarray(p["base"], np.float32)[None, :] + key[:, None] * np.asarray(p["key_color"], np.float32)
           + fill[:, None] * np.asarray(p["fill_color"], np.float32))
    return out.astype(np.float32)


# ------------------------------------------------------------------ rasteriser with a G-buffer
def rasterise(tris, K, Rm, t, W, H):
    zbuf = np.full((H, W), np.inf, np.float32)
    gid = np.full((H, W), -1, np.int32)
    bary = np.zeros((H, W, 3), np.float32)
    for ti, (P, N, UV, mname) in enumerate(tris):
        Pc = P @ Rm.T + t
        if np.any(Pc[:, 2] <= 1.0):
            continue
        x = K[0, 0] * Pc[:, 0] / Pc[:, 2] + K[0, 2]
        y = K[1, 1] * Pc[:, 1] / Pc[:, 2] + K[1, 2]
        area = (x[1] - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (y[1] - y[0])
        if abs(area) < 1e-9:
            continue
        x0, x1 = max(int(math.floor(x.min())), 0), min(int(math.ceil(x.max())), W - 1)
        y0, y1 = max(int(math.floor(y.min())), 0), min(int(math.ceil(y.max())), H - 1)
        if x0 > x1 or y0 > y1:
            continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        w0 = ((x[1] - gx) * (y[2] - gy) - (x[2] - gx) * (y[1] - gy)) / area
        w1 = ((x[2] - gx) * (y[0] - gy) - (x[0] - gx) * (y[2] - gy)) / area
        w2 = 1 - w0 - w1
        inside = (w0 >= -1e-6) & (w1 >= -1e-6) & (w2 >= -1e-6)
        if not inside.any():
            continue
        iz = 1.0 / Pc[:, 2]
        izp = w0 * iz[0] + w1 * iz[1] + w2 * iz[2]
        z = 1 / izp
        sub = zbuf[y0:y1 + 1, x0:x1 + 1]
        ok = inside & (z < sub)
        if not ok.any():
            continue
        sub[ok] = z[ok]
        gid[y0:y1 + 1, x0:x1 + 1][ok] = ti
        b = np.stack([w0 * iz[0] / izp, w1 * iz[1] / izp, w2 * iz[2] / izp], -1)
        bs = bary[y0:y1 + 1, x0:x1 + 1]
        bs[ok] = b[ok]
    return gid, bary


def tangent_frame(P, UV, N):
    e1, e2 = P[1] - P[0], P[2] - P[0]
    d1, d2 = UV[1] - UV[0], UV[2] - UV[0]
    det = d1[0] * d2[1] - d2[0] * d1[1]
    if abs(det) < 1e-12:
        n = nrm(N.mean(0))
        h = np.array([1.0, 0, 0]) if abs(n[0]) < 0.9 else np.array([0, 1.0, 0])
        T = nrm(np.cross(h, n))
        return T, np.cross(n, T)
    r = 1.0 / det
    T = (e1 * d2[1] - e2 * d1[1]) * r
    B = (e2 * d1[0] - e1 * d2[0]) * r
    return nrm(T), nrm(B)


def shade(tris, gid, bary, mats, eye, sky, sun_dir, sun_int=1.5, earthshine=0.35, ambient=(0.045, 0.05, 0.06),
          bg=(0, 0, 0)):
    H, W = gid.shape
    img = np.tile(srgb_to_lin(np.array(bg, np.float32)), (H, W, 1))
    sel = gid >= 0
    ys, xs = np.nonzero(sel)
    ids = gid[sel]
    b = bary[sel]
    # per-pixel attributes
    P = np.stack([t[0] for t in tris])[ids]          # (n, 3, 3)
    N = np.stack([t[1] for t in tris])[ids]
    UV = np.stack([t[2] for t in tris])[ids]
    pos = np.einsum("ni,nij->nj", b, P)
    n_geo = nrm(np.einsum("ni,nij->nj", b, N))
    uv = np.einsum("ni,nij->nj", b, UV)
    names = np.array([t[3] for t in tris])[ids]
    V = nrm(eye[None, :] - pos)
    flip = np.sum(n_geo * V, 1) < 0
    n_geo[flip] *= -1
    L = nrm(np.asarray(sun_dir, np.float32))
    Ld = np.array([0.0, 0.0, 1.0], np.float32)            # earthshine comes up from the Earth (+Z)
    sun_col = srgb_to_lin(np.array([1.0, 0.98, 0.95])) * sun_int
    es_col = srgb_to_lin(np.array([0.55, 0.68, 0.95])) * earthshine
    amb = srgb_to_lin(np.array(ambient, np.float32))
    out = np.zeros((len(ids), 3), np.float32)
    tframes = {}
    for mname in np.unique(names):
        m = mats[mname]
        s = names == mname
        uvm = uv[s] * m.uv_scale
        alb = np.tile(m.color, (s.sum(), 1))
        if m.tex is not None:
            alb = m.tex.sample(uvm, m.wrap)[:, :3] * m.color
        metal = np.full(s.sum(), m.metallic, np.float32)
        smooth = np.full(s.sum(), m.smoothness, np.float32)
        if m.mask is not None:
            mk = m.mask.sample(uvm, m.wrap)
            metal = mk[:, 0]
            smooth = mk[:, 3] * m.smoothness
        n = n_geo[s]
        if m.normal is not None:
            tn = m.normal.sample(uvm, m.wrap)[:, :3] * 2 - 1
            tn[:, :2] *= m.bump
            tn[:, 2] = np.sqrt(np.clip(1 - tn[:, 0] ** 2 - tn[:, 1] ** 2, 0, 1))
            idx = ids[s]
            T = np.zeros((s.sum(), 3), np.float32)
            Bt = np.zeros((s.sum(), 3), np.float32)
            for ti in np.unique(idx):
                if ti not in tframes:
                    Pt, Nt, UVt, _ = tris[ti]
                    tframes[ti] = tangent_frame(Pt, UVt, Nt)
                q = idx == ti
                T[q], Bt[q] = tframes[ti]
            T = nrm(T - n * np.sum(T * n, 1, keepdims=True))
            Bt = nrm(Bt - n * np.sum(Bt * n, 1, keepdims=True))
            n = nrm(tn[:, 0:1] * T + tn[:, 1:2] * Bt + tn[:, 2:3] * n)
        v = V[s]
        one_minus_refl = 0.96 * (1 - metal)
        diffuse = alb * one_minus_refl[:, None]
        spec = 0.04 * (1 - metal)[:, None] + alb * metal[:, None]
        pr = 1 - smooth
        rough = np.maximum(pr * pr, 0.0078125)
        r2 = rough * rough
        norm_t = rough * 4 + 2
        grazing = np.clip(smooth + (1 - one_minus_refl), 0, 1)
        col = np.zeros_like(alb)
        for Ldir, lcol in ((L, sun_col), (Ld, es_col)):
            ndl = np.clip(n @ Ldir, 0, 1)
            h = nrm(v + Ldir[None, :])
            noh = np.clip(np.sum(n * h, 1), 0, 1)
            loh = np.clip(h @ Ldir, 0, 1)
            d = noh * noh * (r2 - 1) + 1.00001
            st = r2 / (d * d * np.maximum(0.1, loh * loh) * norm_t)
            col += (diffuse + spec * st[:, None]) * (ndl[:, None] * lcol[None, :])
        # indirect: flat ambient on the diffuse part, the sky in the metal
        col += diffuse * amb[None, :]
        if m.env:
            ndv = np.clip(np.sum(n * v, 1), 1e-4, 1)
            R = nrm(2 * ndv[:, None] * n - v)
            envc = sky.lookup(R, pr)
            fres = (1 - ndv) ** 4
            reduction = 1 / (r2 + 1)
            col += envc * reduction[:, None] * (spec * (1 - fres[:, None]) + grazing[:, None] * fres[:, None])
        out[s] = col
    img[ys, xs] = out
    return lin_to_srgb(img)


# the defaults of Resources/EosatReflectionSky.shader, in linear values
REFLECTION_SKY = dict(base=[0.012, 0.012, 0.015], key=0.9, key_width=50, key_color=[1.0, 0.95, 0.86], fill=0.18,
                      fill_width=70, fill_color=[0.9, 0.92, 1.0], earth=0.45, earth_color=[0.9, 0.95, 1.0], limb=0.25,
                      limb_color=[0.35, 0.55, 1.0], sun=8.0, sun_size=1.2)


# ------------------------------------------------------------------ views and scenes
SUNS = {   # direction to the Sun, body axes (nadir +Z, flight +X)
    "high": (-0.25, 0.55, -0.8),     # midday: above, a little to the side (beta angle)
    "side": (0.15, 0.95, -0.25),     # low beta, Sun off the +Y tip
    "low": (0.85, 0.35, 0.15),       # sunrise ahead: just below the horizontal, lights the camera face a little
    "ref": (-0.55, -0.45, 0.6),      # like the reference render's key light (from behind the viewer)
}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="foil.png")
    ap.add_argument("--size", default="900x590")
    ap.add_argument("--sun", default="ref", choices=sorted(SUNS))
    ap.add_argument("--empty", default="0.11,0.115,0.13", help="the probe's empty-sky colour (sRGB), with --real-sky")
    ap.add_argument("--real-sky", action="store_true", help="mirror the real sky objects instead of the studio sky")
    ap.add_argument("--set", action="append", default=[], help="material override, e.g. mli_gold.metallic=0.8")
    ap.add_argument("--texdir", default=TEX)
    ap.add_argument("--compare", default=None, help="a reference picture to put beside the render")
    a = ap.parse_args()
    model = json.load(open(pm.MODEL))
    over = {}
    for kv in a.set:
        k, v = kv.split("=")
        mn, prop = k.split(".")
        try:
            val = json.loads(v)
        except ValueError:
            val = v
        over.setdefault(mn, {})[prop] = val
    mats = {k: Material(v, a.texdir, over.get(k)) for k, v in model["materials"].items()}
    for k, v in pm.DISH_MATERIALS.items():
        mats[k] = Material(v, a.texdir, over.get(k))
    tris = pm.build(model, 0.0, 1.0, dish=True)
    tris = [(np.asarray(P, np.float32), np.asarray(N, np.float32), np.asarray(UV, np.float32), m) for P, N, UV, m in tris]
    W, H = [int(v) for v in a.size.split("x")]
    # the reference picture's view: below the camera face, the solar panels at the top
    f = W / 2 / math.tan(math.radians(17 / 2))
    K = np.array([[f, 0, W / 2], [0, f, H / 2], [0, 0, 1]])
    eye_dir = nrm(np.array([-0.58, 0.42, 0.70]))
    eye = eye_dir * 6400.0
    Rm, t = pm.look_at(eye, np.array([-60.0, 40.0, 60.0]), np.array([-1.0, 0.25, -0.35]))
    gid, bary = rasterise(tris, K, Rm, t, W, H)
    earth = Tex(os.path.join(a.texdir, "earth_day.png"), True) if os.path.exists(os.path.join(a.texdir, "earth_day.png")) else None
    sky = Sky(SUNS[a.sun], empty=[float(x) for x in a.empty.split(",")], earth_tex=earth,
              studio=None if a.real_sky else REFLECTION_SKY)
    img = shade(tris, gid, bary, mats, eye, sky, SUNS[a.sun], bg=(0.02, 0.025, 0.04))
    im = Image.fromarray((img * 255).astype(np.uint8))
    if a.compare:
        ref = Image.open(a.compare).convert("RGB")
        ref = ref.resize((int(ref.width * H / ref.height), H))
        both = Image.new("RGB", (ref.width + W, H))
        both.paste(ref, (0, 0))
        both.paste(im, (ref.width, 0))
        im = both
    im.save(a.out)
    print("wrote", a.out)


if __name__ == "__main__":
    main()
