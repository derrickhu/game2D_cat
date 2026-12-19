"""Tailored wearable patterns for the workshop. See build_atelier.py for export.

All trims, folds and appliques use the existing vertex swatches. Work in
bind space, with the front of the dress at angle zero and the back at pi.
"""

from math import cos, exp, pi, sin, sqrt
import bmesh
from build_wave2_dresses import V, VF, VT, r2
from atelier_citrus import bands, leaf

CUTS = {"rolled", "tiered", "pleated", "tutu", "feathers"}
SIDES = (-1, 1)
CREAM = "FFF5E6"
PEARL = "FFFDF6"
GOLD = "FFBD33"


def tint(hex_rgb, k):
    """Positive blends towards a cream highlight. Negative adds shade."""
    return "".join(
        f"{round(int(c, 16) * (1 - abs(k)) + max(0, k) * v):02X}"
        for c, v in zip((hex_rgb[i : i + 2] for i in (0, 2, 4)), (255, 245, 225))
    )


def cuff(look):
    if look.top in ("sailor", "mandarin") or look.motif in ("loop", "buttons", "tassels"):
        return tint(look.cloth, 0.13), look.trim if look.top != "mandarin" else look.ribbon
    return look.trim, tint(look.ribbon, 0.22)


class Panel:
    """Position the hems and the embroidery with the very same pattern."""

    def __init__(self, look, upper=False):
        self.look = look
        self.upper = upper
        tutu = look.skirt == "tutu"
        self.double = look.skirt in ("tiered", "tutu")
        self.gathers = 12 if look.skirt == "pleated" else (13 if tutu else 10)
        self.edge = (0.394 if tutu else 0.374) if upper else (0.265 if tutu else 0.246)
        self.radius = (0.35 if tutu else 0.321) if upper else (0.375 if tutu else 0.355)
        self.n = self.gathers * (
            12 if look.hem == "check" else 8 if look.hem == "-" or look.skirt == "tutu" else 10
        )
        self.color = look.trim if tutu and not upper else look.cloth
        self.surface = look.surface

    def at(self, a, z, off=0):
        length = 0.549 - self.edge
        t = max(0, min(1, (0.549 - z) / length))
        f = 0.17 if self.upper else (0.68 if self.look.skirt == "pleated" else 0.33)
        flare = f * t + (1 - f) * sin(t * pi / 2) ** 0.89
        phase = self.gathers * a + 0.18 * sin(3 * a) * sin(pi * t)
        if self.upper:
            phase += 0.38 * sin(a * 2)
        elif self.double:
            phase += 0.50 * sin(3 * a)
        ridge = cos(phase)
        fullness = 0.035 if self.look.skirt == "tutu" else 0.030
        fold = fullness * min(1, t * 6) ** 0.83 * (0.32 + 0.68 * t * (2 - t)) * (ridge - 0.235 * cos(2 * phase))
        radius = 0.15 + (self.radius - 0.15) * flare + fold + off
        if self.double and not self.upper:
            radius -= 0.058 * max(0, (z - 0.319) / 0.136) ** 2
        lift = (0.011 if self.double else 0.007) * (1 - ridge) * t * t
        if self.look.hem == "blossom":
            lift += 0.010 * (1 - cos(10 * a)) * t**3
        return V((radius * sin(a), -0.04 - 0.83 * radius * cos(a), z + lift))

    def sew(self, p):
        # Turn the lining under, then roll over to the visible skirt in one
        # continuous panel. The contrasting edge shares its seam vertices.
        e = self.edge
        lined = not self.upper and self.look.skirt not in ("pleated", "tutu") and self.look.hem != "blossom"
        layers = [
            (0.022, -0.043),
            (-0.012, -0.021),
            (-0.017, -0.012),
            (-0.014, 0.001),
            (-0.004, 0.006),
            (0.005, 0.005),
            (0.01, -0.002),
            (0.015, 0),
        ]
        if not lined:
            layers = [
                (0.024, -0.046),
                (0.003, -0.026),
                (-0.010, -0.013),
                (-0.006, -0.003),
                (0.001, 0.002),
                (0.010, 0.003),
                (0.019, 0),
            ]
        heights = [e + h for h, _ in layers]
        offsets = [d for _, d in layers]
        last = 0.452 if self.double and not self.upper else 0.549
        steps = 7 if self.upper or last < 0.5 else 10
        if self.look.hem == "check":
            steps = 16
        if self.look.hem == "stripes":
            heights.extend([0.273, 0.29, 0.307, 0.324])
            offsets.extend([0] * 4)
        low = heights[-1]
        heights.extend(low + (last - low) * (i / steps) for i in range(1, steps + 1))
        offsets.extend([0] * steps)
        rows = []
        for i, (z, d) in enumerate(zip(heights, offsets)):
            line = []
            for j in range(self.n):
                a = 2 * pi * j / self.n
                v = self.at(a, z, d)
                if lined and i < 6:
                    v.z -= 0.006 * (1 + cos(20 * a)) * (1 - min(1, abs(i - 2) / 4))
                line.append(v)
            rows.append(line)
        accents = {}
        if lined:
            for i in range(5):
                accents[i] = p.patch(CREAM, "felt")
            accents[5] = p.patch(tint(self.color, 0.4), "cotton")
        elif self.look.hem == "stripes":
            accents[7] = accents[9] = p.patch("95BF37", "cotton")
        elif self.look.skirt == "tutu":
            accents[3] = p.patch(tint(self.color, 0.44), "satin")
            accents[4] = p.patch(tint(self.color, 0.18), "satin")
        if self.look.hem == "check":
            palette = [p.patch(v, "felt", "panel") for v in ("965528", "BC783D", "E7A661")]
            for i in range(6, len(rows) - 1):
                accents[i] = lambda j, h=(i - 6) // 2: palette[(h % 2) + ((j + 2) // 4 % 2)]
        # The return is inside the skirt. Connect it straight to the lip,
        # retaining all outer loops and the exact trim positions.
        del rows[1]
        accents = {i - 1: patch for i, patch in accents.items() if i > 0}
        bands(p, rows, p.patch(self.color, self.surface, "panel"), accents)


def waistband(p, color):
    rings = []
    for z, r in (
        (0.526, 0.152),
        (0.524, 0.177),
        (0.529, 0.182),
        (0.54, 0.182),
        (0.554, 0.174),
        (0.561, 0.166),
        (0.562, 0.150),
    ):
        rings.append([(r * sin(i * pi / 16), -0.042 - 0.845 * r * cos(i * pi / 16), z) for i in range(32)])
    bands(
        p, rings, p.patch(color, "felt"), {1: p.patch(tint(color, -0.08)), 4: p.patch(tint(color, 0.14), "satin")}
    )


def collar(p):
    look = p.look
    marine = look.top == "sailor"
    sport = look.top == "polo"
    # The seam divides into two rounded lobes, two angular lapels for the sailor.
    rows = []
    for t, rise in (
        (0.64, -0.018),
        (0.998, -0.006),
        (1, 0.002),
        (0.959, 0.008),
        (0.85, 0.012),
        (0.80, 0.013),
        (0.48, 0.014),
        (0, 0.002),
    ):
        row = []
        for j in range(60):
            a = (j - 30) * pi / 30
            v = abs(a)
            front = exp(-((v / 0.65) ** 2))
            lobe = exp(-(((v - 0.52) / (0.45 if sport else 0.615)) ** 2))
            split = exp(-((v / 0.155) ** 2))
            edge = 0.765 - 0.067 * lobe - 0.021 * sin(a) ** 2 + 0.006 * split
            if marine:
                edge = 0.749 - 0.102 * max(0, 1 - v / 1.28) - 0.088 * max(0, (v - 1.78) / 1.36) ** 0.55
            y = (0.07 + 0.02 * front) * (1 - t) + (0.135 + 0.022 * lobe + 0.018 * front) * t
            x = 0.068 + (0.112 if marine else 0.084) * t
            z = (0.803 - 0.028 * front) * (1 - t) + edge * t
            row.append((x * sin(a), -0.042 - y * cos(a), z + rise))
        rows.append(row)
    base = p.patch("FFF6E6" if marine else look.trim, "cotton")
    thread = p.patch(tint(look.cloth, 0.66))
    piping = p.patch(tint(look.cloth, 0.25) if marine else tint(look.trim, -0.07))
    bands(
        p,
        rows,
        base,
        {1: p.patch("EBC7AA"), 4: piping if marine else lambda j: thread if j % 2 == 0 else base},
    )


def bow(p, z, scale, color, tails=True, panel=None, rear=False):
    """Two pinched loops and a separate wrap. Only the loose ends sway."""
    waist = panel is not None
    start = len(p.bm.verts)
    if tails:
        for side in SIDES:
            rows = []
            for j in range(6):
                t = j / 5
                row = []
                for k in range(10):
                    a = k * pi / 5
                    u = cos(a)
                    width = (0.019 + 0.026 * t) if waist else (0.017 + 0.013 * t)
                    x = side * (0.013 + 0.048 * t + 0.007 * t * t) + width * u
                    y = 0.011 * sin(a) - 0.009 - 0.012 * sin(pi * t) ** 2 - 0.006 * t
                    h = -(0.133 if waist else 0.123) * t + t**5 * (0.007 * (1 - abs(u)) + 0.012 * side * u)
                    row.append((x, y, h))
                rows.append(row)
            # Close the ribbon end along its cut rather than leaving a hollow tube.
            rows.append([(x, -0.013, h - 0.002) for x, y, h in row])
            r2._add_revolved_tube(p.bm, rows[::-1], p.patch(color, "satin", "sash" if waist else "tail"), VF)
    end = len(p.bm.verts)
    loops = len(p.bm.faces)
    for s in SIDES:
        rows = []
        for t, h, d in (
            (0, 0.018, 0.013),
            (0.2, 0.025, 0.019),
            (0.5, 0.046, 0.028),
            (0.72, 0.056, 0.034),
            (0.86, 0.053, 0.031),
            (0.964, 0.038, 0.022),
            (1, 0.022, 0.012),
            (1, 0.002, 0.002),
        ):
            row = []
            for j in range(10):
                a = j * pi / 5
                pinch = (1 - t) * 0.009 * cos(4 * a)
                row.append((s * 0.126 * t, s * d * cos(a) + pinch - 0.014 * sin(pi * t), 0.017 * t + h * sin(a)))
            rows.append(row)
        r2._add_revolved_tube(p.bm, rows, p.patch(color, "cotton"), VF)
    # A folded fabric knot, with two thin rims.
    rows = []
    for t, h in (
        (-1, 0.65),
        (-1, 0.95),
        (-0.83, 1),
        (-0.66, 0.97),
        (0, 1.06),
        (0.66, 0.97),
        (0.83, 1),
        (1, 0.95),
        (1, 0.65),
    ):
        rows.append(
            [
                (0.028 * t, -0.018 + 0.034 * h * cos(j * pi / 5), 0.005 + 0.037 * h * sin(j * pi / 5))
                for j in range(10)
            ]
        )
    piping = p.patch(tint(color, 0.12), "satin")
    bands(p, rows, p.patch(color, "felt"), {1: piping, 6: piping})
    if waist:
        p.pin_to_waist(loops)
    p.bm.verts.ensure_lookup_table()
    for i, v in enumerate(list(p.bm.verts)[start:], start):
        x, y, h = v.co * scale
        h += z
        if waist:
            if i < end:
                a = (pi if rear else 0) + x / (0.184 + (0.55 - h) * 0.77)
                v.co = panel.at(a, h, 0.012 - y)
                v.co.y += (1 if rear else -1) * 0.008
            else:
                depth = max(0.206 - 1.1 * x * x, -panel.at(0, h).y + 0.005)
                v.co = (-x if rear else x, depth - 0.08 - y if rear else -depth + y, h)
        else:
            v.co = (x, -0.189 + y + 1.65 * x * x + 0.09 * (h - z), h)


def placket(p):
    look = p.look
    sport = look.top == "polo"
    y0 = 0.177
    base = tint(look.cloth, -0.02)
    line = tint(look.cloth, 0.29)
    if sport:
        rows = []
        for z, width in ((0.576, 0.028), (0.583, 0.037), (0.701, 0.037), (0.733, 0.03)):
            rows.append(
                [
                    (width * cos(j * pi / 6), -y0 + 0.09 * (z - 0.58) + 0.009 * sin(j * pi / 6), z)
                    for j in range(12)
                ]
            )
        r2._add_revolved_tube(p.bm, rows, p.patch(base, "cotton"), VF)
    else:
        for s in SIDES:
            p.cord(
                [
                    (s * (0.037 - 0.025 * t * t), -y0 + 0.105 * (0.14 * t), 0.559 + 0.136 * t)
                    for t in (0, 0.24, 0.53, 0.76, 0.91, 1)
                ],
                0.005,
                line,
                "cotton",
                6,
            )
    for z in (0.617, 0.678) if sport else (0.593, 0.642):
        y = -y0 + 0.1 * (z - 0.593) - (0.009 if sport else 0)
        p.oval((0, y, z), (0.022, 0.009, 0.022), tint(look.cloth, -0.16), surface="felt", n=10)
        p.oval((0, y - 0.006, z), (0.019, 0.014, 0.019), PEARL if sport else line, surface="satin", n=12)
        if look.motif == "buttons":
            for s in SIDES:
                p.bead((s * 0.005, y - 0.019, z), 0.0037, "B15719", "cotton", 6)


def sprinkle(p, panel, a, z, r, color):
    # Flat embroidered spots follow the normal of each fluted panel. The
    # edge is sewn in, with a little loft at the centre to catch the light.
    rows = []
    radius = (panel.at(a, z) - V((0, -0.04, z))).length
    # Compensate for the local stretch of the pleat at the edge.
    arc = (panel.at(a + 0.018, z) - panel.at(a - 0.018, z)).length / 0.036
    rise = (panel.at(a, z + 0.005) - panel.at(a, z - 0.005)).length / 0.01
    for ratio, lift in ((1, 0.0004), (0.88, 0.0046), (0, 0.0056)):
        ring = []
        for i in range(9):
            q = 2 * pi * i / 9
            ring.append(
                panel.at(
                    a + cos(q) * r * ratio / max(radius, arc) * 0.95,
                    z + sin(q) * r * ratio / max(1, rise) * 0.97,
                    lift,
                )
            )
        rows.append(ring)
    r2._add_revolved_tube(p.bm, rows, p.patch(color, "cotton"), VF)
    # A fan closes each spot without a pinhole or a stack of subpixel quads.
    p.bm.verts.ensure_lookup_table()
    hub = [p.bm.verts[i] for i in range(len(p.bm.verts) - len(rows[-1]), len(p.bm.verts))]
    bmesh.ops.pointmerge(p.bm, verts=hub, merge_co=panel.at(a, z, 0.0056))


def dots(p, panel):
    look = p.look
    berries = look.hem == "berries"
    small = look.id == "fruit_mango"
    color = {
        "fruit_mango": "FFCF55",
        "starfish_dress": "FFE484",
        "candy_grape": "BA64E7",
        "fruit_melon": "FF6879",
        "fruit_plum": "B36ACD",
        "candy_blueberry": "518BFF",
    }.get(look.id, PEARL)
    if panel.upper:
        heights = (0.404, 0.455, 0.494)
    elif panel.double:
        heights = (0.284, 0.337)
    else:
        heights = (0.285, 0.347, 0.406, 0.461, 0.505)
    for row, z in enumerate(heights):
        for i in range(10):
            a = 2 * pi * (i + (0.19 if row % 2 else -0.073)) / 10
            if berries and (min(i, 10 - i) < 2 or i in (4, 6)) and z < 0.414:
                continue
            r = 0.013 if berries else 0.016 if small else 0.018
            sprinkle(p, panel, a, z, r * (1 - 0.18 * row / len(heights)), color)
    if look.id in ("fruit_mango", "starfish_dress") and not panel.upper:
        for s in SIDES:
            for x, z in ((0.098, 0.604), (0.110, 0.66), (0.058, 0.568)):
                y = -0.045 - 0.122 * sqrt(1 - (x / 0.15) ** 2)
                p.oval((s * x, y, z), (0.011, 0.008, 0.012), color, n=8)


def strawberry(p, panel, index):
    start = len(p.bm.verts)
    z0 = 0.332 if index == 0 else 0.344
    rows = []
    for h, w in (
        (-0.054, 0.002),
        (-0.047, 0.017),
        (-0.028, 0.036),
        (0.004, 0.05),
        (0.023, 0.046),
        (0.033, 0.032),
        (0.036, 0.003),
    ):
        rows.append([(w * cos(a * pi / 7), -0.009 + 0.57 * w * sin(a * pi / 7), z0 + h) for a in range(14)])
    r2._add_revolved_tube(p.bm, rows, p.patch("EA153A", "felt"), VF)
    for i, h in enumerate((-0.034, -0.012, 0.01)):
        for dx in (0,) if i == 0 else (-0.017, 0.017) if i == 1 else (-0.03, 0, 0.03):
            depth = 0.009 + 0.57 * sqrt(max(0, (0.031 if i == 0 else 0.044 if i == 1 else 0.049) ** 2 - dx * dx))
            p.oval((dx, -depth, z0 + h), (0.0048, 0.0048, 0.007), "FFE19A", tilt=dx * 5, n=7)
    for j in (-2, -1, 0, 1, 2):
        leaf(p, (0, -0.026, z0 + 0.039), pi - 0.79 * j, 0.033 if j else 0.027, "7FB231" if j % 2 else "589D38")
    p.cord(
        [(0, -0.017, z0 + 0.032), (0.002, -0.017, z0 + 0.054), (0.013, -0.016, z0 + 0.063)],
        0.006,
        "599836",
        "felt",
        5,
    )
    p.bm.verts.ensure_lookup_table()
    for v in list(p.bm.verts)[start:]:
        x, y, z = v.co
        v.co = panel.at(2 * pi * index / 10 + x / 0.336, z, 0.002 - y)


def shirt(bm, p, sleeve):
    look = p.look
    bare = look.top in ("tank", "sweetheart")
    r2.build_bodice_mesh(
        p.bm,
        sleeveless=bare,
        ns=30,
        vcol=VT if look.top == "bib" else VF,
        uv_rect=p.patch("EDC1B5", "cotton") if look.top == "sweetheart" else r2.UV_BODICE,
    )
    if not bare:
        for s in SIDES:
            sleeve(bm, p, s)
    if look.top == "bib":
        pinafore(p)
    elif look.top == "mandarin":
        mandarin(p)
    elif look.top == "sweetheart":
        sweetheart(p)
    elif look.top == "pearl":
        angel(p)
    else:
        collar(p)
        if look.motif in ("loop", "placket", "buttons"):
            placket(p)
        if look.motif != "placket":
            loops = look.motif in ("loop", "buttons", "tassels")
            z = 0.694 if loops else (0.663 if look.top == "sailor" else 0.683)
            bow(p, z, 0.64 if loops else 0.695, look.ribbon, look.motif != "loop")
        if look.id == "candy_berry":
            # A small sugar blossom on the knot distinguishes the two berry patterns.
            p.flower((0, -0.227, 0.687), 0.014, PEARL, center=GOLD)
        if look.motif == "tassels":
            for s in SIDES:
                for j in (0, 1):
                    x = s * (0.018 + 0.038 * j)
                    z = 0.61 - 0.029 * j
                    p.cord([(s * 0.013, -0.184, 0.675), (x, -0.185, z)], 0.0036, "FFA336", "satin", 5)
                    p.oval((x, -0.187, z), (0.01, 0.011, 0.017), "FFB345", surface="satin", n=8)


def make(bm, p, sleeve):
    look = p.look
    shirt(bm, p, sleeve)
    base = Panel(look)
    top = Panel(look, True) if base.double else base
    if look.skirt == "feathers":
        feathers(p)
    else:
        for panel in [base, top] if base.double else [base]:
            panel.sew(p)
            if look.hem in ("berries", "confetti"):
                dots(p, panel)
            if look.hem == "wave":
                wave = [panel.at(j*pi/72, .31+.016*cos(j*pi/6), .001) for j in range(145)]
                p.cord(wave, .014, CREAM, "cotton", 6)
            if look.hem == "scallops":
                shell_stitch(p, panel)
        if look.hem == "berries":
            for i in (0, -1, 1, -4, 4):
                strawberry(p, base, i)
        if look.hem == "quilt":
            quilting(p, base)
        if look.hem == "blossom":
            blossom(p, base)
    belt = look.ribbon
    if look.id in ("coral_pearl", "sea_coral", "fruit_melon", "festival_hydrangea", "cream_collar", "sea_peach"):
        belt = tint(look.cloth, -0.03)
    if look.id == "fruit_plum":
        belt = look.cloth
    if look.id == "mint_latte":
        belt = "37AD89"
    waistband(p, belt)
    if look.motif == "waist":
        bow(p, 0.55, 1.12, look.ribbon, panel=top)
    elif look.motif != "wings":
        bow(p, 0.542, 0.68 if look.top == "polo" else 0.84, belt, panel=top, rear=True)


def straps(p, color, low):
    for s in SIDES:
        centers = [
            V((x * s, y, z))
            for x, y, z in (
                (0.082, -0.165 if low < 0.65 else -0.11, low),
                (0.089, -0.134, 0.725),
                (0.101, -0.112, 0.761),
                (0.105, -0.08, 0.775),
                (0.109, -0.046, 0.782),
                (0.098, 0.008, 0.778),
                (0.091, 0.042, 0.74),
                (0.081, 0.062, 0.69),
                (0.077, 0.064, low),
            )
        ]
        if low < 0.65:
            # Stitch the back end into the waistband, between the lining and shell.
            centers.append(V((s*.061,.09,.54)) if low != .641 else V((s*.061,.072,.533)))
        rows = []
        for i, c in enumerate(centers):
            tangent = (centers[min(i + 1, len(centers) - 1)] - centers[max(0, i - 1)]).normalized()
            width = tangent.cross(V((0, c.y + 0.04, 0.62 * (c.z - 0.669)))).normalized()
            normal = tangent.cross(width)
            rows.append(
                [c + 0.024 * cos(j * pi / 5) * width + 0.01 * sin(j * pi / 5) * normal for j in range(10)]
            )
        r2._add_revolved_tube(p.bm, rows, p.patch(color, "felt"), VF)
        if low < 0.65:
            for i in (1, 3, 5, 7):
                u = (centers[i + 1] - centers[i]).normalized()
                cross = u.cross(V((0, centers[i].y + 0.04, 0.62 * (centers[i].z - 0.669)))).normalized()
                center = centers[i] - u.cross(cross) * 0.009
                p.cord(
                    [center - cross * 0.020, center, center + cross * 0.020],
                    0.004,
                    tint(color, -0.21),
                    "cotton",
                    5,
                )


def sweetheart(p):
    # A scalloped border, with two shaped cups meeting in a centre notch.
    rows = []
    for z, rx, ry in (
        (0.54, 0.163, 0.135),
        (0.615, 0.156, 0.131),
        (0.667, 0.152, 0.128),
        (0.712, 0.147, 0.124),
        (0.723, 0.147, 0.128),
        (0.732, 0.146, 0.126),
        (0.734, 0.134, 0.113),
    ):
        row = []
        for i in range(64):
            a = i * pi / 32
            front = max(0, cos(a))
            scallop = front * (0.021 * sin(a * 3) ** 2 - 0.033 * exp(-((front * sin(a) * 6) ** 2))) - 0.055 * (
                1 - front
            )
            row.append((rx * sin(a), -0.044 - ry * cos(a), z + scallop * min(1, (z - 0.54) / 0.16)))
        rows.append(row)
    edge = p.patch(p.look.trim, "felt")
    bands(p, rows, p.patch(p.look.cloth, "felt"), {3: edge, 4: edge, 5: edge})
    straps(p, p.look.trim, 0.681)


def pinafore(p):
    # Separate cream blouse, straps and a curved checked bib.
    look = p.look
    straps(p, look.cloth, 0.605)
    rings = []
    for j in range(7):
        z = 0.542 + 0.016 * j
        rings.append(
            [(0.16 * sin(a * 0.058), -0.05 - (0.135 - 0.001 * j) * cos(a * 0.058), z) for a in range(-12, 13)]
        )
    r2._add_revolved_tube(p.bm, rings, p.patch(look.cloth, "felt"), VF, closed_u=False)
    uv = p.bm.loops.layers.uv.active
    p.bm.faces.ensure_lookup_table()
    for j in range(6):
        for i in range(24):
            shade = ("965528", "BC783D", "E7A661")[(j // 2) % 2 + ((i + 2) // 4) % 2]
            face = p.bm.faces[len(p.bm.faces) - 144 + j * 24 + i]
            for loop in face.loops:
                loop[uv].uv.x = p.patch(shade, "felt")[0] + 0.125
    for side in SIDES:
        p.bead((side * 0.082, -0.172, 0.627), 0.021, GOLD, n=12)
        p.oval((side * 0.08, -0.188, 0.628), (0.013, 0.005, 0.013), "FFDD67", surface="satin")
    bow(p, 0.701, 0.47, look.ribbon)


def angel(p):
    # Pearls rest on a narrow bias binding instead of intersecting the neck.
    pts = []
    for j in range(41):
        a = (j - 20) * pi / 20
        pts.append((0.109 * sin(a), -0.043 - 0.113 * cos(a), 0.79 - 0.043 * max(0, cos(a))))
    p.cord(pts, 0.01, CREAM, "cotton", 7)
    for j in range(-5, 6):
        a = j * 0.28
        p.oval(
            (0.113 * sin(a), -0.043 - 0.12 * cos(a), 0.786 - 0.046 * cos(a)),
            (0.017, 0.017, 0.018),
            PEARL,
            surface="satin",
            n=10,
        )
    first = len(p.bm.faces)
    for s in SIDES:
        for i, (dx, z, length, tilt) in enumerate(
            ((0.098, 0.611, 0.102, 0.46), (0.083, 0.568, 0.087, 0.06), (0.063, 0.535, 0.068, -0.32))
        ):
            p.oval(
                (s * dx, -0.183 + 0.043 * (dx / 0.16) ** 2 - 0.01 * i, z),
                (length, 0.026, 0.037),
                PEARL,
                -s * tilt,
                "felt",
                n=16,
                yaw=s * 0.36,
            )
    p.oval((0, -0.207, 0.571), (0.033, 0.03, 0.041), "FFF1D4", surface="satin", n=14)
    p.bead((0, -0.234, 0.574), 0.014, "FFDA8A", "satin")
    p.pin_to_waist(first)


def feathers(p):
    # Rounded overlapping scallops in three offset tiers. A cream rolled edge
    # follows the full outer contour, including both sides and the back.
    for tier, (count, edge, radius, top) in enumerate(
        ((10, 0.233, 0.364, 0.43), (9, 0.311, 0.331, 0.496), (8, 0.407, 0.265, 0.555))
    ):
        rings = []
        for t, off in (
            (0.17, -0.056),
            (0.02, -0.032),
            (-0.025, -0.013),
            (-0.008, -0.003),
            (0.023, 0.003),
            (0.097, 0.005),
            (0.126, 0.006),
            (0.18, 0.006),
            (0.29, 0.005),
            (0.48, 0),
            (0.7, -0.004),
            (0.87, -0.009),
            (1, -0.014),
        ):
            row = []
            for j in range(count * 16):
                a = j * 2 * pi / (count * 16)
                phase = count * a + (tier % 2) * pi
                valley = (1 - cos(phase)) * 0.5
                arch = 1 - sqrt(max(0.001, 1 - valley**1.5))
                z = edge + (top - edge) * t + (0.060 * arch + 0.012 * valley) * (1 - t) ** 2
                r = radius + off - (radius - (0.162 if tier == 2 else 0.198)) * max(0, t) ** 1.58
                r += (0.025 - 0.037 * valley - 0.012 * arch) * (1 - max(0, t) ** 1.8)
                row.append((r * sin(a), -0.04 - 0.83 * r * cos(a), z))
            rings.append(row)
        rim = p.patch("FFFAEE", "felt")
        bands(
            p,
            rings,
            p.patch(("F4D9B6", "F9E4C5", "FFEDD0")[tier], "felt", "panel"),
            {3: rim, 4: rim, 5: p.patch("FFECC9", "satin")},
        )


def mandarin(p):
    edge = p.patch("FFF0CF", "felt")
    rows = []
    for z, rx in ((0.749, 0.108), (0.765, 0.098), (0.791, 0.091), (0.812, 0.085), (0.822, 0.081), (0.814, 0.064)):
        rows.append(
            [
                (
                    rx * sin(j * pi / 20),
                    -0.044 - 0.92 * rx * cos(j * pi / 20),
                    z - 0.018 * max(0, cos(j * pi / 20)),
                )
                for j in range(40)
            ]
        )
    bands(p, rows, p.patch(p.look.cloth, "felt"), {3: edge, 4: edge})

    def point(x, z, off=0):
        y = -0.043 - (0.126 - 0.11 * (z - 0.55)) * sqrt(max(0.02, 1 - (x / 0.15) ** 2))
        return V((x, y - off, z))

    p.cord(
        [point(-0.108 + 0.222 * t, 0.777 - 0.204 * t**0.67, 0.006) for t in (j / 16 for j in range(17))],
        0.005,
        "C61265",
        "felt",
        6,
    )
    for i in range(3):
        z = 0.721 - 0.051 * i
        x = 0.018 + 0.029 * i
        for s in SIDES:
            p.oval(
                point(x + s * 0.02, z + s * 0.004, 0.022),
                (0.021, 0.01, 0.01),
                GOLD,
                tilt=-0.21,
                surface="satin",
                n=10,
            )
        p.bead(point(x, z, 0.028), 0.013, "FFE280")
    p.flower(point(-0.071, 0.602, 0.012), 0.029, "FFE6D3", leaves=True)


def blossom(p, panel):
    for offset in (0, pi):
        p.cord(
            [
                panel.at(offset + a, 0.326 + 0.04 * (sin(a * 4) ** 2), 0.008)
                for a in ((j - 20) * 0.055 for j in range(41))
            ],
            0.004,
            "F4B038",
            "cotton",
            5,
        )
        for j in range(-2, 3):
            start = len(p.bm.verts)
            a = j * 0.46
            z = 0.335 + 0.04 * (sin(a * 4) ** 2)
            p.flower((0, -0.012, z), 0.038 if j % 2 else 0.027, "FFDCCA" if j % 2 else "FFF1E8", leaves=True)
            p.bm.verts.ensure_lookup_table()
            for v in list(p.bm.verts)[start:]:
                x, y, h = v.co
                v.co = panel.at(a + offset + x / 0.315, h, 0.006 - y)


def shell_stitch(p, panel):
    for i in range(panel.gathers):
        samples = []
        for j in range(16):
            d = j / 15
            a = (i + 0.79 * (d - 0.5)) * 2 * pi / panel.gathers
            z = panel.edge + 0.039 - 0.012 * abs(sin(3 * pi * d)) + 0.013 * (d * 2 - 1) ** 2
            samples.append(panel.at(a, z, 0.005))
        p.cord(samples, 0.0038, "FFC35A", "satin", 4)


def quilting(p, panel):
    # Each diamond corner sits on the same pattern as the crossed seams.
    for i in range(14):
        for s in SIDES:
            path = []
            for j in range(22):
                t = j / 21
                path.append(panel.at((i + s * 1.75 * t) * pi / 7, 0.273 + 0.254 * t, 0.0025))
            p.cord(path, 0.00225, "FF948C", "cotton", 4)
        for k in (0, 1, 2):
            pt = panel.at((i + 0.5 * k) * pi / 7, 0.273 + 0.254 * k / 3.5, 0.006)
            p.bead(pt, 0.0068, "FFF0D4", "satin", 6)
