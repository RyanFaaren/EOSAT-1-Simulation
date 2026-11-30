#!/usr/bin/env python3
"""
dish_model.py - the folding dish antenna, built the same way as Scripts/Unity/DishAntenna.cs,
for previews without Unity (preview_model.py draws it on EOS SAT-1).

The dish's own axes: +Y is the boresight (the dish opens towards +Y), the centre strip runs
along Z, the two wings are on +X and -X and fold up over the strip on hinges along its edges.
Sizes are fractions of the diameter D, except the pedestal (metres). Keep the numbers here in
step with DishAntenna.cs and make_dish_texture.py.
"""
import math

import numpy as np

# ---- shape, as fractions of the diameter (same names as DishAntenna.cs)
STRIP = 1.0 / 3.0          # centre strip width
GAP = 0.004                # seam between strip and wing
THICK = 0.009              # panel thickness
RIB_DEPTH = 0.03           # rib depth at the middle of a rib
RIB_WIDTH = 0.016
STRIP_RIB_X = STRIP / 2 - 0.03     # ribs along the strip, near its edges
WING_RIB_X = 0.35                  # one rib along the middle of each wing
CROSS_RIB_Z = 0.225                # two ribs across the dish
BOOM_R = (0.02, 0.016, 0.012)      # telescoping feed boom, three tubes
BOOM_OVERLAP = 0.02
PLATE_R, PLATE_T = 0.05, 0.012     # splash plate (the feed) at the focus
CONE_H, CONE_R = 0.03, 0.035
HUB_R, HUB_H = 0.08, 0.05
AXLE_R, ARM_T, ARM_D = 0.018, 0.022, 0.07

WING_OPEN_END = 0.7        # the wings open over fraction 0 .. 0.7
BOOM_START = 0.55          # the boom slides out over 0.55 .. 1


def smooth01(x):
    x = min(max(x, 0.0), 1.0)
    return x * x * (3 - 2 * x)


def wing_angle(frac, folded_deg):
    """Degrees the wings are folded up for an opening fraction (0 = stowed, 1 = open)."""
    return folded_deg * (1.0 - smooth01(frac / WING_OPEN_END))


def boom_extension(frac):
    return smooth01((frac - BOOM_START) / (1.0 - BOOM_START))


class DishGeom:
    def __init__(self, D, focal_ratio=0.38, pedestal=0.11, base=0.14, folded_deg=85.0):
        self.D = D
        self.R = D / 2
        self.F = focal_ratio * D
        self.P = pedestal
        self.base = base
        self.folded = folded_deg
        self.c2 = STRIP * D / 2              # half strip width = seam line
        self.a = self.c2 - GAP * D / 2       # strip edge
        self.b = self.c2 + GAP * D / 2       # wing inner edge
        self.T = THICK * D

    # paraboloid
    def y(self, x, z):
        return (x * x + z * z) / (4 * self.F)

    def normal(self, x, z):
        n = np.array([-x / (2 * self.F), 1.0, -z / (2 * self.F)])
        return n / np.linalg.norm(n)

    def zmax(self, x):
        return math.sqrt(max(0.0, self.R * self.R - x * x))

    # fold: every slice (constant z) turns about its own point on the seam
    def fold(self, p, n, slice_z, side, deg):
        if deg == 0:
            return p, n
        t = math.radians(deg)
        c, s = math.cos(t), math.sin(t)
        px = side * self.c2
        pivot = np.array([px, self.y(px, slice_z), slice_z])
        d = p - pivot
        q = pivot + np.array([d[0] * c - side * d[1] * s, side * d[0] * s + d[1] * c, d[2]])
        m = np.array([n[0] * c - side * n[1] * s, side * n[0] * s + n[1] * c, n[2]])
        return q, m


class Builder:
    """Triangles with per-vertex normal, uv and slice z; each triangle checked against a reference normal."""

    def __init__(self):
        self.tris = []          # (P[3], N[3], UV[3], SZ[3], material)

    def tri(self, P, N, UV, SZ, mat, ref):
        P = [np.asarray(p, float) for p in P]
        cr = np.cross(P[1] - P[0], P[2] - P[0])
        if np.linalg.norm(cr) < 1e-12:
            return
        if np.dot(cr, ref) < 0:
            P = [P[0], P[2], P[1]]
            N = [N[0], N[2], N[1]]
            UV = [UV[0], UV[2], UV[1]]
            SZ = [SZ[0], SZ[2], SZ[1]]
        self.tris.append((P, [np.asarray(n, float) for n in N], [np.asarray(u, float) for u in UV], list(SZ), mat))

    def quad(self, P, N, UV, SZ, mat, ref):
        self.tri([P[0], P[1], P[2]], [N[0], N[1], N[2]], [UV[0], UV[1], UV[2]], [SZ[0], SZ[1], SZ[2]], mat, ref)
        self.tri([P[0], P[2], P[3]], [N[0], N[2], N[3]], [UV[0], UV[2], UV[3]], [SZ[0], SZ[2], SZ[3]], mat, ref)


def section(g, kind, side, B, nx=None, nz=28):
    """kind 'strip' or 'wing'. Front (reflector), back, edges, ribs."""
    D, R = g.D, g.R
    if kind == "strip":
        nx = nx or 8
        xs = [-g.a + 2 * g.a * i / nx for i in range(nx + 1)]
    else:
        nx = nx or 14
        phi0 = math.acos(g.b / R)
        xs = [side * R * math.cos(phi0 * (1 - i / nx)) for i in range(nx + 1)]
    grid = []        # grid[i][j] = (front p, n, uv, z)
    for i, x in enumerate(xs):
        zm = g.zmax(x)
        col = []
        for j in range(nz + 1):
            z = (-1 + 2 * j / nz) * zm
            p = np.array([x, g.y(x, z), z])
            col.append((p, g.normal(x, z), np.array([0.5 + x / D, 0.5 + z / D]), z))
        grid.append(col)
    centre = np.mean([c[0] for col in grid for c in col], axis=0)
    # front and back
    for i in range(nx):
        for j in range(nz):
            cells = [grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]]
            nref = sum(c[1] for c in cells)
            B.quad([c[0] for c in cells], [c[1] for c in cells], [c[2] for c in cells], [c[3] for c in cells], "dish_front", nref)
            B.quad([c[0] - g.T * c[1] for c in cells], [-c[1] for c in cells], [c[2] for c in cells], [c[3] for c in cells],
                   "panel_back", -nref)
    # edges: walk the grid's boundary
    loop = [(i, 0) for i in range(nx + 1)] + [(nx, j) for j in range(1, nz + 1)] + \
           [(i, nz) for i in range(nx - 1, -1, -1)] + [(0, j) for j in range(nz - 1, -1, -1)]
    for k in range(len(loop) - 1):
        c0, c1 = grid[loop[k][0]][loop[k][1]], grid[loop[k + 1][0]][loop[k + 1][1]]
        e = c1[0] - c0[0]
        if np.linalg.norm(e) < 1e-9:
            continue
        nm = c0[1] + c1[1]
        out = np.cross(e, nm)
        out /= np.linalg.norm(out)
        if np.dot(out, (c0[0] + c1[0]) / 2 - centre) < 0:
            out = -out
        P = [c0[0], c1[0], c1[0] - g.T * c1[1], c0[0] - g.T * c0[1]]
        B.quad(P, [out] * 4, [c0[2], c1[2], c1[2], c0[2]], [c0[3], c1[3], c1[3], c0[3]], "panel_back", out)
    # ribs
    m = 0.02 * D
    if kind == "strip":
        for sx in (-1, 1):
            x = sx * STRIP_RIB_X * D
            zr = g.zmax(x) - m
            rib(g, B, [(x, -zr + 2 * zr * k / 24) for k in range(25)])
        for sz in (-1, 1):
            z = sz * CROSS_RIB_Z * D
            rib(g, B, [(-g.a + m + (2 * g.a - 2 * m) * k / 8, z) for k in range(9)])
    else:
        x = side * WING_RIB_X * D
        zr = g.zmax(x) - m
        rib(g, B, [(x, -zr + 2 * zr * k / 20) for k in range(21)])
        for sz in (-1, 1):
            z = sz * CROSS_RIB_Z * D
            x0, x1 = g.b + m, math.sqrt(R * R - z * z) - m
            rib(g, B, [(side * (x0 + (x1 - x0) * k / 10), z) for k in range(11)])


def rib(g, B, pts):
    """A rectangular rib under the back surface, following the surface along pts [(x, z)]."""
    D = g.D
    w, n_ = RIB_WIDTH * D / 2, len(pts)
    Q, N, T, Z = [], [], [], []
    for (x, z) in pts:
        nn = g.normal(x, z)
        Q.append(np.array([x, g.y(x, z), z]) - g.T * nn)
        N.append(nn)
        Z.append(z)
    for k in range(n_):
        a = Q[max(k - 1, 0)]
        b = Q[min(k + 1, n_ - 1)]
        t = b - a
        T.append(t / np.linalg.norm(t))
    S = [np.cross(N[k], T[k]) / np.linalg.norm(np.cross(N[k], T[k])) for k in range(n_)]
    dep = [RIB_DEPTH * D * (0.45 + 0.55 * math.sin(math.pi * k / (n_ - 1))) for k in range(n_)]
    c1 = [Q[k] + S[k] * w for k in range(n_)]
    c2 = [Q[k] - S[k] * w for k in range(n_)]
    c3 = [c2[k] - N[k] * dep[k] for k in range(n_)]
    c4 = [c1[k] - N[k] * dep[k] for k in range(n_)]
    uv = np.zeros(2)
    for k in range(n_ - 1):
        zz = [Z[k], Z[k + 1], Z[k + 1], Z[k]]
        B.quad([c1[k], c1[k + 1], c4[k + 1], c4[k]], [S[k], S[k + 1], S[k + 1], S[k]], [uv] * 4, zz, "bronze", S[k])
        B.quad([c4[k], c4[k + 1], c3[k + 1], c3[k]], [-N[k], -N[k + 1], -N[k + 1], -N[k]], [uv] * 4, zz, "bronze", -N[k])
        B.quad([c3[k], c3[k + 1], c2[k + 1], c2[k]], [-S[k], -S[k + 1], -S[k + 1], -S[k]], [uv] * 4, zz, "bronze", -S[k])
    for k, sgn in ((0, -1), (n_ - 1, 1)):
        B.quad([c1[k], c2[k], c3[k], c4[k]], [T[k] * sgn] * 4, [uv] * 4, [Z[k]] * 4, "bronze", T[k] * sgn)


def box(B, centre, size, mat, rot=np.eye(3)):
    c = np.asarray(centre, float)
    h = np.asarray(size, float) / 2
    for ax in range(3):
        for sg in (-1, 1):
            n = np.zeros(3)
            n[ax] = sg
            u = np.zeros(3)
            v = np.zeros(3)
            u[(ax + 1) % 3] = 1
            v[(ax + 2) % 3] = 1
            f = c + rot @ (n * h)
            du = rot @ (u * h)
            dv = rot @ (v * h)
            P = [f - du - dv, f + du - dv, f + du + dv, f - du + dv]
            nn = rot @ n
            B.quad(P, [nn] * 4, [np.zeros(2)] * 4, [0.0] * 4, mat, nn)


def cylinder(B, start, end, r, mat, seg=20, caps=True):
    a = np.asarray(start, float)
    b = np.asarray(end, float)
    ax = b - a
    L = np.linalg.norm(ax)
    if L < 1e-9:
        return
    ax /= L
    h = np.array([1.0, 0, 0]) if abs(ax[0]) < 0.9 else np.array([0, 1.0, 0])
    e1 = np.cross(ax, h)
    e1 /= np.linalg.norm(e1)
    e2 = np.cross(ax, e1)
    for k in range(seg):
        t0, t1 = 2 * math.pi * k / seg, 2 * math.pi * (k + 1) / seg
        d0 = e1 * math.cos(t0) + e2 * math.sin(t0)
        d1 = e1 * math.cos(t1) + e2 * math.sin(t1)
        B.quad([a + r * d0, a + r * d1, b + r * d1, b + r * d0], [d0, d1, d1, d0], [np.zeros(2)] * 4, [0.0] * 4, mat, d0 + d1)
        if caps:
            B.tri([b, b + r * d0, b + r * d1], [ax] * 3, [np.zeros(2)] * 3, [0.0] * 3, mat, ax)
            B.tri([a, a + r * d1, a + r * d0], [-ax] * 3, [np.zeros(2)] * 3, [0.0] * 3, mat, -ax)


def cone(B, start, end, r0, r1, mat, seg=24):
    a = np.asarray(start, float)
    b = np.asarray(end, float)
    ax = (b - a) / np.linalg.norm(b - a)
    h = np.array([1.0, 0, 0]) if abs(ax[0]) < 0.9 else np.array([0, 1.0, 0])
    e1 = np.cross(ax, h)
    e1 /= np.linalg.norm(e1)
    e2 = np.cross(ax, e1)
    for k in range(seg):
        t0, t1 = 2 * math.pi * k / seg, 2 * math.pi * (k + 1) / seg
        d0 = e1 * math.cos(t0) + e2 * math.sin(t0)
        d1 = e1 * math.cos(t1) + e2 * math.sin(t1)
        B.quad([a + r0 * d0, a + r0 * d1, b + r1 * d1, b + r1 * d0], [d0, d1, d1, d0], [np.zeros(2)] * 4, [0.0] * 4, mat, d0 + d1)


def build(g, f_main=1.0, f_jam=None, wobble=0.0):
    """All the dish's triangles in its own axes (metres) for opening fractions; f_jam drives the -X wing."""
    if f_jam is None:
        f_jam = f_main
    D = g.D
    strip, wp, wm = Builder(), Builder(), Builder()
    section(g, "strip", 0, strip)
    section(g, "wing", 1, wp)
    section(g, "wing", -1, wm)
    out = list(strip.tris)
    for B, side, frac, wob in ((wp, 1, f_main, 0.0), (wm, -1, f_jam, wobble)):
        deg = wing_angle(frac, g.folded) + wob
        for P, N, UV, SZ, mat in B.tris:
            Pn, Nn = [], []
            for p, n, sz in zip(P, N, SZ):
                q, m = g.fold(p, n, sz, side, deg)
                Pn.append(q)
                Nn.append(m)
            out.append((Pn, Nn, UV, SZ, mat))
    # static parts: hinge knuckles, feed, gimbal
    S = Builder()
    seam = math.sqrt(g.R ** 2 - g.c2 ** 2)
    kr, kl = 0.012 * D, 0.06 * D
    for sx in (-1, 1):
        for zf in (-0.6, 0.0, 0.6):
            z = zf * seam
            x = sx * g.c2
            n = g.normal(x, z)
            cpos = np.array([x, g.y(x, z), z]) - (g.T + kr) * n
            tang = np.array([0.0, z / (2 * g.F), 1.0])
            tang /= np.linalg.norm(tang)
            cylinder(S, cpos - tang * kl / 2, cpos + tang * kl / 2, kr, "dark", 12)
    e = boom_extension(f_main)
    L = (g.F - PLATE_T * D - CONE_H * D + 2 * BOOM_OVERLAP * D) / 3
    step = L - BOOM_OVERLAP * D
    for k, r in enumerate(BOOM_R):
        y0 = e * k * step
        cylinder(S, (0, y0, 0), (0, y0 + L, 0), r * D, "bronze", 16)
    top = e * 2 * step + L
    cone(S, (0, top, 0), (0, top + CONE_H * D, 0), BOOM_R[2] * D, CONE_R * D, "white")
    cylinder(S, (0, top + CONE_H * D, 0), (0, top + CONE_H * D + PLATE_T * D, 0), PLATE_R * D, "white", 24)
    # gimbal: base on the mounting face, turntable, yoke arms, axle, hub under the dish
    avail = g.P - g.T - HUB_H * D
    base_h, tt_h = 0.42 * avail, 0.15 * avail
    y_face = -g.P
    box(S, (0, y_face + base_h / 2, 0), (g.base, base_h, g.base), "gimbal")
    tt_r = min(0.13 * D, 0.45 * g.base)
    cylinder(S, (0, y_face + base_h, 0), (0, y_face + base_h + tt_h, 0), tt_r, "gimbal", 24)
    y_axle = -g.T - HUB_H * D / 2
    arm_x = HUB_R * D + 0.008 * D + ARM_T * D / 2
    y_arm0 = y_face + base_h + tt_h
    y_arm1 = y_axle + ARM_D * D / 2
    for sx in (-1, 1):
        box(S, (sx * arm_x, (y_arm0 + y_arm1) / 2, 0), (ARM_T * D, y_arm1 - y_arm0, ARM_D * D), "gimbal")
    cylinder(S, (-arm_x - ARM_T * D / 2, y_axle, 0), (arm_x + ARM_T * D / 2, y_axle, 0), AXLE_R * D, "dark", 16)
    cylinder(S, (0, -g.T - HUB_H * D, 0), (0, -g.T, 0), HUB_R * D, "gimbal", 28)
    out += S.tris
    return out


def jam_point(g, f_jam, wobble=0.0):
    """Centre of the -X wing (the one that sticks), for the red glow."""
    x = -(g.b + g.R) / 2
    p = np.array([x, g.y(x, 0.0), 0.0])
    q, _ = g.fold(p, g.normal(x, 0.0), 0.0, -1, wing_angle(f_jam, g.folded) + wobble)
    return q
