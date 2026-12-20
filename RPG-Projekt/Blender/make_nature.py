"""Laedt Naturmodelle von Poly Haven (CC0) und exportiert sie als FBX + materials.json fuer Unity.
Aufruf: python3 make_nature.py   (laedt) und danach: blender45 -b --python make_nature.py -- <ordner>  (konvertiert)"""
import os, sys, json, re
OUT = "/home/user/Arbeitszeiten/RPG-Projekt/RPG/Assets/Resources/Nature"
MODELS = ["pine_tree_01", "fir_tree_01", "fir_sapling_medium", "pine_sapling_small", "fern_02", "tree_stump_01",
          "rock_moss_set_01", "rock_moss_set_02", "dead_tree_trunk", "stone_fire_pit", "wooden_barrels_01", "wild_rooibos_bush"]

def download(tmp):
    import urllib.request
    def get(u): return urllib.request.urlopen(urllib.request.Request(u, headers={"User-Agent": "unity-proto"}), timeout=120).read()
    for m in MODELS:
        d = os.path.join(tmp, m); os.makedirs(d, exist_ok=True)
        info = json.loads(get("https://api.polyhaven.com/files/" + m))
        g = info["gltf"]["1k"]["gltf"]
        open(os.path.join(d, m + ".gltf"), "wb").write(get(g["url"]))
        for rel, v in g.get("include", {}).items():
            p = os.path.join(d, rel); os.makedirs(os.path.dirname(p), exist_ok=True)
            open(p, "wb").write(get(v["url"]))
        print("geladen", m)

def convert(tmp):
    import bpy
    os.makedirs(OUT + "/Textures", exist_ok=True)
    only = os.environ.get("ONLY", "").split(",") if os.environ.get("ONLY") else None
    for m in sorted(os.listdir(tmp)):
        if only and m not in only: continue
        gl = os.path.join(tmp, m, m + ".gltf")
        if not os.path.exists(gl): continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.gltf(filepath=gl)
        data = {}
        for mat in bpy.data.materials:
            if not mat.use_nodes: continue
            b = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
            if b is None: continue
            def img_of(sock):
                if not sock.links: return None
                n = sock.links[0].from_node
                while n.type != "TEX_IMAGE":
                    ins = [i for i in n.inputs if i.links]
                    if not ins: return None
                    n = ins[0].links[0].from_node
                return n.image
            def save(img, suffix):
                if img is None: return None
                fn = "%s_%s%s.png" % (m, re.sub(r"[^A-Za-z0-9]", "", mat.name), suffix)
                p = os.path.join(OUT, "Textures", fn)
                img.filepath_raw = p; img.file_format = "PNG"; img.save()
                return fn
            tex = save(img_of(b.inputs["Base Color"]), "_d")
            nor = save(img_of(b.inputs["Normal"]), "_n")
            col = list(b.inputs["Base Color"].default_value[:3]) if not b.inputs["Base Color"].links else [1, 1, 1]
            newname = m + "__" + re.sub(r"[^A-Za-z0-9]", "", mat.name)
            data[newname] = {"color": col, "texture": tex, "normal": nor, "clip": bool(b.inputs["Alpha"].links), "rough": float(b.inputs["Roughness"].default_value)}
            mat.name = newname
        json.dump(data, open(os.path.join(OUT, m + ".materials.json"), "w"), indent=1)
        # zu schwere Modelle (Millionen Dreiecke) auf spielbare Groesse reduzieren
        meshes = [o for o in bpy.data.objects if o.type == "MESH"]
        total = sum(len(o.data.polygons) for o in meshes)
        if total > 40000:
            ratio = 40000.0 / total
            for o in meshes:
                bpy.context.view_layer.objects.active = o
                md = o.modifiers.new("dec", "DECIMATE"); md.ratio = ratio
                bpy.ops.object.modifier_apply(modifier="dec")
            print("reduziert", m, total, "->", sum(len(o.data.polygons) for o in meshes))
        bpy.ops.object.select_all(action="SELECT")
        bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, m + ".fbx"), use_selection=False, path_mode="STRIP", embed_textures=False,
                                 apply_scale_options="FBX_SCALE_ALL", use_mesh_modifiers=True)
        print("exportiert", m, list(data))

if __name__ == "__main__":
    if "--" in sys.argv:
        convert(sys.argv[sys.argv.index("--") + 1])
    else:
        download(sys.argv[1] if len(sys.argv) > 1 else "/tmp/claude-0/s/158353511030/scratchpad/nature")
