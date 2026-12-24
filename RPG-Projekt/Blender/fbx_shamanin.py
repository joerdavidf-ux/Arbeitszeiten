"""Macht aus einer fertigen, geriggten FBX-Figur (z.B. 'civilian_girl') die erwachsene Schamanin:
Top/Hose/Brust bekommen Hautfarbe (dienen als Koerper), Stiefel werden zu Lederstiefeln,
darueber kommt die Spakona-Ausstattung aus spakona.py.
Aufruf: blender -b --python fbx_shamanin.py -- <Ordner mit Models/ und Textures/> <Ausgabeordner> <Name>
Die fertige Figur ist LIZENZIERTER INHALT -> nur in gitignorte Ordner exportieren."""
import os, sys, json, math, importlib
import bpy, numpy as np
from mathutils import Vector
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import spakona; importlib.reload(spakona)

_a = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT, NAME = _a[:3]
MODE = _a[3] if len(_a) > 3 else "adult"   # "teen" = schlichte Kleidung ohne Ausruestung
T = os.path.join(SRC, "Textures")
fbx = [f for f in os.listdir(os.path.join(SRC, "Models")) if f.lower().endswith(".fbx")][0]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=os.path.join(SRC, "Models", fbx))
rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
# Die Vorlage hat eine Pose (verschobene Schluesselbeine), die nicht der Ruhestellung entspricht:
# aktuelle Pose in die Netze einbacken und als neue Ruhestellung uebernehmen.
bpy.context.view_layer.update()
for o in meshes:
    bpy.context.view_layer.objects.active = o
    for m in list(o.modifiers):
        if m.type == "ARMATURE":
            bpy.ops.object.modifier_apply(modifier=m.name)
    mod = o.modifiers.new("Armature", "ARMATURE"); mod.object = rig
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode="POSE")
bpy.ops.pose.armature_apply(selected=False)
bpy.ops.object.mode_set(mode="OBJECT")
if rig.animation_data: rig.animation_data_clear()
print("POSE applied as rest")
# Transformationen fest anwenden, damit Weltkoordinaten = Objektkoordinaten (wie bei den MPFB-Figuren)
bpy.ops.object.select_all(action="SELECT")
bpy.context.view_layer.objects.active = rig
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bpy.context.view_layer.update()

def load(n):
    p = os.path.join(T, n)
    return bpy.data.images.load(p, check_existing=True) if os.path.exists(p) else None

# --- Hautfarbe aus der Armhaut messen (UV-Bereich der Haende/Arme in body_Albedo) ---
alb = load("body_Albedo.tga")
W, H = alb.size
px = np.array(alb.pixels[:]).reshape(H, W, 4)
samples = []
for o in meshes:
    if o.name.startswith("hand"):
        uvl = o.data.uv_layers.active.data
        for i in range(0, len(uvl), 7):
            u, v = uvl[i].uv
            x, y = int(u % 1 * (W - 1)), int(v % 1 * (H - 1))
            samples.append(px[y, x, :3])
skin_col = np.median(np.array(samples), axis=0)
print("SKIN", skin_col)

# --- Materialien: eigene Kopien je Zweck ---
def tex_mat(name, img, color=(1, 1, 1), rough=0.6, clip=False, normal=None):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    b.inputs["Roughness"].default_value = rough
    if img:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = img
        mix = nt.nodes.new("ShaderNodeMix"); mix.data_type = "RGBA"; mix.blend_type = "MULTIPLY"; mix.inputs[0].default_value = 1
        mix.inputs[7].default_value = (*color, 1); nt.links.new(t.outputs["Color"], mix.inputs[6]); nt.links.new(mix.outputs[2], b.inputs["Base Color"])
        if clip: nt.links.new(t.outputs["Alpha"], b.inputs["Alpha"])
    else:
        b.inputs["Base Color"].default_value = (*color, 1)
    m["normal"] = normal or ""
    return m

head_m = tex_mat("cg_head", load("head_Albedo.tga"), rough=0.55, normal="head_Normal.tga")
body_m = tex_mat("cg_body", alb, rough=0.6, normal="body_Normal.tga")
hair_m = tex_mat("cg_hair", load("hair_Albedo.tga"), (0.55, 0.5, 0.48), rough=0.5, clip=True)
lash_m = tex_mat("cg_lashes", load("eyelashes_Albedo.tga"), clip=True)
# Haut-Textur fuer den Koerper unter der Kleidung: gemessene Farbe + leichte Hautstruktur
S = 256
rng = np.random.default_rng(3)
n = rng.normal(0, 1, (S, S))
from numpy.fft import fft2, ifft2
k = np.fft.fftfreq(S)[:, None] ** 2 + np.fft.fftfreq(S)[None, :] ** 2
n = np.real(ifft2(fft2(n) * np.exp(-k * 900))); n = (n - n.min()) / (n.max() - n.min())
sk = np.zeros((S, S, 4)); sk[..., :3] = np.clip(skin_col[None, None, :] * (0.94 + 0.12 * n[..., None]), 0, 1); sk[..., 3] = 1
skimg = bpy.data.images.new("cg_skin_tex", S, S); skimg.pixels = sk.ravel()
skin_m = tex_mat("cg_skin", skimg, rough=0.55)
boot_m = tex_mat("cg_boots", alb, (0.55, 0.42, 0.32), rough=0.75)
pants_m = tex_mat("cg_pants", alb, (0.45, 0.36, 0.28), rough=0.9)   # Jeans -> dunkle Wollhose

for o in meshes:
    nm = o.name
    used = {o.data.materials[p.material_index].name for p in o.data.polygons if o.data.materials}
    if MODE == "teen" and nm.startswith("pant"):
        new = pants_m
    elif nm.startswith(("shirt", "pant", "chest")):
        new = skin_m
    elif nm.startswith("boot"):
        new = boot_m
    elif nm.startswith("hair"):
        new = hair_m
    elif nm.startswith("eyelash"):
        new = lash_m
    elif nm.startswith("hand"):
        new = body_m
    else:
        new = head_m   # Kopf, Augen, Zaehne, Zunge
    o.data.materials.clear(); o.data.materials.append(new)
    for p in o.data.polygons: p.material_index = 0
    print("MAT", nm, sorted(used), "->", new.name)

# --- Koerper-Stellvertreter fuer spakona (alle Koerperteile verbunden, nur zum Messen/Gewichte holen) ---
body_parts = [o for o in meshes if o.name.startswith(("head", "hand", "chest", "shirt", "pant", "boot"))]
bpy.ops.object.select_all(action="DESELECT")
copies = []
for o in body_parts:
    c = o.copy(); c.data = o.data.copy(); bpy.context.scene.collection.objects.link(c); copies.append(c)
for c in copies: c.select_set(True)
bpy.context.view_layer.objects.active = copies[0]
bpy.ops.object.join()
proxy = bpy.context.view_layer.objects.active; proxy.name = "proxy_body"
bpy.context.view_layer.update()

c = spakona.prepare(proxy, rig, [])
zs = [p.z for p in c.co]
SC = (max(p.z for o in meshes if o.name.startswith("head") for p in [o.matrix_world @ v.co for v in o.data.vertices]) - c.ground) / 1.8
print("SC", SC, "ground", c.ground)
if MODE == "teen":
    import kidgear; importlib.reload(kidgear)
    kidgear.build_kid(c, SC, female=True)
else:
    parts = spakona.build_all(c, SC, c.ground)
    # Die Figur hat eigene Haare: zusaetzliche Straehnen/Zoepfe aus spakona wieder weg
    for o in list(bpy.data.objects):
        if o.name.startswith(("sp_hair_long", "sp_braids")):
            bpy.data.objects.remove(o, do_unlink=True)
    # Korsett/Oberteil aus dunklem Leder (die Vorlage hatte nur ein Top, das jetzt Haut ist)
    leather = spakona.gmat("cg_corset", "leather_dark", (0.9, 0.85, 0.8), 0.7)
    top = c.bone("neck_01").z - 0.085 * SC
    waist = c.bone("spine_01").z + 0.02 * SC
    cor, _, _ = spakona.ring_surface(c, "cg_corset", top, waist - 0.05 * SC, 14, 44, 0.006 * SC, 0.01 * SC, 0.0, leather, 4, 2, monotone=False)
    spakona.skin(c, cor, no_arms=True, stiff=("spine_02", 0.25))
    # Schulterriemen
    import bmesh
    for side in (-1, 1):
        bm = bmesh.new(); uv = bm.loops.layers.uv.new()
        sh = c.bone("clavicle_l" if side > 0 else "clavicle_r")
        rows = []
        for k in range(13):
            a = -math.pi / 2 + k / 12 * math.pi   # vorne -> ueber die Schulter -> hinten
            y = c.cy + math.sin(a) * 0.0  # Platzhalter
            ang = -math.pi / 2 + k / 12 * math.pi
            z0 = top + (sh.z + 0.06 * SC - top) * math.sin(k / 12 * math.pi)
            R = spakona.env(c, z0, ang if side < 0 else math.pi - ang, 0.006 * SC, no_arms=True)
            x = sh.x * 0.55 + c.cx * 0.45
            dir_y = -math.cos(k / 12 * math.pi)
            rows.append(Vector((x, c.cy + dir_y * max(R * 0.8, 0.02), z0)))
        vs = [(bm.verts.new(p - Vector((0.015 * SC, 0, 0))), bm.verts.new(p + Vector((0.015 * SC, 0, 0)))) for p in rows]
        for k in range(12):
            f = bm.faces.new((vs[k][0], vs[k][1], vs[k + 1][1], vs[k + 1][0]))
            for lp, (uu, vv) in zip(f.loops, ((0, k / 12), (1, k / 12), (1, (k + 1) / 12), (0, (k + 1) / 12))): lp[uv].uv = (uu, vv)
        st = spakona.new_obj("cg_strap", bm, [leather]); spakona.skin(c, st, no_arms=False)
    hand = c.bone("hand_r")
    spakona.build_staff(c, SC, hand)
bpy.data.objects.remove(proxy, do_unlink=True)

# --- Export: Materialdaten (fuer Unity) + Texturen + FBX/GLB ---
os.makedirs(os.path.join(OUT, "Textures"), exist_ok=True)
import re
data = {}
for mat in bpy.data.materials:
    if not mat.use_nodes or not mat.users: continue
    b = next((x for x in mat.node_tree.nodes if x.type == "BSDF_PRINCIPLED"), None)
    if b is None: continue
    color, img = [1.0, 1.0, 1.0], None
    inp = b.inputs["Base Color"]
    if inp.links:
        nd = inp.links[0].from_node
        if nd.type == "MIX":
            color = list(nd.inputs[7].default_value[:3])
            if nd.inputs[6].links: img = nd.inputs[6].links[0].from_node.image
        elif nd.type == "TEX_IMAGE": img = nd.image
    else:
        color = list(inp.default_value[:3])
    tex = None
    if img is not None:
        tex = "cg_" + re.sub(r"[^A-Za-z0-9_.-]", "_", os.path.splitext(img.name)[0]) + ".png"
        p = os.path.join(OUT, "Textures", tex)
        if not os.path.exists(p):
            img.pixels[0]; img.filepath_raw = p; img.file_format = "PNG"; img.save()
    nrm = None
    if mat.get("normal"):
        nrm = "cg_" + os.path.splitext(mat["normal"])[0] + ".png"
        p = os.path.join(OUT, "Textures", nrm)
        if not os.path.exists(p):
            im = load(mat["normal"]); im.pixels[0]; im.filepath_raw = p; im.file_format = "PNG"; im.save()
    data[mat.name] = {"color": color, "texture": tex, "normal": nrm, "clip": bool(b.inputs["Alpha"].links), "rough": float(b.inputs["Roughness"].default_value)}
json.dump(data, open(os.path.join(OUT, NAME + ".materials.json"), "w"), indent=1)
bpy.ops.object.select_all(action="DESELECT")
for o in bpy.data.objects:
    if o.type in ("MESH", "ARMATURE"): o.select_set(True)
bpy.context.view_layer.objects.active = rig
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, NAME + ".fbx"), use_selection=True, use_mesh_modifiers=True, path_mode="STRIP", embed_textures=False, add_leaf_bones=False, bake_anim=False)
bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, NAME + ".glb"), use_selection=True, export_format="GLB", export_apply=True)
print("EXPORTED", NAME)
