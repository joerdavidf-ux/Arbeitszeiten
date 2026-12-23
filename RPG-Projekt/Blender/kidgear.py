"""Kind-Ausstattung nach dem Referenzbild (normales Stammeskind, KEINE Ausruestung):
aermellose zerfranste Tunika, heller Fellkragen, Stoffschaerpe mit Enden, Bein- und Armwickel mit Fellstulpen,
dunkle Haare mit Zoepfen. Barfuss. Baut auf den Werkzeugen aus spakona.py auf."""
import math, random
import bpy, bmesh, mathutils
from mathutils import Vector
from spakona import gmat, plain, env, skin, new_obj, ring_surface, fur_on, card

def limb_wrap(c, name, b0, b1, t0, t1, margin, mat, bone, seg=16, rings=8, flare=0.0):
    """Wickel um ein Glied: Strahlen von der Knochenachse nach aussen auf Koerper+Kleidung."""
    p0, p1 = c.bone(b0), c.bone(b1)
    ax = (p1 - p0); L = ax.length; axn = ax.normalized()
    ref = Vector((0, 0, 1)) if abs(axn.z) < 0.9 else Vector((0, 1, 0))
    u = axn.cross(ref).normalized(); v = axn.cross(u).normalized()
    bm = bmesh.new(); uv = bm.loops.layers.uv.new(); grid = []
    for r in range(rings + 1):
        t = t0 + (t1 - t0) * r / rings
        ctr = p0 + ax * t; row = []
        for j in range(seg + 1):
            a = j / seg * math.tau
            d = u * math.cos(a) + v * math.sin(a)
            # von innen nach aussen: aeusserste Schicht (Haut, dann Hose) desselben Glieds finden
            R, start = 0.035, 0.0
            for _ in range(4):
                hit = c.bvh_all.ray_cast(ctr + d * (start + 0.001), d, 0.07 if start > 0 else 0.12)
                if hit[0] is None:
                    break
                start = (hit[0] - ctr).length; R = start
            R = R + margin + flare * (r / rings)
            row.append(bm.verts.new(ctr + d * R))
        grid.append(row)
    for r in range(rings):
        for j in range(seg):
            f = bm.faces.new((grid[r][j], grid[r][j + 1], grid[r + 1][j + 1], grid[r + 1][j]))
            for lp, (uu, vv) in zip(f.loops, ((j, r), (j + 1, r), (j + 1, r + 1), (j, r + 1))):
                lp[uv].uv = (uu / seg * 2, vv / rings * L * (t1 - t0) * 9)
    bm.normal_update()
    coords = [[v.co.copy() for v in row] for row in grid]
    o = new_obj(name, bm, [mat])
    skin(c, o, no_arms=False, stiff=(bone, 0.85))
    return o, coords

def fur_cuff(c, name, grid_row, ctr, mats, sc, seed, count=90, L=(0.04, 0.07), bone=None):
    rnd = random.Random(seed)
    bm = bmesh.new(); uv = bm.loops.layers.uv.new()
    pts = list(grid_row)
    for i in range(count):
        j = rnd.randrange(len(pts) - 1)
        p = pts[j].lerp(pts[j + 1], rnd.random())
        n = (p - ctr); n.z = 0
        n = n.normalized() if n.length > 1e-5 else Vector((0, -1, 0))
        down = Vector((0, 0, -1)); side = n.cross(down)
        f = card(bm, uv, p + Vector((0, 0, 0.02 * sc)), down, side, n, rnd.uniform(0.025, 0.04) * sc, rnd.uniform(*L) * sc, 0.5, rnd.random() < 0.5)
        f.material_index = 0 if rnd.random() < 0.7 else 1
    o = new_obj(name, bm, mats)
    skin(c, o, no_arms=False, stiff=(bone, 0.85) if bone else None)
    return o

def build_kid(c, sc, female):
    random.seed(9)
    tunic = gmat("kid_tunic", "tunic_hide", (1, 1, 1), 0.95, clip=True)
    wraps = gmat("kid_wraps", "wraps", (1, 1, 1), 0.9)
    sash = gmat("kid_sash", "sash", (1, 1, 1), 0.9)
    fl = gmat("kid_fur_light", "fur_light", (1, 1, 1), 0.95, clip=True)
    fw = gmat("kid_fur_wolf", "fur_wolf", (1, 1, 1), 0.95, clip=True)
    fur_base = gmat("kid_fur_base", "fur_light", (0.45, 0.4, 0.33), 0.95)
    parts = []
    waist = c.bone("spine_01").z + 0.02 * sc
    knee = c.bone("calf_l").z
    thigh = c.bone("thigh_l").z
    chest = c.bone("spine_03").z
    neckb = c.bone("neck_01").z

    # 1) Tunika: vom Hals bis zur Oberschenkelmitte, unten zerrissen (Alpha), seitlich leicht ausgestellt
    t_top = neckb - 0.025 * sc
    t_bot = thigh - (thigh - knee) * 0.55
    tun, trads, tangs = ring_surface(c, "kid_tunic", t_top, t_bot, 16, 40, 0.008 * sc, 0.05 * sc, 0.04 * sc, tunic, 3, 1, v_full=True, monotone=False)
    hip_stiff = lambda p: ("pelvis", 0.1 + 0.55 * max(0.0, min(1.0, (waist - p.z) / max(0.01, waist - knee)))) if p.z < waist else ("spine_02", 0.2)
    skin(c, tun, no_arms=True, stiff=hip_stiff); parts.append(tun)
    # Vorderer Lappen (Fellschuerze, haengt ueber der Tunika)
    apron, _, _ = ring_surface(c, "kid_apron", waist - 0.01 * sc, t_bot - 0.03 * sc, 8, 10, 0.03 * sc, 0.07 * sc, 0.02 * sc, tunic, 1, 1,
                               gap=(math.pi / 2, math.pi - 0.45), v_full=True)
    skin(c, apron, no_arms=True, stiff=("pelvis", 0.6)); parts.append(apron)

    # 2) Fellkragen ueber Schultern (aufgeblasene Koerperoberflaeche, Oberarm-Ansatz) -> wirkt wie aermellos mit Fellschulter
    me = c.base.data
    bm = bmesh.new(); uv = bm.loops.layers.uv.new(); vmap = {}
    for poly in me.polygons:
        vs = poly.vertices
        if any(i in c.helper for i in vs):
            continue
        ok = True
        for i in vs:
            w = c.weights[i]; dom = max(w, key=w.get) if w else ""
            p = c.co[i]
            if not (dom.startswith("spine_03") or dom.startswith("clavicle") or dom.startswith("upperarm")):
                ok = False; break
            if p.z > neckb + 0.005 * sc or p.z < neckb - 0.045 * sc:
                ok = False; break
            if p.y < c.cy and p.z < chest + 0.06 * sc and abs(p.x - c.cx) < 0.09 * sc:
                ok = False; break   # Brust frei, Fell liegt auf den Schultern
            if dom.startswith("upperarm"):
                sh = c.bone("upperarm_l" if p.x > c.cx else "upperarm_r"); el = c.bone("lowerarm_l" if p.x > c.cx else "lowerarm_r")
                if (p - sh).length > (el - sh).length * 0.12:
                    ok = False; break
        if not ok:
            continue
        nv = []
        for i in vs:
            if i not in vmap:
                vmap[i] = bm.verts.new(c.co[i])
            nv.append(vmap[i])
        try:
            f = bm.faces.new(nv)
        except ValueError:
            continue
        for lp in f.loops:
            p = lp.vert.co; lp[uv].uv = (math.atan2(p.y - c.cy, p.x - c.cx) / math.tau * 3, p.z * 3)
    bm.normal_update()
    for v in bm.verts:
        v.co += v.normal * 0.012 * sc
    bm.free()   # kein Fellkragen beim Kind (Vorgabe: schlicht)

    # 3) Stoffschaerpe um die Taille, mehrfach gewickelt + zwei haengende Enden vorne
    for k, (zz, m) in enumerate(((waist + 0.015 * sc, 0.045), (waist - 0.035 * sc, 0.05))):
        bm = bmesh.new(); uv = bm.loops.layers.uv.new(); rows = []
        for dz in (0.028 * sc, -0.028 * sc):
            row = []
            for j in range(41):
                a = j / 40 * math.tau
                R = env(c, zz + dz, a, m * sc) + 0.004 * sc * math.sin(a * 5 + k)
                row.append(bm.verts.new((c.cx + R * math.cos(a), c.cy + R * math.sin(a), zz + dz)))
            rows.append(row)
        for j in range(40):
            f = bm.faces.new((rows[0][j], rows[0][j + 1], rows[1][j + 1], rows[1][j]))
            for lp, (uu, vv) in zip(f.loops, ((j / 40 * 4, 1), ((j + 1) / 40 * 4, 1), ((j + 1) / 40 * 4, 0), (j / 40 * 4, 0))):
                lp[uv].uv = (uu, vv)
        o = new_obj("kid_sash%d" % k, bm, [sash]); skin(c, o, no_arms=True, stiff=("pelvis", 0.5)); parts.append(o)
    bm = bmesh.new(); uv = bm.loops.layers.uv.new()
    for dx, ln, w in ((-0.035, 0.24, 0.045), (0.0, 0.3, 0.04)):
        a = -math.pi / 2 + dx * 6
        vs = []
        for s in range(7):
            zz = waist - 0.04 * sc - ln * sc * s / 6
            R = max(env(c, zz, a, 0.06 * sc), env(c, waist, a, 0.05 * sc))
            x = c.cx + R * math.cos(a) + dx * sc; y = c.cy + R * math.sin(a)
            vs.append((bm.verts.new((x - w / 2 * sc, y, zz)), bm.verts.new((x + w / 2 * sc, y, zz))))
        for s in range(6):
            f = bm.faces.new((vs[s][0], vs[s][1], vs[s + 1][1], vs[s + 1][0]))
            for lp, (uu, vv) in zip(f.loops, ((0, s / 6 * 3), (1, s / 6 * 3), (1, (s + 1) / 6 * 3), (0, (s + 1) / 6 * 3))):
                lp[uv].uv = (uu, vv)
    o = new_obj("kid_sash_ends", bm, [sash]); skin(c, o, no_arms=True, stiff=("pelvis", 0.6)); parts.append(o)

    # 4) Beinwickel (Wade) mit Fellstulpe oben, Armwickel (Unterarm)
    for s in ("l", "r"):
        w, grid = limb_wrap(c, "kid_legwrap_" + s, "calf_" + s, "foot_" + s, 0.04, 0.93, 0.01 * sc, wraps, "calf_" + s)
        parts.append(w)
        top = grid[0]; ctr = sum(top, Vector()) / len(top)
        parts.append(fur_cuff(c, "kid_legcuff_" + s, top, ctr, [fl, fw], sc, 50 + ord(s), 50, (0.025, 0.04), "calf_" + s))
        aw, _ = limb_wrap(c, "kid_armwrap_" + s, "lowerarm_" + s, "hand_" + s, 0.3, 0.98, 0.007 * sc, wraps, "lowerarm_" + s)
        parts.append(aw)

    return parts
