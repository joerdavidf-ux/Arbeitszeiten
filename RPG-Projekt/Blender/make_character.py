"""Baut einen Charakter mit MPFB (MakeHuman-Plugin) in Blender und exportiert ihn fuer Unity.

Aufruf (ohne Oberflaeche):
  blender -b --python make_character.py -- koch
Die Figuren stehen in CHARACTERS unten. Ausgabe: Exports/<name>.fbx und Exports/<name>.glb
"""
import os, sys, bpy, math
from bl_ext.user_default.mpfb.services.humanservice import HumanService
from bl_ext.user_default.mpfb.services.targetservice import TargetService
from bl_ext.user_default.mpfb.services.assetservice import AssetService
from bl_ext.user_default.mpfb.services.locationservice import LocationService

LOW = bool(os.environ.get("LOWPOLY"))   # abgespeckte Variante fuer die Web-Version
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "Exports_web" if LOW else "Exports")

# gender: 0=weiblich 1=maennlich, age: 0..1 (0.5 = 25 Jahre, 1 = 90), weight/muscle/height 0..1
CHARACTERS = {
    "koch":   dict(gender=1.0, age=0.55, weight=0.55, muscle=0.5, height=0.5, clothes=["male_worksuit01", "shoes04"], hair="short01", skin="young_caucasian_male"),
    "schamane":  dict(gender=1.0, age=0.6, weight=0.45, muscle=0.6, height=0.6, clothes=["elvs_crude_t-shirt_male", "toigo_wool_pants"], hair="elvs_french_braid_variation", skin="middleage_caucasian_male", gear=["staff", "necklace", "fur", "facepaint"],
                      tint={"elvs_crude_t-shirt_male": (0.45, 0.36, 0.26), "toigo_wool_pants": (0.3, 0.24, 0.18)}),
    # Schamanin nach dem Referenzbild (Wikinger-Seherin): Korsett, langer Wollrock, Fellmantel, Zoepfe, rote Augenbemalung
    "schamanin": dict(gender=0.0, age=0.5, weight=0.35, muscle=0.55, height=0.55, clothes=["toigo_bodice-style_top"], hair="long01", skin="young_caucasian_female", gear=["spakona", "facepaint"],
                      tint={"toigo_bodice-style_top": (0.16, 0.14, 0.13), "long01": (0.18, 0.16, 0.15)}),
    # Kind nach dem neuen Referenzbild (Spielbeginn): normales Stammeskind ohne Ausruestung
    "kind_m": dict(gender=1.0, age=0.12, weight=0.4, muscle=0.45, height=0.5, clothes=["toigo_wool_pants"], hair="cortu_short_messy_hair", skin="young_caucasian_male", gear=["kid"], brows="eyebrow001", lashes="eyelashes01",
                   tint={"toigo_wool_pants": (0.22, 0.18, 0.15), "cortu_short_messy_hair": (0.13, 0.1, 0.08), "culturalibre_hair_01": (0.13, 0.1, 0.08), "low-poly": (0.7, 0.75, 0.8), "SKIN": (0.9, 0.74, 0.62)}),
    "kind_w": dict(gender=0.0, age=0.12, weight=0.4, muscle=0.4, height=0.5, clothes=["toigo_wool_pants"], hair="culturalibre_hair_01", skin="young_caucasian_female", gear=["kid"], brows="eyebrow001", lashes="eyelashes01",
                   tint={"toigo_wool_pants": (0.22, 0.18, 0.15), "cortu_short_messy_hair": (0.13, 0.1, 0.08), "culturalibre_hair_01": (0.13, 0.1, 0.08), "low-poly": (0.7, 0.75, 0.8), "SKIN": (0.9, 0.74, 0.62)}),
    "aeltester": dict(gender=1.0, age=1.0, weight=0.4, muscle=0.35, height=0.5, clothes=["elvs_crude_t-shirt_male", "toigo_wool_pants"], hair="elvs_french_braid_variation", skin="old_caucasian_male", gear=["staff", "necklace", "fur"],
                      tint={"elvs_crude_t-shirt_male": (0.38, 0.32, 0.27), "toigo_wool_pants": (0.25, 0.21, 0.17), "elvs_french_braid_variation": (2.8, 2.8, 3.0)}),
    "gast_a": dict(gender=1.0, age=0.6,  weight=0.4,  muscle=0.5, height=0.55, clothes=["male_casualsuit01", "shoes02"], hair="short03", skin="middleage_african_male"),
    "gast_b": dict(gender=0.0, age=0.5,  weight=0.5,  muscle=0.4, height=0.45, clothes=["female_casualsuit01", "shoes06"], hair="bob01", skin="young_caucasian_female"),
}


import mathutils

def _mat(name, color, rough=0.8):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    return m

BASE = None
SC = 1.0   # Groessenfaktor der Figur gegenueber einem Erwachsenen (fuer Zubehoer)

def _fit(obj, pivot):
    """Skaliert Zubehoer (Weltkoordinaten im Mesh) um einen Drehpunkt auf die Groesse der Figur."""
    if abs(SC - 1.0) < 0.01:
        return
    lp = obj.matrix_world.inverted() @ pivot   # Drehpunkt in lokalen Koordinaten des Objekts
    m = mathutils.Matrix.Translation(lp) @ mathutils.Matrix.Scale(SC, 4) @ mathutils.Matrix.Translation(-lp)
    obj.data.transform(m)

def _eval_mesh(obj):
    """Die sichtbare Form (mit Shape Keys und Modifiern), nicht die Rohdaten."""
    dg = bpy.context.evaluated_depsgraph_get()
    return obj.evaluated_get(dg).to_mesh()

def _group_center(rig, bone_name):
    """Mittelpunkt der Koerperteile, die an einem Knochen haengen (stimmt mit dem sichtbaren Mesh ueberein)."""
    base = BASE
    gi = base.vertex_groups[bone_name].index
    me = _eval_mesh(base)
    pts = [base.matrix_world @ v.co for v in me.vertices if any(g.group == gi and g.weight > 0.5 for g in v.groups)]
    return sum(pts, mathutils.Vector()) / len(pts)

def _bone_parent(obj, rig, bone_name):
    """Bindet ein Objekt fest an einen Knochen (Gewicht 1), damit es beim Export mit animiert."""
    vg = obj.vertex_groups.new(name=bone_name)
    vg.add([v.index for v in obj.data.vertices], 1.0, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = rig
    obj.parent = rig

def _join(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    j = bpy.context.view_layer.objects.active
    j.name = name
    return j

def add_staff(rig):
    """Wanderstab mit Lederwickel und Federbuendel, in der rechten Hand."""
    hand = _group_center(rig, "hand_r")
    wood, leather = _mat("staff_wood", (0.22, 0.14, 0.08)), _mat("staff_leather", (0.12, 0.07, 0.04))
    cream, dark = _mat("feather_cream", (0.85, 0.8, 0.68), 0.6), _mat("feather_dark", (0.12, 0.1, 0.09), 0.6)
    parts = []
    random.seed(3)
    for i in range(14):   # knorriger Ast aus leicht versetzten Teilstuecken
        z0 = i * 0.125
        bpy.ops.mesh.primitive_cylinder_add(radius=0.021 - 0.0008 * i + random.uniform(-0.002, 0.003), depth=0.14,
                                            location=(hand.x + random.uniform(-0.012, 0.012), hand.y + random.uniform(-0.012, 0.012), z0 + 0.07),
                                            rotation=(random.uniform(-0.06, 0.06), random.uniform(-0.06, 0.06), 0))
        seg = bpy.context.active_object; seg.data.materials.append(wood); parts.append(seg)
    bpy.ops.mesh.primitive_cylinder_add(radius=0.024, depth=0.14, location=(hand.x, hand.y, 1.6))
    w = bpy.context.active_object; w.data.materials.append(leather); parts.append(w)
    top = 1.72
    for i in range(9):
        ang = i * 0.7
        bpy.ops.mesh.primitive_uv_sphere_add(radius=1, location=(hand.x + 0.03 * math.cos(ang), hand.y + 0.03 * math.sin(ang), top - 0.1 - 0.05 * (i % 3)))
        f = bpy.context.active_object
        f.scale = (0.012, 0.003, 0.1 + 0.02 * (i % 3))
        f.rotation_euler = (math.radians(20 + 8 * (i % 3)) * math.sin(ang), math.radians(20 + 8 * (i % 3)) * math.cos(ang), 0)
        f.data.materials.append(cream if i % 2 == 0 else dark); parts.append(f)
    staff = _join(parts, "staff")
    _fit(staff, mathutils.Vector((hand.x, hand.y, 0.0)))
    _bone_parent(staff, rig, "hand_r")
    return staff

def add_necklace(rig):
    """Perlenkette mit Knochenanhaengern am Hals."""
    neck = _group_center(rig, "neck_01")
    bead, bone = _mat("bead", (0.35, 0.2, 0.1)), _mat("bone_pendant", (0.9, 0.86, 0.75), 0.5)
    parts = []
    for i in range(26):
        a = i / 26 * math.tau
        bpy.ops.mesh.primitive_uv_sphere_add(radius=0.011, location=(neck.x + 0.095 * math.cos(a), neck.y + 0.085 * math.sin(a) - 0.01, neck.z - 0.03 - 0.03 * max(0.0, -math.sin(a))))
        o = bpy.context.active_object; o.data.materials.append(bead); parts.append(o)
    for dx, dz in ((-0.035, 0.0), (0.0, 0.03), (0.035, 0.0)):
        bpy.ops.mesh.primitive_cone_add(radius1=0.012, depth=0.07, location=(neck.x + dx, neck.y - 0.1, neck.z - 0.09 - dz))
        o = bpy.context.active_object; o.rotation_euler = (math.pi, 0, 0); o.data.materials.append(bone); parts.append(o)
    neck_obj = _join(parts, "necklace")
    _fit(neck_obj, neck)
    _bone_parent(neck_obj, rig, "neck_01")
    return neck_obj


import bmesh, random

def _mesh_obj(name, bm, mat):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    me.materials.append(mat)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o

def _tuft(bm, pos, direction, length, radius):
    """Ein Fell-Buschel: schmaler Kegel, der von pos in Richtung direction zeigt."""
    d = mathutils.Vector(direction).normalized()
    m = mathutils.Matrix.Translation(pos + d * length * 0.5) @ d.to_track_quat("Z", "Y").to_matrix().to_4x4()
    bmesh.ops.create_cone(bm, cap_ends=False, cap_tris=False, segments=5, radius1=radius, radius2=0.0, depth=length, matrix=m, calc_uvs=False)

def add_fur(rig):
    """Fellumhang ueber Schultern und Ruecken mit Fransen am Saum."""
    random.seed(7)
    neck = _group_center(rig, "neck_01")
    top = neck.z - 0.03
    brown, gray, cream, dark = _mat("fur_base", (0.16, 0.11, 0.08), 0.95), _mat("fur_gray", (0.42, 0.4, 0.38), 0.95), _mat("fur_cream", (0.8, 0.76, 0.66), 0.95), _mat("fur_dark", (0.09, 0.07, 0.06), 0.95)
    # Grundform: offener Kegelmantel
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=False, segments=28, radius1=0.28, radius2=0.18, depth=0.46, matrix=mathutils.Matrix.Translation((neck.x, neck.y + 0.02, top - 0.25)))
    for f in list(bm.faces):
        c = f.calc_center_median()
        if c.y < neck.y - 0.04 and abs(c.x - neck.x) < 0.11:
            bm.faces.remove(f)   # vorne offen
    bm.normal_update()
    shell = _mesh_obj("fur_shell", bm, brown)
    parts = [shell]
    layers = {"gray": bmesh.new(), "cream": bmesh.new(), "dark": bmesh.new(), "brown": bmesh.new()}
    for i in range(600 if LOW else 1500):
        a = random.uniform(0, math.tau)
        h = random.uniform(0, 1)
        z = top - h * 0.46
        r = 0.18 + h * 0.1
        x, y = neck.x + r * math.cos(a) * 1.05, neck.y + 0.02 + r * math.sin(a) * 0.82
        if y < neck.y - 0.04 and abs(x - neck.x) < 0.11:
            continue
        out = mathutils.Vector((math.cos(a) + random.uniform(-0.3, 0.3), math.sin(a) + random.uniform(-0.3, 0.3), -random.uniform(0.5, 1.1)))
        bm2 = layers[random.choice(["gray", "dark", "dark", "brown", "cream"])]
        _tuft(bm2, mathutils.Vector((x, y, z)), out, random.uniform(0.04, 0.075), 0.017)
    for i in range(70):   # lange Fransen am Saum
        a = random.uniform(0, math.tau)
        x, y = neck.x + 0.28 * math.cos(a) * 1.05, neck.y + 0.02 + 0.28 * math.sin(a) * 0.82
        if y < neck.y - 0.04 and abs(x - neck.x) < 0.11:
            continue
        _tuft(layers[random.choice(["gray", "dark", "brown", "cream"])], mathutils.Vector((x, y, top - 0.46)), (0.12 * math.cos(a), 0.12 * math.sin(a), -1), random.uniform(0.12, 0.26), 0.014)
    for k, mat in (("gray", gray), ("cream", cream), ("dark", dark), ("brown", _mat("fur_brown", (0.3, 0.2, 0.12), 0.95))):
        parts.append(_mesh_obj("fur_" + k, layers[k], mat))
    fur = _join(parts, "fur")
    _fit(fur, neck)
    _bone_parent(fur, rig, "spine_03")
    return fur

def add_skirt(rig):
    """Zerrissener Fransenrock aus Lederstreifen um die Huefte."""
    random.seed(11)
    c = _group_center(rig, "pelvis")
    leather, dark = _mat("skirt_leather", (0.13, 0.09, 0.07), 0.9), _mat("skirt_dark", (0.07, 0.06, 0.06), 0.9)
    bm = bmesh.new()
    n = 44
    for i in range(n):
        a = i / n * math.tau
        x, y = c.x + 0.26 * math.cos(a), c.y + 0.2 * math.sin(a)
        L = random.uniform(0.32, 0.55)
        z = c.z + 0.04
        m = mathutils.Matrix.Translation((x, y, z - L / 2)) @ mathutils.Matrix.Rotation(a, 4, "Z")
        bmesh.ops.create_cube(bm, size=1.0, matrix=m @ mathutils.Matrix.Diagonal((0.006, 0.05, L, 1.0)))
    bm2 = bmesh.new()
    bmesh.ops.create_cone(bm2, cap_ends=False, segments=24, radius1=0.28, radius2=0.26, depth=0.1, matrix=mathutils.Matrix.Translation((c.x, c.y, c.z + 0.0)))
    skirt = _join([_mesh_obj("skirt_strips", bm, leather), _mesh_obj("skirt_band", bm2, dark)], "skirt")
    _fit(skirt, c)
    _bone_parent(skirt, rig, "pelvis")
    return skirt

CLOTHES = []

def add_spakona(rig):
    """Komplette Ausstattung nach dem Referenzbild (siehe spakona.py)."""
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import importlib, spakona
    importlib.reload(spakona)
    bpy.context.view_layer.update()
    c = spakona.prepare(BASE, rig, CLOTHES)
    spakona.build_all(c, SC, c.ground)
    spakona.build_staff(c, SC, _group_center(rig, "hand_r"))

def add_kid(rig):
    """Kind nach Referenzbild: schlichte Kleidung, KEINE Ausruestung (siehe kidgear.py)."""
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import importlib, spakona, kidgear
    importlib.reload(spakona); importlib.reload(kidgear)
    bpy.context.view_layer.update()
    c = spakona.prepare(BASE, rig, CLOTHES)
    kidgear.build_kid(c, SC, female=True)

def add_kidpaint(rig):
    """Roter Strich mitten auf der Stirn + roter Wisch unter den Augen ueber die Wangen."""
    return add_facepaint(rig, kid=True)

def add_facepaint(rig, kid=False):
    """Rote Kriegsbemalung quer ueber die Augen und ein Strich ueber die Nase (liegt knapp auf der Haut)."""
    base = BASE
    eyes = next(o for o in bpy.data.objects if o.type == "MESH" and o.name.endswith("low-poly"))
    pts = [eyes.matrix_world @ mathutils.Vector(c) for c in eyes.bound_box]
    e = sum(pts, mathutils.Vector()) / 8
    bm = bmesh.new(); bm.from_mesh(_eval_mesh(base))
    bm.faces.ensure_lookup_table()
    keep = []
    for f in bm.faces:
        ctr = base.matrix_world @ f.calc_center_median()
        if ctr.y > e.y + 0.01:
            continue
        near_eye = min(math.hypot(ctr.x - (e.x + dx), ctr.z - e.z) for dx in (-0.032 * SC, 0.032 * SC)) < 0.0125 * SC
        band = -0.026 * SC < ctr.z - e.z < 0.03 * SC and abs(ctr.x - e.x) < 0.074 * SC   # breites Band ueber die Augen
        under = False
        stripe = abs(ctr.x - e.x) < 0.0055 * SC and e.z - 0.125 * SC < ctr.z < e.z - 0.088 * SC   # Strich unter der Lippe
        if kid:
            band = False
            stripe = abs(ctr.x - e.x) < 0.0075 * SC and e.z + 0.012 * SC < ctr.z < e.z + 0.095 * SC     # Stirnstrich
            dxs = abs(abs(ctr.x - e.x) - 0.036 * SC)
            under = dxs < 0.026 * SC and -0.034 * SC < ctr.z - e.z < -0.014 * SC + 0.006 * SC * (1 - dxs / (0.026 * SC))
        if (band or under or stripe) and not near_eye:
            keep.append(f)
    if not keep:
        return None
    out = bmesh.new()
    vmap = {}
    for f in keep:
        vs = []
        for v in f.verts:
            if v.index not in vmap:
                vmap[v.index] = out.verts.new(base.matrix_world @ (v.co + v.normal * 0.0015))
            vs.append(vmap[v.index])
        try:
            out.faces.new(vs)
        except ValueError:
            pass
    bm.free()
    paint = _mesh_obj("facepaint", out, _mat("war_paint", (0.42, 0.03, 0.02), 0.7))
    _bone_parent(paint, rig, "head")
    return paint

# Lebensphasen (Alter im MPFB-Wert: 0.1875 = 11 Jahre, 0.5 = 25 Jahre). Passend zum Konzept: Level 1 / 7 / 15 / 25.
STAGES = {"kind": 0.12, "heranwachsend": 0.2, "teen": 0.32, "erwachsen": None}   # None = Alter der Figur selbst

def find(kind, name):
    for p in AssetService.list_mhclo_assets(kind):
        if p.parent.name == name:
            return str(p)
    raise RuntimeError(f"{kind} '{name}' nicht gefunden")

def find_skin(name):
    for p in AssetService.list_mhmat_assets("skins"):
        if name in p.parent.name or name in p.stem:
            return str(p)
    raise RuntimeError(f"Skin '{name}' nicht gefunden")

def build(name, spec):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    macro = TargetService.get_default_macro_info_dict()
    macro.update(dict(gender=spec["gender"], age=spec["age"], muscle=spec["muscle"], weight=spec["weight"], height=spec["height"]))
    base = HumanService.create_human(mask_helpers=True, detailed_helpers=True, extra_vertex_groups=True, feet_on_ground=False, scale=0.1, macro_detail_dict=macro)
    base.name = name
    global BASE, SC
    BASE = base
    bpy.context.view_layer.update()
    _m = base.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()   # sichtbare Form inkl. Shape Keys (base.dimensions ignoriert sie!)
    _z = [v.co.z for v in _m.vertices]
    SC = max(0.5, min(1.1, (max(_z) - min(_z)) / 1.8))
    print("SC", SC)
    skin = find_skin(spec["skin"])
    if skin:
        HumanService.set_character_skin(skin, base, skin_type="GAMEENGINE")
    rig = HumanService.add_builtin_rig(base, "game_engine")
    for c in spec["clothes"]:
        HumanService.add_mhclo_asset(find("clothes", c), base, asset_type="Clothes", material_type="GAMEENGINE")
    global CLOTHES
    CLOTHES = [o for o in bpy.data.objects if o.type == "MESH" and o != base]
    if spec["hair"] != "none":
        HumanService.add_mhclo_asset(find("hair", spec["hair"]), base, asset_type="Hair", material_type="GAMEENGINE")
    HumanService.add_mhclo_asset(find("eyes", "low-poly"), base, asset_type="Eyes", material_type="GAMEENGINE")
    if spec.get("brows"):     # Augenbrauen + Wimpern: ohne sie wirkt ein Gesicht puppenhaft
        HumanService.add_mhclo_asset(find("eyebrows", spec["brows"]), base, asset_type="Eyebrows", material_type="GAMEENGINE")
    if spec.get("lashes"):
        HumanService.add_mhclo_asset(find("eyelashes", spec["lashes"]), base, asset_type="Eyelashes", material_type="GAMEENGINE")
    for g in spec.get("gear", []):
        {"spakona": add_spakona, "staff": add_staff, "necklace": add_necklace, "fur": add_fur, "skirt": add_skirt, "facepaint": add_facepaint, "kid": add_kid, "kidpaint": add_kidpaint}[g](rig)
    for o in bpy.data.objects:
        if o.type == "MESH":
            for cname, col in spec.get("tint", {}).items():
                if o.name.endswith(cname) or (cname == "SKIN" and o == base):
                    tint_material(o, col)
    # Erst jetzt Figur samt Skelett und Zubehoer so anheben, dass die Fuesse auf z=0 stehen.
    # (MPFBs feet_on_ground verschiebt nur das Netz, nicht das Skelett -> Gelenke sassen 0,8 m zu tief.)
    bpy.context.view_layer.update()
    me = base.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    lowest = min((base.matrix_world @ v.co).z for v in me.vertices)
    rig.location.z -= lowest
    bpy.context.view_layer.update()
    return base, rig

def tint_material(obj, color):
    """Faerbt die Textur eines Kleidungsstuecks mit einer Farbe ein (multipliziert)."""
    for mat in obj.data.materials:
        if not mat or not mat.use_nodes:
            continue
        nt = mat.node_tree
        bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            continue
        inp = bsdf.inputs["Base Color"]
        mix = nt.nodes.new("ShaderNodeMix")
        mix.data_type = "RGBA"
        mix.blend_type = "MULTIPLY"
        mix.inputs[0].default_value = 1.0
        mix.inputs[7].default_value = (*color, 1.0)
        if inp.links:
            src = inp.links[0].from_socket
            nt.links.new(src, mix.inputs[6])
        else:
            mix.inputs[6].default_value = inp.default_value
        nt.links.new(mix.outputs[2], inp)

def shrink_textures(max_px=1024):
    """Verkleinert alle Texturen (spart viel Platz, vor allem fuers Web)."""
    for img in bpy.data.images:
        if img.size[0] > max_px or img.size[1] > max_px:
            f = max_px / max(img.size)
            img.scale(max(1, int(img.size[0] * f)), max(1, int(img.size[1] * f)))

def bake_shape_keys():
    """Wendet die Koerperform an und entfernt alle Shape Keys (macht die Dateien viel kleiner)."""
    for o in bpy.data.objects:
        if o.type == "MESH" and o.data.shape_keys:
            bpy.context.view_layer.objects.active = o
            bpy.ops.object.shape_key_remove(all=True, apply_mix=True)

def decimate_all(ratio_body=0.4, ratio_other=0.6):
    """Reduziert die Dreiecke von Koerper, Haaren und Kleidung (fuer die Web-Version)."""
    for o in bpy.data.objects:
        if o.type != "MESH" or len(o.data.vertices) < 3000:
            continue
        m = o.modifiers.new("Decimate", "DECIMATE")
        m.ratio = ratio_body if o == BASE else ratio_other
        bpy.context.view_layer.objects.active = o
        # Modifier-Reihenfolge: Decimate zuerst, sonst wirken Maske und Armature nicht richtig
        while o.modifiers[0] != m:
            bpy.ops.object.modifier_move_up(modifier=m.name)

def write_materials(name):
    """Schreibt Farbe, Textur und Transparenz jedes Materials in eine JSON-Datei und speichert die Texturen als PNG.
    Unity baut daraus eigene Materialien (die Blender-Materialien kommen ueber FBX nicht sauber an)."""
    import json, re
    tex_dir = os.path.join(OUT, "textures")
    os.makedirs(tex_dir, exist_ok=True)
    data = {}
    for mat in bpy.data.materials:
        if not mat.use_nodes:
            continue
        bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            continue
        color, img = [1.0, 1.0, 1.0], None
        inp = bsdf.inputs["Base Color"]
        if inp.links:
            n = inp.links[0].from_node
            if n.type == "MIX":
                color = list(n.inputs[7].default_value[:3])
                if n.inputs[6].links and n.inputs[6].links[0].from_node.type == "TEX_IMAGE":
                    img = n.inputs[6].links[0].from_node.image
            elif n.type == "TEX_IMAGE":
                img = n.image
        else:
            color = list(inp.default_value[:3])
        tex = None
        if img is not None:
            tex = re.sub(r"[^A-Za-z0-9_.-]", "_", img.name) + ".png"
            path = os.path.join(tex_dir, tex)
            if not os.path.exists(path):
                img.filepath_raw = path
                img.file_format = "PNG"
                img.save()
        data[mat.name] = {"color": color, "texture": tex, "clip": bool(bsdf.inputs["Alpha"].links),
                          "rough": float(bsdf.inputs["Roughness"].default_value)}
    with open(os.path.join(OUT, name + ".materials.json"), "w") as f:
        json.dump(data, f, indent=1)

def export(name, rig):
    shrink_textures(512 if LOW else 1024)
    write_materials(name)
    bake_shape_keys()
    if LOW:
        decimate_all()
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in bpy.data.objects:
        if o.type in ("MESH", "ARMATURE"):
            o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, use_mesh_modifiers=True, path_mode="STRIP", embed_textures=False, add_leaf_bones=False, bake_anim=False)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + ".glb"), use_selection=True, export_format="GLB", export_apply=True)

if __name__ == "__main__":
    names = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else list(CHARACTERS)
    for n in names:
        key, stage = (n.rsplit("_", 1) + [None])[:2] if n.rsplit("_", 1)[-1] in STAGES else (n, None)
        spec = dict(CHARACTERS[key])
        if stage and STAGES[stage] is not None:
            spec["age"] = STAGES[stage]
        if stage in ("kind", "heranwachsend") and key in ("schamane", "schamanin"):   # normales Stammeskind ohne Ausruestung
            spec = dict(CHARACTERS["kind_w" if key == "schamanin" else "kind_m"])
            spec["age"] = STAGES[stage]
        base, rig = build(n, spec)
        export(n, rig)
        print("EXPORTED", n)
