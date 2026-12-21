"""Realistische Ausstattung der Schamanin nach dem Referenzbild (Spakona / Wikinger-Seherin).
Alles wird hier selbst erzeugt (Geometrie + eigene Texturen aus make_textures.py), nichts gekauft.
Die Teile werden an die Koerperform angepasst (Strahlen auf den Koerper) und bekommen echte Skin-Gewichte
vom Koerper, damit sie sich beim Laufen mitbewegen."""
import os, math, random
import bpy, bmesh, mathutils
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

HERE = os.path.dirname(os.path.abspath(__file__))
TEXDIR = os.path.join(HERE, "gen_textures")
BARK = os.path.join(HERE, "..", "RPG", "Assets", "Resources", "Tex", "bark_d.jpg")
ARM_BONES = ("upperarm", "lowerarm", "hand", "thumb", "index", "middle", "ring", "pinky")

class Ctx:
    pass

# ---------------- Materialien ----------------
def tex_mat(name, tex_path, color=(1, 1, 1), rough=0.85, clip=False):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    im = bpy.data.images.load(tex_path, check_existing=True)
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = im
    mix = nt.nodes.new("ShaderNodeMix"); mix.data_type = "RGBA"; mix.blend_type = "MULTIPLY"
    mix.inputs[0].default_value = 1.0
    mix.inputs[7].default_value = (*color, 1.0)
    nt.links.new(t.outputs["Color"], mix.inputs[6])
    nt.links.new(mix.outputs[2], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = rough
    if clip:
        nt.links.new(t.outputs["Alpha"], b.inputs["Alpha"])
    return m

def gmat(name, tex, color=(1, 1, 1), rough=0.85, clip=False):
    return tex_mat(name, os.path.join(TEXDIR, tex + ".png"), color, rough, clip)

def plain(name, color, rough=0.6, metal=0.0):
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*color, 1); b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    return m

# ---------------- Koerperdaten ----------------
def prepare(base, rig, clothes):
    c = Ctx()
    c.base, c.rig = base, rig
    bones = {b.name for b in rig.data.bones}
    # Koerperform mit Shape Keys, aber mit gleichen Vertex-Indizes wie die Gewichte
    me = base.data
    if me.shape_keys:
        sk = base.shape_key_add(name="tmp_mix", from_mix=True)
        co = [base.matrix_world @ d.co for d in sk.data]
        base.shape_key_remove(sk)
    else:
        co = [base.matrix_world @ v.co for v in me.vertices]
    gname = {g.index: g.name for g in base.vertex_groups}
    helper = set()
    weights, is_arm = [], []
    for v in me.vertices:
        w = {}
        for g in v.groups:
            n = gname.get(g.group, "")
            if n.startswith("helper") or n.startswith("joint"):
                helper.add(v.index)
            if n in bones and g.weight > 0.001:
                w[n] = g.weight
        weights.append(w)
        dom = max(w, key=w.get) if w else ""
        is_arm.append(any(k in dom for k in ARM_BONES))
    c.co, c.weights, c.is_arm, c.helper = co, weights, is_arm, helper
    c.kd_all, c.kd_noarm = KDTree(len(co)), KDTree(len(co))
    for i, p in enumerate(co):
        if i in helper or not weights[i]:
            continue
        c.kd_all.insert(p, i)
        if not is_arm[i]:
            c.kd_noarm.insert(p, i)
    c.kd_all.balance(); c.kd_noarm.balance()
    # BVH fuer Strahlen: Koerper ohne Helfer (+ ohne Arme) und darueber die Kleidung
    def bvh(no_arms):
        bm = bmesh.new()
        vmap = {}
        for f in me.polygons:
            vs = f.vertices
            if any(i in helper for i in vs):
                continue
            if no_arms and any(is_arm[i] for i in vs):
                continue
            nv = []
            for i in vs:
                if i not in vmap:
                    vmap[i] = bm.verts.new(co[i])
                nv.append(vmap[i])
            try:
                bm.faces.new(nv)
            except ValueError:
                pass
        dg = bpy.context.evaluated_depsgraph_get()
        for o in clothes:
            em = o.evaluated_get(dg).to_mesh()
            off = len(bm.verts)
            tmp = bmesh.new(); tmp.from_mesh(em); tmp.transform(o.matrix_world)
            m2 = {}
            for v in tmp.verts:
                m2[v.index] = bm.verts.new(v.co)
            for f in tmp.faces:
                try:
                    bm.faces.new([m2[v.index] for v in f.verts])
                except ValueError:
                    pass
            tmp.free()
        bm.normal_update()
        return BVHTree.FromBMesh(bm)
    c.bvh_all, c.bvh_noarm = bvh(False), bvh(True)
    mw = rig.matrix_world
    c.bone = lambda n: mw @ rig.data.bones[n].head_local
    c.tail = lambda n: mw @ rig.data.bones[n].tail_local
    c.ground = min(p.z for i, p in enumerate(co) if i not in helper)
    c.cx = (c.bone("thigh_l").x + c.bone("thigh_r").x) / 2
    c.cy = c.bone("pelvis").y
    return c

def env(c, z, a, margin, no_arms=True, cy=None, maxr=0.9):
    """Abstand der Koerperoberflaeche von der Mittelachse in Richtung a auf Hoehe z (+ Zugabe)."""
    cy = c.cy if cy is None else cy
    o = Vector((c.cx + maxr * math.cos(a), cy + maxr * math.sin(a), z))
    d = Vector((-math.cos(a), -math.sin(a), 0))
    hit = (c.bvh_noarm if no_arms else c.bvh_all).ray_cast(o, d, maxr)
    if hit[0] is None:
        return 0.03 + margin
    return (Vector((hit[0].x - c.cx, hit[0].y - cy))).length + margin

# ---------------- Skin-Gewichte ----------------
def skin(c, obj, no_arms=False, stiff=None, k=4):
    """Uebernimmt die Gewichte der naechsten Koerperpunkte. stiff=(Knochen, Anteil) zieht Richtung eines Knochens."""
    kd = c.kd_noarm if no_arms else c.kd_all
    groups = {}
    mw = obj.matrix_world
    for v in obj.data.vertices:
        p = mw @ v.co
        acc = {}
        tot = 0.0
        for (q, i, dist) in kd.find_n(p, k):
            wgt = 1.0 / (dist + 0.01)
            tot += wgt
            for n, w in c.weights[i].items():
                acc[n] = acc.get(n, 0) + w * wgt
        acc = {n: w / tot for n, w in acc.items()}
        if stiff:
            sb, sk = stiff(p) if callable(stiff) else stiff
            acc = {n: w * (1 - sk) for n, w in acc.items()}
            acc[sb] = acc.get(sb, 0) + sk
        top = sorted(acc.items(), key=lambda t: -t[1])[:4]
        s = sum(w for _, w in top) or 1
        for n, w in top:
            if n not in groups:
                groups[n] = obj.vertex_groups.new(name=n)
            groups[n].add([v.index], w / s, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = c.rig
    obj.parent = c.rig
    return obj

def new_obj(name, bm, mats):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for m in mats:
        me.materials.append(m)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o

# ---------------- Ringflaechen (Rock, Mantel) ----------------
def ring_surface(c, name, z_top, z_bot, rings, seg, margin_top, margin_bot, flare, mat, u_rep, v_rep,
                 gap=None, no_arms=True, monotone=True, v_full=False, inner_r=None):
    """Flaeche aus Ringen von z_top nach z_bot. gap=(Winkelmitte, Halbbreite) = offen (z.B. vorne)."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new()
    angles = []
    for j in range(seg + 1):
        if gap:
            a0 = gap[0] + gap[1]; a1 = gap[0] + math.tau - gap[1]
            angles.append(a0 + (a1 - a0) * j / seg)
        else:
            angles.append(j / seg * math.tau)
    grid, prev = [], None
    pts_info = []
    for r in range(rings + 1):
        t = r / rings
        z = z_top + (z_bot - z_top) * t
        row, rad = [], []
        for j, a in enumerate(angles):
            R = env(c, z, a, margin_top + (margin_bot - margin_top) * t, no_arms) + flare * t * t
            if inner_r is not None:
                R = max(R, inner_r[r][j] + 0.012)
            if monotone and prev is not None:
                R = max(R, prev[j] * (0.97 if r < 2 else 1.0))
            rad.append(R)
            row.append(bm.verts.new((c.cx + R * math.cos(a), c.cy + R * math.sin(a), z)))
        prev = rad
        grid.append(row); pts_info.append(rad)
    for r in range(rings):
        for j in range(seg):
            f = bm.faces.new((grid[r][j], grid[r][j + 1], grid[r + 1][j + 1], grid[r + 1][j]))
            f.material_index = 0
            for lp, (uu, vv) in zip(f.loops, ((j, r), (j + 1, r), (j + 1, r + 1), (j, r + 1))):
                lp[uv].uv = (uu / seg * u_rep, (1 - vv / rings) if v_full else (1 - vv / rings) * v_rep)
    bm.normal_update()
    o = new_obj(name, bm, [mat])
    return o, pts_info, angles

# ---------------- Fellkarten ----------------
def card(bm, uv, p, down, side, n, w, L, tilt, flip):
    d = (down * math.cos(tilt) + n * math.sin(tilt)).normalized()
    s = side.normalized() * (w / 2)
    root = p + n * 0.004
    vs = [bm.verts.new(root - s), bm.verts.new(root + s), bm.verts.new(root + s + d * L), bm.verts.new(root - s + d * L)]
    f = bm.faces.new(vs)
    us = (0, 1) if not flip else (1, 0)
    for lp, (uu, vv) in zip(f.loops, ((us[0], 1), (us[1], 1), (us[1], 0), (us[0], 0))):
        lp[uv].uv = (uu, vv)
    return f

def fur_on(c, name, surf, count, wmin, wmax, lmin, lmax, tilt, mats, probs, seed, sc, no_arms, hem_only=False, outward=1.0):
    """Verteilt Fellkarten auf einer Flaeche (nach Flaecheninhalt)."""
    rnd = random.Random(seed)
    me = surf.data
    polys = list(me.polygons)
    mw = surf.matrix_world
    if hem_only:
        zmin = min((mw @ v.co).z for v in me.vertices)
        polys = [p for p in polys if (mw @ p.center).z < zmin + 0.04 * sc]
    areas = [p.area for p in polys]
    tot = sum(areas)
    bm = bmesh.new(); uv = bm.loops.layers.uv.new()
    import bisect
    cum = []
    s = 0
    for a in areas:
        s += a; cum.append(s)
    for i in range(count):
        p = polys[min(len(polys) - 1, bisect.bisect(cum, rnd.random() * tot))]
        vs = [mw @ me.vertices[k].co for k in p.vertices]
        wts = [rnd.random() for _ in vs]; sw = sum(wts)
        pos = sum((v * (w / sw) for v, w in zip(vs, wts)), Vector())
        n = (mw.to_3x3() @ p.normal).normalized()
        # Normale nach aussen (weg von der Koerperachse)
        radial = Vector((pos.x - c.cx, pos.y - c.cy, 0))
        if radial.length > 1e-4 and n.dot(radial) < 0:
            n = -n
        down = Vector((0, 0, -1)); down = (down - n * down.dot(n))
        if down.length < 1e-3:
            down = Vector((0, 0, -1))
        down.normalize()
        side = n.cross(down)
        f = card(bm, uv, pos, down, side, n * outward, rnd.uniform(wmin, wmax) * sc, rnd.uniform(lmin, lmax) * sc,
                 tilt + rnd.uniform(-0.15, 0.25), rnd.random() < 0.5)
        r = rnd.random(); k = 0
        while k < len(probs) - 1 and r > probs[k]:
            r -= probs[k]; k += 1
        f.material_index = k
    o = new_obj(name, bm, mats)
    skin(c, o, no_arms=no_arms)
    return o

# ---------------- Bauteile ----------------
def build_all(c, sc, ground):
    random.seed(5)
    wool = gmat("sp_wool", "wool_dark", (0.85, 0.82, 0.8), 0.95)
    fringe = gmat("sp_fringe", "fringe_dark", (1, 1, 1), 0.95, clip=True)
    hide_fr = gmat("sp_hide_fringe", "fringe_hide", (0.85, 0.82, 0.8), 0.9, clip=True)
    fw = gmat("sp_fur_wolf", "fur_wolf", (1, 1, 1), 0.95, clip=True)
    fd = gmat("sp_fur_dark", "fur_dark", (1, 1, 1), 0.95, clip=True)
    fwh = gmat("sp_fur_white", "fur_white", (1, 1, 1), 0.95, clip=True)
    fur_base = gmat("sp_fur_base", "fur_dark", (0.8, 0.75, 0.7), 0.95)
    leather = gmat("sp_leather", "leather_dark", (1, 1, 1), 0.7)
    leather_b = gmat("sp_leather_brown", "leather_brown", (1, 1, 1), 0.75)
    metal = plain("sp_metal", (0.55, 0.53, 0.5), 0.35, 1.0)
    parts = []

    waist = c.bone("spine_01").z + 0.02 * sc
    hip = c.bone("pelvis").z
    knee = c.bone("calf_l").z
    ankle = c.bone("foot_l").z
    chest = c.bone("spine_03").z
    neckb = c.bone("neck_01").z

    # 1) langer Wollrock bis zu den Knoecheln, mit Fransensaum
    skirt_bot = ankle + 0.06 * sc
    skirt, rads, angs = ring_surface(c, "sp_skirt", waist, skirt_bot, 18, 44, 0.008 * sc, 0.06 * sc, 0.06 * sc, wool, 5, 4)
    hip_stiff = lambda p: ("pelvis", 0.15 + 0.55 * max(0.0, min(1.0, (waist - p.z) / max(0.01, waist - ankle))))
    skin(c, skirt, no_arms=True, stiff=hip_stiff)
    parts.append(skirt)
    bm = bmesh.new(); uv = bm.loops.layers.uv.new()
    last = rads[-1]; prev = None
    for j, a in enumerate(angs):
        R = last[j] + 0.004
        top = bm.verts.new((c.cx + R * math.cos(a), c.cy + R * math.sin(a), skirt_bot + 0.03 * sc))
        bot = bm.verts.new((c.cx + (R + 0.01) * math.cos(a), c.cy + (R + 0.01) * math.sin(a), skirt_bot - 0.1 * sc))
        if prev:
            f = bm.faces.new((prev[0], top, bot, prev[1]))
            for lp, (uu, vv) in zip(f.loops, (((j - 1) / 44 * 8, 1), (j / 44 * 8, 1), (j / 44 * 8, 0), ((j - 1) / 44 * 8, 0))):
                lp[uv].uv = (uu, vv)
        prev = (top, bot)
    hem = new_obj("sp_hem", bm, [fringe]); skin(c, hem, no_arms=True, stiff=("pelvis", 0.7)); parts.append(hem)

    # 2) Ueberrock aus Fellfransen (Seiten + hinten) bis zum Knie
    over_bot = knee - 0.04 * sc
    over, orads, oangs = ring_surface(c, "sp_over", waist - 0.02 * sc, over_bot, 10, 36, 0.02 * sc, 0.075 * sc, 0.06 * sc,
                                      hide_fr, 6, 1, gap=(-math.pi / 2, 0.55), v_full=True)
    skin(c, over, no_arms=True, stiff=hip_stiff); parts.append(over)

    # 3) Guertel mit Metallringen
    bm = bmesh.new(); uv = bm.loops.layers.uv.new()
    segs = 40; rows = []
    for zz in (waist + 0.035 * sc, waist - 0.035 * sc):
        row = []
        for j in range(segs + 1):
            a = j / segs * math.tau
            R = env(c, zz, a, 0.014 * sc)
            row.append(bm.verts.new((c.cx + R * math.cos(a), c.cy + R * math.sin(a), zz)))
        rows.append(row)
    for j in range(segs):
        f = bm.faces.new((rows[0][j], rows[0][j + 1], rows[1][j + 1], rows[1][j]))
        for lp, (uu, vv) in zip(f.loops, ((j / segs * 6, 1), ((j + 1) / segs * 6, 1), ((j + 1) / segs * 6, 0), (j / segs * 6, 0))):
            lp[uv].uv = (uu, vv)
    belt = new_obj("sp_belt", bm, [leather]); skin(c, belt, no_arms=True, stiff=("pelvis", 0.5)); parts.append(belt)

    ring_parts = []
    def metal_ring(zz, dx, size):
        a = -math.pi / 2 + dx
        R = env(c, zz, a, 0.02 * sc)
        p = Vector((c.cx + R * math.cos(a), c.cy + R * math.sin(a), zz))
        bpy.ops.mesh.primitive_torus_add(major_radius=size * sc, minor_radius=size * 0.18 * sc, major_segments=16, minor_segments=6,
                                         location=p, rotation=(math.pi / 2, 0, a + math.pi / 2))
        o = bpy.context.active_object; o.data.materials.append(metal); ring_parts.append(o)
    for dx in (-0.35, 0.0, 0.35):
        metal_ring(waist, dx, 0.022)
    # Korsett-Ringe (zwei Reihen ueber dem Bauch)
    for zz in (waist + 0.11 * sc, waist + 0.19 * sc):
        for dx in (-0.25, 0.25):
            metal_ring(zz, dx, 0.016)
    for o in ring_parts:
        o.select_set(False)
    bpy.ops.object.select_all(action="DESELECT")
    for o in ring_parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = ring_parts[0]
    bpy.ops.object.join()
    rings = bpy.context.view_layer.objects.active; rings.name = "sp_rings"
    skin(c, rings, no_arms=True, stiff=("spine_01", 0.6)); parts.append(rings)

    # 4) Weisser Fellstreifen vorne vom Guertel bis unters Knie
    bm = bmesh.new(); uv = bm.loops.layers.uv.new()
    for k, (wdt, off) in enumerate(((0.09, 0.0), (0.06, 0.012))):
        a = -math.pi / 2
        steps = 6; vs = []
        for s in range(steps + 1):
            zz = waist - 0.02 * sc - (waist - knee + 0.08 * sc) * s / steps
            R = max(env(c, zz, a, 0.03 * sc + off * sc), env(c, waist, a, 0.03 * sc))
            y = c.cy - R
            vs.append((bm.verts.new((c.cx - wdt / 2 * sc, y, zz)), bm.verts.new((c.cx + wdt / 2 * sc, y, zz))))
        for s in range(steps):
            f = bm.faces.new((vs[s][0], vs[s][1], vs[s + 1][1], vs[s + 1][0]))
            for lp, (uu, vv) in zip(f.loops, ((0, 1 - s / steps), (1, 1 - s / steps), (1, 1 - (s + 1) / steps), (0, 1 - (s + 1) / steps))):
                lp[uv].uv = (uu, vv)
    strip = new_obj("sp_furstrip", bm, [fwh]); skin(c, strip, no_arms=True, stiff=("pelvis", 0.6)); parts.append(strip)

    # 5) Fellmantel: Schulterteil (aufgeblasene Koerperoberflaeche) + langer Teil bis zum Knie, vorne offen
    me = c.base.data
    bm = bmesh.new(); uv = bm.loops.layers.uv.new()
    vmap = {}
    want = ("spine_02", "spine_03", "clavicle", "upperarm")
    for poly in me.polygons:
        vs = poly.vertices
        if any(i in c.helper for i in vs):
            continue
        ok = True
        for i in vs:
            w = c.weights[i]
            dom = max(w, key=w.get) if w else ""
            if not any(dom.startswith(k) for k in want):
                ok = False; break
            p = c.co[i]
            if p.z > neckb - 0.01 * sc:
                ok = False; break
            if dom.startswith("upperarm") and "upperarm" in dom:
                # nur obere 2/3 des Oberarms
                el = c.bone("lowerarm_l" if p.x > c.cx else "lowerarm_r")
                sh = c.bone("upperarm_l" if p.x > c.cx else "upperarm_r")
                if (p - sh).length > (el - sh).length * 0.7:
                    ok = False; break
            if p.y < c.cy - 0.02 and abs(p.x - c.cx) < 0.115 * sc:
                ok = False; break   # vorne offen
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
            p = lp.vert.co
            lp[uv].uv = (math.atan2(p.y - c.cy, p.x - c.cx) / math.tau * 4, p.z * 4)
    bm.normal_update()
    for v in bm.verts:
        v.co += v.normal * 0.03 * sc
    shell = new_obj("sp_cape_shell", bm, [fur_base]); skin(c, shell, no_arms=False); parts.append(shell)

    coat, crads, cangs = ring_surface(c, "sp_coat", chest - 0.06 * sc, knee - 0.04 * sc, 14, 40, 0.035 * sc, 0.07 * sc, 0.05 * sc,
                                      fur_base, 4, 3, gap=(-math.pi / 2, 0.62))
    coat_stiff = lambda p: ("spine_01", 0.35 + 0.25 * max(0.0, min(1.0, (chest - p.z) / max(0.01, chest - knee))))
    skin(c, coat, no_arms=True, stiff=coat_stiff); parts.append(coat)

    fm, pr = [fw, fd, fwh], [0.55, 0.35, 0.10]
    parts.append(fur_on(c, "sp_fur_shell", shell, 1700, 0.04, 0.07, 0.1, 0.2, 0.3, fm, pr, 21, sc, no_arms=False))
    parts.append(fur_on(c, "sp_fur_coat", coat, 1900, 0.04, 0.07, 0.14, 0.26, 0.12, fm, pr, 22, sc, no_arms=True))
    parts.append(fur_on(c, "sp_fur_hem", coat, 300, 0.035, 0.06, 0.22, 0.34, 0.04, fm, [0.5, 0.45, 0.05], 23, sc, no_arms=True, hem_only=True))
    for o in parts[-3:-1]:
        pass

    # 6) Halsketten (drei Straenge, liegen auf der Brust)
    bead_mats = [plain("sp_bead_amber", (0.45, 0.2, 0.06), 0.35), plain("sp_bead_bone", (0.85, 0.8, 0.68), 0.5),
                 plain("sp_bead_dark", (0.06, 0.05, 0.05), 0.3), plain("sp_bead_red", (0.4, 0.06, 0.04), 0.4)]
    beads = []
    nb = c.bone("neck_01")
    for k, (wid, drop, cnt, rad) in enumerate(((0.07, 0.05, 26, 0.008), (0.085, 0.1, 30, 0.009), (0.095, 0.16, 34, 0.01))):
        for i in range(cnt):
            s = i / (cnt - 1) * 2 - 1
            x = nb.x + s * wid * sc
            z = nb.z - 0.02 * sc - drop * sc * (1 - s * s)
            o = Vector((x, nb.y - 0.5, z))
            hit = c.bvh_noarm.ray_cast(o, Vector((0, 1, 0)), 1.0)
            if hit[0] is None:
                continue
            p = hit[0] + hit[1] * (rad * sc + 0.002)
            bpy.ops.mesh.primitive_uv_sphere_add(radius=rad * sc, segments=8, ring_count=6, location=p)
            b = bpy.context.active_object
            b.data.materials.append(bead_mats[(i + k) % 4 if k != 1 else (1 if i % 3 else 0)])
            beads.append(b)
    bpy.ops.object.select_all(action="DESELECT")
    for b in beads:
        b.select_set(True)
    bpy.context.view_layer.objects.active = beads[0]
    bpy.ops.object.join()
    neck = bpy.context.view_layer.objects.active; neck.name = "sp_necklaces"
    skin(c, neck, no_arms=True, stiff=("spine_03", 0.5)); parts.append(neck)

    # 7) Armschiene am linken Unterarm
    a0, a1 = c.bone("lowerarm_l"), c.bone("hand_l")
    axis = (a1 - a0)
    L = axis.length
    mid = a0 + axis * 0.62
    bpy.ops.mesh.primitive_cylinder_add(radius=0.04 * sc, depth=L * 0.55, vertices=16, location=mid)
    br = bpy.context.active_object
    br.rotation_mode = "QUATERNION"; br.rotation_quaternion = axis.normalized().to_track_quat("Z", "Y")
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    # an den Arm anpassen: Punkte nach aussen schieben, falls im Koerper
    for v in br.data.vertices:
        p = br.matrix_world @ v.co
        loc, nrm, idx, dist = c.bvh_all.find_nearest(p)
        if loc is not None:
            v.co = br.matrix_world.inverted() @ (loc + nrm * 0.008 * sc)
    br.data.materials.append(leather_b)
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.uv.smart_project(); bpy.ops.object.mode_set(mode="OBJECT")
    skin(c, br, no_arms=False, stiff=("lowerarm_l", 0.9)); parts.append(br)

    # 8) Lange schwarze Haare (Straehnenkarten) bis zur Rueckenmitte + zwei duenne Zoepfe vorne
    hair_mat = gmat("sp_hair", "hair_strands", (1, 1, 1), 0.5, clip=True)
    hb = c.bone("head"); nk = c.bone("neck_01")
    rnd = random.Random(31)
    bm = bmesh.new(); uv = bm.loops.layers.uv.new()
    for i in range(140):
        a = rnd.uniform(math.pi * 0.05, math.pi * 0.95)          # hinten (y positiv) halbkreis
        ztop = hb.z + rnd.uniform(0.0, 0.07) * sc
        r_head = 0.085 * sc
        p = Vector((hb.x + r_head * math.cos(a) * 1.05, hb.y + 0.01 * sc + r_head * math.sin(a), ztop))
        L = rnd.uniform(0.42, 0.6) * sc
        n = Vector((math.cos(a), math.sin(a), 0))
        # Haare fallen ueber Fellkragen: Endpunkt ausserhalb des Mantels
        bottom_z = ztop - L
        Rb = env(c, max(bottom_z, waist), a, 0.095 * sc, no_arms=False)
        endp = Vector((c.cx + Rb * math.cos(a), c.cy + Rb * math.sin(a), bottom_z))
        Rm = env(c, nk.z - 0.03 * sc, a, 0.035 * sc, no_arms=False, cy=hb.y)
        mid = Vector((hb.x + Rm * math.cos(a) * 0.9, hb.y + Rm * math.sin(a), nk.z - 0.03 * sc))
        side = n.cross(Vector((0, 0, -1))).normalized() * rnd.uniform(0.02, 0.035) * sc
        chain = [p, mid, endp]
        vs = []
        for k, q in enumerate(chain):
            vs.append((bm.verts.new(q - side), bm.verts.new(q + side)))
        vv = (1.0, 0.55, 0.0)
        for k in range(2):
            f = bm.faces.new((vs[k][0], vs[k][1], vs[k + 1][1], vs[k + 1][0]))
            for lp, (uu, v) in zip(f.loops, ((0, vv[k]), (1, vv[k]), (1, vv[k + 1]), (0, vv[k + 1]))):
                lp[uv].uv = (uu, v)
    hair = new_obj("sp_hair_long", bm, [hair_mat])
    skin(c, hair, no_arms=True, stiff=lambda q: ("head", max(0.0, min(1.0, (q.z - (nk.z - 0.04 * sc)) / (0.1 * sc)))))
    parts.append(hair)

    braid_mat = plain("sp_braid", (0.035, 0.032, 0.03), 0.5)
    braids = []
    for side in (-1, 1):
        a = -math.pi / 2 + side * 1.05
        pts = []
        for s in range(40):
            t = s / 39
            z = hb.z + 0.02 * sc - t * (hb.z - (waist + 0.08 * sc))
            if z > nk.z - 0.02 * sc:
                R = 0.095 * sc
                p = Vector((hb.x + side * R * 0.9, hb.y - 0.02 * sc, z))
            else:
                R = env(c, z, -math.pi / 2 + side * (0.9 - 0.25 * t), 0.085 * sc, no_arms=True)
                aa = -math.pi / 2 + side * (0.9 - 0.25 * t)
                p = Vector((c.cx + R * math.cos(aa), c.cy + R * math.sin(aa), z))
            pts.append(p)
        for s in range(len(pts) - 1):
            p0, p1 = pts[s], pts[s + 1]
            d = p1 - p0
            if d.length < 1e-4:
                continue
            bpy.ops.mesh.primitive_uv_sphere_add(radius=1, segments=8, ring_count=5, location=(p0 + p1) / 2)
            b = bpy.context.active_object
            b.scale = (0.0075 * sc, 0.0055 * sc, d.length * 0.8)
            b.rotation_mode = "QUATERNION"
            b.rotation_quaternion = d.normalized().to_track_quat("Z", "Y") @ mathutils.Quaternion((0, 1, 0), 0.5 if s % 2 else -0.5)
            b.data.materials.append(braid_mat); braids.append(b)
    bpy.ops.object.select_all(action="DESELECT")
    for b in braids:
        b.select_set(True)
    bpy.context.view_layer.objects.active = braids[0]
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    bpy.ops.object.join()
    br2 = bpy.context.view_layer.objects.active; br2.name = "sp_braids"
    skin(c, br2, no_arms=True, stiff=lambda q: ("head", 1.0) if q.z > nk.z else ("spine_03", 0.4)); parts.append(br2)

    return parts

def build_staff(c, sc, hand):
    """Knorriger Stab mit Fellwickel und Federn (Name 'staff', Unity haelt ihn aufrecht)."""
    rnd = random.Random(9)
    bark = tex_mat("sp_bark", BARK, (0.8, 0.75, 0.7), 0.9) if os.path.exists(BARK) else gmat("sp_bark", "bark_staff")
    fd = gmat("sp_staff_fur", "fur_dark", (1, 1, 1), 0.95, clip=True)
    feather = gmat("sp_feather", "feather", (1, 1, 1), 0.7, clip=True)
    leather = gmat("sp_staff_leather", "leather_brown", (1, 1, 1), 0.8)
    H = 1.95 * sc
    bm = bmesh.new(); uv = bm.loops.layers.uv.new()
    seg, rings = 10, 40
    grid = []
    for r in range(rings + 1):
        t = r / rings
        z = c.ground + t * H
        cx = hand.x + math.sin(t * 9.0) * 0.012 * sc + math.sin(t * 23) * 0.005 * sc
        cy = hand.y + math.cos(t * 7.0) * 0.012 * sc
        rad = (0.022 - 0.008 * t) * sc * (1 + 0.25 * max(0, math.sin(t * 31)) ** 4)
        row = [bm.verts.new((cx + rad * math.cos(j / seg * math.tau), cy + rad * math.sin(j / seg * math.tau), z)) for j in range(seg + 1)]
        grid.append(row)
    for r in range(rings):
        for j in range(seg):
            f = bm.faces.new((grid[r][j], grid[r][j + 1], grid[r + 1][j + 1], grid[r + 1][j]))
            for lp, (uu, vv) in zip(f.loops, ((j / seg, r / rings * 6), ((j + 1) / seg, r / rings * 6), ((j + 1) / seg, (r + 1) / rings * 6), (j / seg, (r + 1) / rings * 6))):
                lp[uv].uv = (uu, vv)
    for f in bm.faces:
        f.material_index = 0
    # Fellwickel + Federn oben
    top = c.ground + H * 0.86
    for i in range(70):
        a = rnd.uniform(0, math.tau); zz = top + rnd.uniform(-0.06, 0.04) * sc
        n = Vector((math.cos(a), math.sin(a), 0))
        p = Vector((hand.x, hand.y, zz)) + n * 0.02 * sc
        f = card(bm, uv, p, Vector((0, 0, -1)), n.cross(Vector((0, 0, -1))), n, 0.05 * sc, rnd.uniform(0.1, 0.2) * sc, 0.25, rnd.random() < 0.5)
        f.material_index = 1
    for i in range(9):
        a = i / 9 * math.tau + rnd.uniform(-0.2, 0.2)
        n = Vector((math.cos(a), math.sin(a), 0))
        p = Vector((hand.x, hand.y, top - 0.03 * sc)) + n * 0.03 * sc
        f = card(bm, uv, p, Vector((0, 0, -1)), n.cross(Vector((0, 0, -1))), n, 0.05 * sc, rnd.uniform(0.2, 0.3) * sc, 0.15, False)
        f.material_index = 2
    for i in range(5):   # Federn oben herausstehend
        a = i / 5 * math.tau
        n = Vector((math.cos(a), math.sin(a), 0))
        p = Vector((hand.x, hand.y, c.ground + H)) + n * 0.01 * sc
        f = card(bm, uv, p + Vector((0, 0, 0.05 * sc)), Vector((0, 0, -1)), n.cross(Vector((0, 0, -1))), n, 0.04 * sc, 0.2 * sc, 0.5, False)
        f.material_index = 2
    # Lederwickel am Griff
    for k in range(6):
        zz = hand.z - 0.05 * sc + k * 0.02 * sc
        row = [bm.verts.new((hand.x + 0.026 * sc * math.cos(j / seg * math.tau), hand.y + 0.026 * sc * math.sin(j / seg * math.tau), zz + dz)) for dz in (0, 0.012 * sc) for j in range(seg + 1)]
        for j in range(seg):
            f = bm.faces.new((row[j], row[j + 1], row[seg + 2 + j], row[seg + 1 + j]))
            f.material_index = 3
            for lp, (uu, vv) in zip(f.loops, ((j / seg, 0), ((j + 1) / seg, 0), ((j + 1) / seg, 1), (j / seg, 1))):
                lp[uv].uv = (uu, vv)
    o = new_obj("staff", bm, [bark, fd, feather, leather])
    vg = o.vertex_groups.new(name="hand_r"); vg.add([v.index for v in o.data.vertices], 1.0, "REPLACE")
    mod = o.modifiers.new("Armature", "ARMATURE"); mod.object = c.rig; o.parent = c.rig
    return o
