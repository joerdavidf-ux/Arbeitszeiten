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
    "gast_a": dict(gender=1.0, age=0.6,  weight=0.4,  muscle=0.5, height=0.55, clothes=["male_casualsuit01", "shoes02"], hair="short03", skin="middleage_african_male"),
    "gast_b": dict(gender=0.0, age=0.5,  weight=0.5,  muscle=0.4, height=0.45, clothes=["female_casualsuit01", "shoes06"], hair="bob01", skin="young_caucasian_female"),
}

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
    return base, rig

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
