"""Pattern for the first shirt dress. Run build_atelier.py -- lemon_print in Blender.

The lining, fruit, buttons and leaves use the same joint space as the panels
underneath. All colours and fabric selections are baked into one skinned mesh.
"""

from math import cos, exp, pi, sin

from build_wave2_dresses import V, VF, r2

GOLD = "F6A823"
PEARL = "FFFCF2"
LEAF = "7AB62A"
DARK_LEAF = "42983B"
SIDES = (-1, 1)


def bands(p, rings, cloth, accents):
    """Switch swatches at a sewn seam without overlapping two layers of fabric."""
    bm = p.bm
    start = len(bm.faces)
    r2._add_revolved_tube(bm, rings, cloth, VF)
    uv = bm.loops.layers.uv.active
    bm.faces.ensure_lookup_table()
    for row, island in accents.items():
        for j in range(len(rings[0])):
            # Short individual stitches can share the same continuous panel.
            swatch = island(j) if callable(island) else island
            for loop in bm.faces[start + row * len(rings[0]) + j].loops:
                loop[uv].uv.x = swatch[0] + 0.125


def shirt(bm, p):
    r2.build_bodice_mesh(bm, sleeveless=False, ns=20, vcol=VF)
    # Rounded turn-down collar with a narrow rolled honey-coloured edge.
    angles = [-pi + j * pi / 40 for j in range(80)]
    collar = []
    for t, lift in (
        (0.6, -0.019),
        (0.96, -0.012),
        (1, -0.006),
        (1, 0.001),
        (0.963, 0.006),
        (0.846, 0.012),
        (0.801, 0.014),
        (0.48, 0.017),
        (0, 0.001),
    ):
        ring = []
        for a in angles:
            v = abs(a)
            front = exp(-((v / 0.65) ** 2))
            tip = exp(-(((v - 0.56) / 0.53) ** 2))
            split = exp(-((a / 0.16) ** 2))
            y = (0.067 + 0.021 * front) * (1 - t) + (0.134 + 0.025 * tip) * t
            x = 0.067 + 0.097 * t
            z = (0.805 - 0.025 * front) * (1 - t)
            z += (0.767 - 0.067 * tip - 0.023 * sin(a) ** 2 + 0.013 * split) * t
            ring.append((x * sin(a), -0.042 - y * cos(a), z + lift))
        collar.append(ring)
    linen, thread = p.patch(p.look.trim, p.look.surface), p.patch("F4BC69", "cotton")
    bands(
        p,
        collar,
        linen,
        {
            2: p.patch("FABC46", "satin"),
            3: p.patch("FFD97D", "satin"),
            5: lambda j: thread if (j if j < 40 else 79 - j) % 2 == 0 else linen,
        },
    )

    placket = []
    for z, depth, width in (
        (0.542, 0.173, 0.023),
        (0.570, 0.171, 0.030),
        (0.638, 0.166, 0.030),
        (0.70, 0.157, 0.030),
        (0.745, 0.149, 0.029),
        (0.76, 0.135, 0.018),
    ):
        placket.append(
            [
                (width * x, -depth + dy, z)
                for x, dy in (
                    (0, 0.012),
                    (-0.96, 0.009),
                    (-1, 0.003),
                    (-0.95, -0.001),
                    (-0.76, -0.003),
                    (0, -0.005),
                    (0.76, -0.003),
                    (0.95, -0.001),
                    (1, 0.003),
                    (0.96, 0.009),
                )
            ]
        )
    r2._add_revolved_tube(p.bm, placket, p.patch("FFF5C6", p.look.surface), VF)
    for z, y in ((0.683, -0.166), (0.615, -0.173)):
        button(p, z, y)


def button(p, z, y):
    # Pearl shanks point along the slope below the sash, not straight out of it.
    slope = 0.73 if z < 0.55 else 0.08
    start = len(p.bm.verts)
    r = 0.021 if z < 0.55 else 0.023
    p.oval((0, 0, 0), (r, 0.010, r), "F9BE57", surface="metal", n=12)
    p.oval((0, -0.007, 0), (r - 0.003, 0.016, r - 0.003), PEARL, surface=p.look.surface, n=12)
    p.bm.verts.ensure_lookup_table()
    for v in list(p.bm.verts)[start:]:
        dx, dy, dz = v.co
        v.co = (dx, y + dy * cos(slope) + dz * sin(slope), z - dy * sin(slope) + dz * cos(slope))


def panel(a, z):
    # A full bell cut. The centred front pleat and its two neighbours carry
    # the fruit, so the applique moves with the crest rather than bridging it.
    t = min(1, max(0, (0.552 - z) / 0.302))
    fullness = 0.255 * t + 0.745 * sin(0.5 * pi * t) ** 0.87
    phase = 10 * a + 0.25 * sin(3 * a) * sin(pi * t)
    strength = min(1, t * 6) * (0.32 + 0.68 * t * (2 - t))
    flute = 0.030 * strength * (cos(phase) - 0.215 * cos(2 * phase))
    radius = 0.148 + 0.223 * fullness + flute
    lift = 0.011 * (1 - cos(phase)) * t**2 + 0.002 * sin(3 * a) * t
    return radius, lift


def bell(p):
    def ring(z, offset=0, scallop=False):
        line = []
        for i in range(120):
            a = i * pi / 60
            r, lift = panel(a, z)
            if scallop:
                lift += 0.006 * (1 - cos(24 * a))
                offset_r = 0.004 * cos(24 * a)
            else:
                offset_r = 0
            r += offset + offset_r
            line.append((r * sin(a), -0.04 - 0.83 * r * cos(a), z + lift))
        return line

    # A little cream broderie peeks out under the rolled hem.
    under = [
        ring(z, off, True)
        for z, off in (
            (0.26, -0.053),
            (0.214, -0.026),
            (0.210, -0.016),
            (0.216, -0.009),
            (0.230, -0.004),
            (0.244, -0.006),
            (0.254, -0.016),
            (0.285, -0.038),
        )
    ]
    r2._add_revolved_tube(
        p.bm, under, p.patch(PEARL, "eyelet"), VF, ring_vs=[0, 0.05, 0.12, 0.23, 0.60, 0.92, 0.98, 1]
    )
    rows = [ring(0.270, -0.036), ring(0.247, -0.022), ring(0.243, -0.010), ring(0.247, -0.002)]
    rows += [
        ring(z)
        for z in (
            0.252,
            0.259,
            0.265,
            0.271,
            0.285,
            0.305,
            0.330,
            0.36,
            0.39,
            0.417,
            0.44,
            0.467,
            0.493,
            0.510,
            0.522,
            0.536,
            0.55,
        )
    ]
    bands(
        p,
        rows,
        p.patch(p.look.cloth, p.look.surface, "panel"),
        {3: p.patch("F9A92B", "satin"), 4: p.patch("FFCE41", "satin"), 6: p.patch("FFCD53", "cotton")},
    )


def sash(p):
    # The skirt expands quickly at the waist. Flare the band to fit over it.
    belt = []
    for z, r in (
        (0.532, 0.149),
        (0.521, 0.181),
        (0.521, 0.192),
        (0.527, 0.191),
        (0.537, 0.181),
        (0.548, 0.172),
        (0.563, 0.167),
        (0.570, 0.163),
        (0.571, 0.155),
        (0.556, 0.147),
    ):
        belt.append([(r * sin(i * pi / 26), -0.041 - 0.844 * r * cos(i * pi / 26), z) for i in range(52)])
    bands(
        p,
        belt,
        p.patch(p.look.ribbon, "satin"),
        {2: p.patch("FFE49B", "silk"), 6: p.patch("FFE49B", "silk")},
    )
    for z in (0.487, 0.438):
        r = panel(0, z)[0]
        button(p, z, -0.042 - 0.83 * r)


def leaf(p, root, direction, length, color):
    """Fold the two halves about a lighter embroidered central vein."""
    start = V(root)
    axis = V((sin(direction), 0, cos(direction)))
    across = V((axis.z, 0, -axis.x))
    rows, vein = [], []
    for j in range(7):
        t = j / 6
        width = 0.30 * length * max(0.02, sin(pi * t) ** 0.80)
        c = start + axis * length * t + V((0, -0.008 * sin(pi * t), 0))
        rows.append(
            [
                c
                + across * width * cos(a * pi / 4)
                + V((0, width * (0.30 * sin(a * pi / 4) - 0.18 * abs(cos(a * pi / 4))), 0))
                for a in range(8)
            ]
        )
        vein.append(c - V((0, 0.30 * width, 0)))
    r2._add_revolved_tube(p.bm, rows, p.patch(color, "cotton"), VF)
    p.cord(vein[:-1], lambda t: 0.00275 * (1 - 0.65 * t), "BAE249", "cotton", 4)


def fruit(p, z, tilt, size, right):
    # Unequal, slightly pointed ends distinguish the relief from buttons.
    axis = V((sin(tilt), 0, cos(tilt)))
    across = V((axis.z, 0, -axis.x))
    center = V((0, -0.004, z))
    rows = []
    for h, width in (
        (-1.18, 0.01),
        (-1.15, 0.116),
        (-1.05, 0.18),
        (-0.97, 0.22),
        (-0.86, 0.46),
        (-0.65, 0.69),
        (-0.36, 0.86),
        (0, 0.90),
        (0.36, 0.85),
        (0.65, 0.68),
        (0.86, 0.44),
        (0.96, 0.25),
        (1.04, 0.12),
        (1.06, 0.01),
    ):
        c = center + size * h * axis
        rows.append(
            [
                c + size * width * (across * cos(i * pi / 7) + V((0, 0.52 * sin(i * pi / 7), 0)))
                for i in range(14)
            ]
        )
    r2._add_revolved_tube(p.bm, rows, p.patch("FFD41F", p.look.surface), VF)
    tip = center + axis * size
    joint = tip + V((-0.006 * right, -0.003, 0.010))
    p.cord([tip - axis * 0.008, tip, joint], 0.0045, "6B9427", "cotton", 6)
    if z < 0.35:
        leaf(p, joint, -1.63, 0.076, LEAF)
        leaf(p, joint, 1.23, 0.072, DARK_LEAF)
    else:
        leaf(p, joint, right * 1.11, 0.081, LEAF)
        leaf(p, joint, -right * 0.78, 0.079, DARK_LEAF)
    # Tiny warm flecks on the upper peel catch the window light.
    dot = center + axis * 0.015 - across * 0.019 + V((0, -size * 0.402, 0))
    p.oval(dot, (0.0056, 0.004, 0.011), "FFF2A1", 0.56, surface="satin", n=8)
    p.bead(dot + V((0.012, 0.001, 0.010)), 0.0038, "FFF395", "cotton", n=7)


def lay_on_skirt(p, angle, start):
    """Wrap an embroidered spray around the flare, following the folded surface."""
    p.bm.verts.ensure_lookup_table()
    for v in list(p.bm.verts)[start:]:
        x, y, z = v.co
        a = angle + x / 0.35
        r, lift = panel(a, z)
        # The thicker felt relief softens the ridges just under each motif.
        left, right = panel(a - 0.068, z)[0], panel(a + 0.068, z)[0]
        r = 0.55 * r + 0.225 * (left + right) + 0.004 - y
        v.co = (sin(a) * r, -0.04 - 0.83 * cos(a) * r, z + 0.45 * lift)


def embroidery(p):
    for i in (-4, -1, 0, 1, 4):
        start = len(p.bm.verts)
        if i == 0:
            fruit(p, 0.334, 0.36, 0.052, -1)
        else:
            s = 1 if i > 0 else -1
            fruit(p, 0.36, -s * 0.55, 0.059, s)
            leaf(p, (-s * 0.066, -0.003, 0.354), -s * 2.53, 0.067, LEAF)
            leaf(p, (s * 0.025, -0.006, 0.407), s * 1.74, 0.074, DARK_LEAF)
            p.flower((-s * 0.047, -0.021, 0.427), 0.032, PEARL, center=GOLD)
        lay_on_skirt(p, i * pi / 5, start)
    for s in SIDES:
        for a, z, r in ((1.23, 0.339, 0.036), (1.86, 0.384, 0.042)):
            start = len(p.bm.verts)
            leaf(p, (0, -0.006, z), s * 0.5, 0.071, LEAF)
            leaf(p, (0, -0.006, z), -s * 1.17, 0.061, DARK_LEAF)
            p.flower((0, -0.016, z), r, PEARL)
            lay_on_skirt(p, s * a, start)


def ribbon(p, rear):
    # Tie both ends into the belt before shaping the silk along the flare.
    # Local width follows the waist tangent, depth points away from the dress.
    start = len(p.bm.verts)
    color = p.look.ribbon
    for s in SIDES:
        tails = []
        for j in range(8):
            t = j / 7
            line = []
            for k in range(12):
                a = k * pi / 6
                u = cos(a)
                z = -(0.132 if rear else 0.116) * t + t**6 * (0.018 * (1 - abs(u)) - 0.009 * s * u)
                x = s * (0.014 + 0.062 * t) + (0.021 + 0.022 * t) * u
                line.append((x, 0.010 * sin(a) - 0.015 * t - 0.012 * sin(pi * t) ** 2, z))
            tails.append(line)
        r2._add_revolved_tube(p.bm, tails[::-1], p.patch(color, "satin", "sash"), VF)
    split = len(p.bm.verts)
    loop_start = len(p.bm.faces)
    for s in SIDES:
        rows = []
        for t, height, depth in (
            (0, 0.014, 0.010),
            (0.18, 0.024, 0.018),
            (0.5, 0.049, 0.029),
            (0.77, 0.058, 0.031),
            (0.9, 0.055, 0.028),
            (0.97, 0.046, 0.023),
            (1, 0.026, 0.015),
            (1, 0.003, 0.002),
        ):
            row = []
            for j in range(12):
                a = j * pi / 6
                crease = (1 - t) * 0.015 * cos(4 * a)
                row.append(
                    (
                        s * 0.142 * t,
                        depth * cos(a) * s + crease - 0.018 * sin(t * pi),
                        0.017 * t + height * sin(a),
                    )
                )
            rows.append(row)
        r2._add_revolved_tube(p.bm, rows, p.patch(color, "satin"), VF)
    p.oval((0, -0.022, 0), (0.037, 0.030, 0.040), "FFB116", surface="satin", n=12)
    p.flower((0, -0.055, 0), 0.047 if rear else 0.043, PEARL, center=GOLD)
    # The arm swings through the side bow's height. Exclude the loops and
    # knot from proximity skinning, without constraining the tails.
    p.pin_to_waist(loop_start)
    p.bm.verts.ensure_lookup_table()
    scale = 1 if rear else 0.65
    for i, v in enumerate(list(p.bm.verts)[start:], start):
        x, y, z = v.co * scale
        z += 0.546
        inner = panel(0, z)[0]
        if i < split:
            a = (pi if rear else 0.62) + x / (0.20 + (0.545 - z) * 0.76)
            r = max(0.18, panel(a, z)[0]) + 0.010 - y
            v.co = (sin(a) * r, -0.04 - 0.83 * cos(a) * r, z)
        else:
            a = pi if rear else 0.62
            r = 0.196 - 0.98 * y - 1.05 * x * x
            r = max(r, inner + 0.002 - 0.5 * y)
            v.co = (sin(a) * r + cos(a) * x, -0.04 - 0.83 * cos(a) * r + sin(a) * x, z)


def sundress(bm, p):
    shirt(bm, p)
    bell(p)
    sash(p)
    embroidery(p)
    ribbon(p, True)
    ribbon(p, False)
