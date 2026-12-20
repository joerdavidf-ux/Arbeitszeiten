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
        MakeEmissive("FlameOrange", new Color(1f, 0.45f, 0.1f));
        MakeEmissive("FlameYellow", new Color(1f, 0.85f, 0.25f));
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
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
}
