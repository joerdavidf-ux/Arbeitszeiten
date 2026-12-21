using UnityEditor;
using UnityEngine;
public static class AvatarDump
{
    public static void Dump()
    {
        var imp = AssetImporter.GetAtPath("Assets/Resources/Characters/schamane.fbx") as ModelImporter;
        foreach (var h in imp.humanDescription.human) Debug.Log("MAP " + h.humanName + " <- " + h.boneName);
        Debug.Log("ARMSTRETCH " + imp.humanDescription.armStretch + " LEGSTRETCH " + imp.humanDescription.legStretch + " UPPERARMTWIST " + imp.humanDescription.upperArmTwist);
        var go = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Characters/schamane.fbx");
        foreach (var t in go.GetComponentsInChildren<Transform>())
            if (t.name == "thigh_l" || t.name == "pelvis" || t.name == "Root" || t.name == "calf_l" || t.name == "upperarm_l")
                Debug.Log("XF " + t.name + " lpos=" + t.localPosition.ToString("F3") + " lrot=" + t.localEulerAngles.ToString("F1") + " lscale=" + t.localScale.ToString("F3") + " wpos=" + t.position.ToString("F3"));
        Debug.Log("ROOT scale " + go.transform.localScale + " rot " + go.transform.localEulerAngles);
    }
}
