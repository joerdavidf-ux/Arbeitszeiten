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

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "Exports")

# gender: 0=weiblich 1=maennlich, age: 0..1 (0.5 = 25 Jahre, 1 = 90), weight/muscle/height 0..1
CHARACTERS = {
    "koch":   dict(gender=1.0, age=0.55, weight=0.55, muscle=0.5, height=0.5, clothes=["male_worksuit01", "shoes04"], hair="short01", skin="young_caucasian_male"),
    "schamane":  dict(gender=1.0, age=0.6, weight=0.45, muscle=0.6, height=0.6, clothes=["elvs_crude_t-shirt_male", "toigo_wool_pants"], hair="braid01", skin="middleage_caucasian_male", gear=["staff", "necklace"],
                      tint={"elvs_crude_t-shirt_male": (0.62, 0.5, 0.36), "toigo_wool_pants": (0.3, 0.24, 0.18)}),
    "schamanin": dict(gender=0.0, age=0.5, weight=0.4, muscle=0.5, height=0.5, clothes=["toigo_bodice-style_top", "toigo_wool_pants"], hair="braid01", skin="young_caucasian_female", gear=["staff", "necklace"],
                      tint={"toigo_bodice-style_top": (0.18, 0.15, 0.14), "toigo_wool_pants": (0.3, 0.24, 0.18)}),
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

def _group_center(rig, bone_name):
    """Mittelpunkt der Koerperteile, die an einem Knochen haengen (stimmt mit dem sichtbaren Mesh ueberein)."""
    base = next(o for o in bpy.data.objects if o.type == "MESH" and o.parent == rig and "." not in o.name)
    gi = base.vertex_groups[bone_name].index
    pts = [base.matrix_world @ v.co for v in base.data.vertices if any(g.group == gi and g.weight > 0.5 for g in v.groups)]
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
    bpy.ops.mesh.primitive_cylinder_add(radius=0.017, depth=1.75, location=(hand.x, hand.y, 0.875))
    st = bpy.context.active_object; st.data.materials.append(wood); parts.append(st)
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
    _bone_parent(neck_obj, rig, "neck_01")
    return neck_obj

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
    base = HumanService.create_human(mask_helpers=True, detailed_helpers=False, extra_vertex_groups=False, feet_on_ground=True, scale=0.1, macro_detail_dict=macro)
    base.name = name
    skin = find_skin(spec["skin"])
    if skin:
        HumanService.set_character_skin(skin, base, skin_type="GAMEENGINE")
    rig = HumanService.add_builtin_rig(base, "game_engine")
    for c in spec["clothes"]:
        HumanService.add_mhclo_asset(find("clothes", c), base, asset_type="Clothes", material_type="GAMEENGINE")
    HumanService.add_mhclo_asset(find("hair", spec["hair"]), base, asset_type="Hair", material_type="GAMEENGINE")
    HumanService.add_mhclo_asset(find("eyes", "low-poly"), base, asset_type="Eyes", material_type="GAMEENGINE")
    for g in spec.get("gear", []):
        {"staff": add_staff, "necklace": add_necklace}[g](rig)
    for o in bpy.data.objects:
        if o.type == "MESH":
            for cname, col in spec.get("tint", {}).items():
                if o.name.endswith(cname):
                    tint_material(o, col)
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

def export(name, rig):
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in bpy.data.objects:
        if o.type in ("MESH", "ARMATURE"):
            o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, use_mesh_modifiers=True, path_mode="COPY", embed_textures=True, add_leaf_bones=False, bake_anim=False)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + ".glb"), use_selection=True, export_format="GLB", export_apply=True)

if __name__ == "__main__":
    names = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else list(CHARACTERS)
    for n in names:
        base, rig = build(n, CHARACTERS[n])
        export(n, rig)
        print("EXPORTED", n)
