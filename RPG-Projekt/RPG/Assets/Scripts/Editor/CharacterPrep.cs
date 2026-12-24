using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Baut aus den Blender-Materialdaten (*.materials.json) saubere URP-Materialien fuer die importierten Figuren.
public static class CharacterPrep
{
    static string Dir = "Assets/Resources/Characters";

    [System.Serializable] class Entry { public float[] color; public string texture, normal; public bool clip; public float rough; }

    static Dictionary<string, Entry> Parse(string json)
    {
        // einfache, handgeschriebene JSON-Zerlegung (Unitys JsonUtility kann keine Dictionaries)
        var res = new Dictionary<string, Entry>();
        var root = MiniJson.Parse(json) as Dictionary<string, object>;
        foreach (var kv in root)
        {
            var d = kv.Value as Dictionary<string, object>;
            var e = new Entry();
            var c = d["color"] as List<object>;
            e.color = new[] { System.Convert.ToSingle(c[0]), System.Convert.ToSingle(c[1]), System.Convert.ToSingle(c[2]) };
            e.texture = d["texture"] as string;
            e.normal = d.ContainsKey("normal") ? d["normal"] as string : null;
            e.clip = d["clip"] is bool b && b;
            e.rough = System.Convert.ToSingle(d["rough"]);
            res[kv.Key] = e;
        }
        return res;
    }

    static AnimationClip Clip(string fbx)
    {
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbx)) if (o is AnimationClip c && !c.name.StartsWith("__preview__")) return c;
        Debug.LogWarning("Clip fehlt: " + fbx); return null;
    }

    static void MakeController(string g)
    {
        string dir = "Assets/Resources/Anim/";
        var idle = Clip(dir + "Human" + g + "@Idle01.fbx");
        var walk = Clip(dir + "Human" + g + "@Walk01_Forward.fbx");
        var run = Clip(dir + "Human" + g + "@Run01_Forward.fbx");
        if (idle == null || walk == null || run == null) return;
        string path = dir + "Locomotion_" + g + ".controller";
        AssetDatabase.DeleteAsset(path);
        var c = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(path);
        c.AddParameter("Speed", AnimatorControllerParameterType.Float);
        UnityEditor.Animations.BlendTree bt;
        var st = c.CreateBlendTreeInController("Move", out bt);
        bt.blendParameter = "Speed"; bt.useAutomaticThresholds = false;
        bt.AddChild(idle, 0f); bt.AddChild(walk, 2f); bt.AddChild(run, 5f);
        c.layers[0].stateMachine.defaultState = st;
        EditorUtility.SetDirty(c);
        Debug.Log("CONTROLLER " + path);
    }

    public static void Process()
    {
        if (Directory.Exists("Assets/Resources/Anim")) { AssetDatabase.Refresh(); MakeController("M"); MakeController("F"); AssetDatabase.SaveAssets(); }
        foreach (var d in new[] { "Assets/Resources/Characters", "Assets/Resources/CharactersLic", "Assets/Resources/Nature" }) { Dir = d; ProcessDir(); }
    }

    static void ProcessDir()
    {
        if (!Directory.Exists(Dir)) return;
        Directory.CreateDirectory(Dir + "/Materials");
        AssetDatabase.Refresh();
        foreach (var jsonPath in Directory.GetFiles(Dir, "*.materials.json"))
        {
            string model = Path.GetFileName(jsonPath).Replace(".materials.json", "");
            string fbx = Dir + "/" + model + ".fbx";
            var entries = Parse(File.ReadAllText(jsonPath));
            // Erst alle Textur-Einstellungen (ein Reimport hier verwirft sonst die Material-Zuordnungen des Modells)
            foreach (var e0 in entries.Values)
            {
                if (e0.clip && !string.IsNullOrEmpty(e0.texture))
                {
                    var ti0 = AssetImporter.GetAtPath(Dir + "/Textures/" + e0.texture) as TextureImporter;
                    if (ti0 != null && (!ti0.mipMapsPreserveCoverage || !ti0.alphaIsTransparency))
                    { ti0.alphaIsTransparency = true; ti0.mipMapsPreserveCoverage = true; ti0.alphaTestReferenceValue = 0.4f; ti0.SaveAndReimport(); }
                }
                if (!string.IsNullOrEmpty(e0.normal))
                {
                    var ni0 = AssetImporter.GetAtPath(Dir + "/Textures/" + e0.normal) as TextureImporter;
                    if (ni0 != null && ni0.textureType != TextureImporterType.NormalMap) { ni0.textureType = TextureImporterType.NormalMap; ni0.SaveAndReimport(); }
                }
            }
            var imp = AssetImporter.GetAtPath(fbx) as ModelImporter;
            if (imp == null) { Debug.LogWarning("Kein FBX: " + fbx); continue; }
            imp.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnModelNameAndMaterialName, ModelImporterMaterialSearch.Local);
            foreach (var kv in entries)
            {
                var e = kv.Value;
                string matPath = Dir + "/Materials/" + kv.Key.Replace(".", "_") + ".mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
                var col = new Color(e.color[0], e.color[1], e.color[2], 1f);
                mat.SetColor("_BaseColor", col);
                mat.SetFloat("_Smoothness", Mathf.Clamp01(1f - e.rough) * 0.6f);
                mat.SetFloat("_Metallic", 0f);
                mat.SetTexture("_BaseMap", null);
                if (!string.IsNullOrEmpty(e.texture))
                {
                    if (e.clip)
                    {   // Transparente Straehnen (Fell, Haare, Fransen): Abdeckung in allen Mipmap-Stufen erhalten, sonst werden sie blockig
                        var ti = AssetImporter.GetAtPath(Dir + "/Textures/" + e.texture) as TextureImporter;
                        if (ti != null && (!ti.mipMapsPreserveCoverage || !ti.alphaIsTransparency))
                        {
                            ti.alphaIsTransparency = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.4f;
                            ti.SaveAndReimport();
                        }
                    }
                    var t = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Textures/" + e.texture);
                    if (t != null) mat.SetTexture("_BaseMap", t); else Debug.LogWarning("Textur fehlt: " + e.texture);
                }
                mat.SetTexture("_BumpMap", null);
                if (!string.IsNullOrEmpty(e.normal))
                {
                    string np = Dir + "/Textures/" + e.normal;
                    var ni = AssetImporter.GetAtPath(np) as TextureImporter;
                    if (ni != null && ni.textureType != TextureImporterType.NormalMap) { ni.textureType = TextureImporterType.NormalMap; ni.SaveAndReimport(); }
                    var nt = AssetDatabase.LoadAssetAtPath<Texture2D>(np);
                    if (nt != null) { mat.SetTexture("_BumpMap", nt); mat.EnableKeyword("_NORMALMAP"); }
                }
                if (e.clip)
                {
                    mat.SetFloat("_AlphaClip", 1f); mat.SetFloat("_Cutoff", 0.4f);
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                    mat.EnableKeyword("_ALPHATEST_ON");
                    mat.SetFloat("_Cull", 0f);   // zweiseitig (Haare)
                }
                EditorUtility.SetDirty(mat);
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), mat);
            }
            if (Dir.Contains("Characters"))
            {
                imp.animationType = ModelImporterAnimationType.Human;
                imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                imp.importAnimation = false;
            }
            imp.SaveAndReimport();
            if (Dir.Contains("Characters"))
            {
                bool ok = false;
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbx)) if (o is Avatar av) ok = av.isValid && av.isHuman;
                Debug.Log("AVATAR " + model + " humanoid=" + ok);
            }
            Debug.Log("PREP " + model + " " + entries.Count + " Materialien");
        }
        AssetDatabase.SaveAssets();
    }
}

// Minimaler JSON-Leser (Objekte, Listen, Zahlen, Strings, true/false/null).
static class MiniJson
{
    public static object Parse(string s) { int i = 0; return Val(s, ref i); }
    static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
    static object Val(string s, ref int i)
    {
        Ws(s, ref i);
        char c = s[i];
        if (c == '{')
        {
            i++; var d = new Dictionary<string, object>();
            Ws(s, ref i);
            if (s[i] == '}') { i++; return d; }
            while (true)
            {
                Ws(s, ref i); var k = (string)Val(s, ref i); Ws(s, ref i); i++;   // ':'
                d[k] = Val(s, ref i); Ws(s, ref i);
                if (s[i] == ',') { i++; continue; }
                i++; return d;
            }
        }
        if (c == '[')
        {
            i++; var l = new List<object>();
            Ws(s, ref i);
            if (s[i] == ']') { i++; return l; }
            while (true)
            {
                l.Add(Val(s, ref i)); Ws(s, ref i);
                if (s[i] == ',') { i++; continue; }
                i++; return l;
            }
        }
        if (c == '"')
        {
            i++; int st = i;
            while (s[i] != '"') { if (s[i] == '\\') i++; i++; }
            var r = s.Substring(st, i - st); i++; return r;
        }
        int e = i;
        while (e < s.Length && ",]} \n\r\t".IndexOf(s[e]) < 0) e++;
        var tok = s.Substring(i, e - i); i = e;
        if (tok == "true") return true;
        if (tok == "false") return false;
        if (tok == "null") return null;
        return double.Parse(tok, System.Globalization.CultureInfo.InvariantCulture);
    }
}
