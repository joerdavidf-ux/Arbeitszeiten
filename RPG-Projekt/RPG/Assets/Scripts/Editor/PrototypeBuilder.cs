using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEditor.Build.Reporting;

public static class PrototypeBuilder
{
    static void Make(string name, Color c)
    {
        string path = "Assets/Resources/Mats/" + name + ".mat";
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        EditorUtility.SetDirty(m);
    }

    public static void MakeMaterials()
    {
        Directory.CreateDirectory("Assets/Resources/Mats");
        Make("Floor", new Color(0.25f, 0.27f, 0.32f));
        Make("Counter", new Color(0.55f, 0.38f, 0.22f));
        Make("Player", new Color(0.95f, 0.95f, 0.95f));
        Make("Customer", new Color(0.6f, 0.75f, 0.55f));
        Make("Red", new Color(0.9f, 0.2f, 0.2f));
        Make("Yellow", new Color(0.97f, 0.85f, 0.15f));
        Make("Blue", new Color(0.2f, 0.45f, 0.95f));
        Make("Green", new Color(0.2f, 0.8f, 0.3f));
        Make("Bun", new Color(0.86f, 0.6f, 0.25f));
        Make("Patty", new Color(0.35f, 0.18f, 0.1f));
        Make("Cream", new Color(0.98f, 0.93f, 0.8f));
        Make("White", new Color(0.97f, 0.97f, 0.97f));
        Make("Dark", new Color(0.1f, 0.1f, 0.12f));
        Make("Skin", new Color(0.95f, 0.78f, 0.62f));
        Make("Floor2", new Color(0.33f, 0.35f, 0.4f));
        Make("Wall", new Color(0.78f, 0.7f, 0.58f));
        Make("CounterTop", new Color(0.85f, 0.82f, 0.78f));
        Make("Jeans", new Color(0.18f, 0.28f, 0.55f));
        Make("Shoe", new Color(0.12f, 0.1f, 0.1f));
        Make("Purple", new Color(0.6f, 0.3f, 0.8f));
        Make("Grass", new Color(0.3f, 0.45f, 0.2f));
        Make("Dirt", new Color(0.42f, 0.32f, 0.22f));
        Make("Wood", new Color(0.3f, 0.2f, 0.12f));
        Make("Leaf", new Color(0.13f, 0.32f, 0.15f));
        Make("Leaf2", new Color(0.18f, 0.4f, 0.18f));
        Make("Stone", new Color(0.45f, 0.45f, 0.43f));
        Make("Tipi", new Color(0.82f, 0.72f, 0.52f));
        Make("TipiRed", new Color(0.62f, 0.28f, 0.18f));
        Make("TipiBlue", new Color(0.25f, 0.4f, 0.55f));
        Make("TipiBand", new Color(0.35f, 0.22f, 0.14f));
        Make("Straw", new Color(0.82f, 0.7f, 0.35f));
        Make("Fur", new Color(0.5f, 0.32f, 0.18f));
        Make("Tent", new Color(1f, 1f, 1f));
        Make("Water", new Color(0.1f, 0.17f, 0.18f));
        Make("Mountain", new Color(0.42f, 0.44f, 0.46f));
        Make("Snow", new Color(0.92f, 0.94f, 0.97f));
        MakeEmissive("FlameOrange", new Color(1f, 0.45f, 0.1f));
        MakeEmissive("FlameYellow", new Color(1f, 0.85f, 0.25f));
        // Realistische PBR-Texturen (Poly Haven, CC0)
        Tex("Grass", "grass", 26f, new Color(0.85f, 0.95f, 0.8f));
        Tex("Dirt", "mud", 12f, Color.white);
        Tex("Tipi", "hide", 3f, new Color(0.92f, 0.82f, 0.64f));
        Tex("TipiRed", "hide", 3f, new Color(0.72f, 0.38f, 0.28f));
        Tex("TipiBlue", "hide", 3f, new Color(0.45f, 0.58f, 0.68f));
        Tex("Wood", "bark", 2f, Color.white);
        Tex("Stone", "rock", 2f, Color.white);
        Tex("Straw", "thatch", 2f, Color.white);
        Tex("Counter", "planks", 2f, Color.white);
        // Partikel fuer Feuer, Funken und Rauch (eigene Texturen aus Blender/make_textures.py)
        Particle("FxFlame", "fx_flame", true);
        Particle("FxSpark", "fx_spark", true);
        Particle("FxSmoke", "fx_smoke", false);
        MakeEmissive("Embers", new Color(1f, 0.32f, 0.06f));
        Tex("Tent", "tent", 1f, Color.white);
        {   // Landschafts-Material (URP Terrain) und Normalmaps der Bodenschichten
            string tp = "Assets/Resources/Mats/TerrainLit.mat";
            var tm = AssetDatabase.LoadAssetAtPath<Material>(tp);
            if (tm == null) { tm = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit")); AssetDatabase.CreateAsset(tm, tp); }
            foreach (var n in new[] { "grass", "mud", "rock", "ground" })
            {
                var ni = AssetImporter.GetAtPath("Assets/Resources/Tex/" + n + "_n.jpg") as TextureImporter;
                if (ni != null && ni.textureType != TextureImporterType.NormalMap) { ni.textureType = TextureImporterType.NormalMap; ni.SaveAndReimport(); }
            }
        }
        Tex("Mountain", "rock", 6f, new Color(0.62f, 0.64f, 0.68f));
        { var w = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Mats/Water.mat"); w.SetFloat("_Smoothness", 0.93f); w.SetFloat("_Metallic", 0.1f); EditorUtility.SetDirty(w); }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    static void Tex(string mat, string tex, float tiling, Color tint)
    {
        string dir = "Assets/Resources/Tex/";
        foreach (var suf in new[] { "d", "n" })
        {
            string tp = dir + tex + "_" + suf + ".jpg";
            var imp = AssetImporter.GetAtPath(tp) as TextureImporter;
            if (imp == null) { AssetDatabase.ImportAsset(tp); imp = AssetImporter.GetAtPath(tp) as TextureImporter; }
            if (imp == null) return;
            imp.textureType = suf == "n" ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.maxTextureSize = 1024; imp.anisoLevel = 8;
            imp.SaveAndReimport();
        }
        var m = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Mats/" + mat + ".mat");
        var d = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + tex + "_d.jpg");
        var n = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + tex + "_n.jpg");
        m.SetTexture("_BaseMap", d); m.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
        m.SetColor("_BaseColor", tint); m.color = tint;
        if (n) { m.SetTexture("_BumpMap", n); m.SetTextureScale("_BumpMap", new Vector2(tiling, tiling)); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_BumpScale", 1f); }
        m.SetFloat("_Smoothness", 0.15f);
        EditorUtility.SetDirty(m);
    }

    static void Particle(string name, string tex, bool additive)
    {
        string path = "Assets/Resources/Mats/" + name + ".mat";
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        string tp = "Assets/Resources/Tex/" + tex + ".png";
        AssetDatabase.ImportAsset(tp);
        var imp = AssetImporter.GetAtPath(tp) as TextureImporter;
        if (imp != null) { imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport(); }
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tp));
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", additive ? 2f : 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", additive ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
    }

    static void MakeEmissive(string name, Color c)
    {
        Make(name, c);
        var m = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Mats/" + name + ".mat");
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", c * 2.5f);
        EditorUtility.SetDirty(m);
    }

    public static void BuildWebGL()
    {
        MakeMaterials();
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
        var nbt = UnityEditor.Build.NamedBuildTarget.WebGL;
        PlayerSettings.SetIl2CppCodeGeneration(nbt, UnityEditor.Build.Il2CppCodeGeneration.OptimizeSize);
        PlayerSettings.SetManagedStrippingLevel(nbt, ManagedStrippingLevel.High);
        PlayerSettings.SetIl2CppCompilerConfiguration(nbt, Il2CppCompilerConfiguration.Release);
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.None;
        PlayerSettings.stripEngineCode = true;
        PlayerSettings.productName = "Schamanen-Prototyp";
        var opts = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/SampleScene.unity" },
            locationPathName = "Builds/WebGL",
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        };
        var rep = BuildPipeline.BuildPlayer(opts);
        if (rep.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    public static void BuildWindows()
    {
        MakeMaterials();
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 });
        PlayerSettings.productName = "Schamanen-Prototyp";
        var opts = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/SampleScene.unity" },
            locationPathName = "Builds/Windows/Schamanen-Prototyp.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };
        var rep = BuildPipeline.BuildPlayer(opts);
        if (rep.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
    }
}
