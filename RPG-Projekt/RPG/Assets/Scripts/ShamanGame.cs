using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Schamanen-Prototyp: Charaktererstellung -> Schamanenlager (Startgebiet).
// Alles (Lager, Figuren, Oberflaeche) wird zur Laufzeit gebaut, es sind keine Szenenobjekte noetig.
public class ShamanGame : MonoBehaviour
{
    enum State { Creator, Camp }

    // ---------- Einstellungen ----------
    static readonly int[] StageLevels = { 1, 7, 15, 25 };                     // ab diesem Level gilt die Lebensphase
    static readonly string[] StageSuffix = { "_kind", "_heranwachsend", "_teen", "" };
    // Koerpergroesse je Stufe relativ zum Erwachsenen (Kind, Heranwachsender, Teenager, Erwachsener)
    static readonly float[] StageHeight = { 0.25f, 0.5f, 0.75f, 1.0f };
    const float AdultHeadHeight = 1.686f;   // Kopf-Knochen des Erwachsenen (m)
    static readonly string[] StageNames = { "Kind", "Heranwachsender", "Teenager", "Erwachsener" };
    const float ModelYaw = 0f;           // falls das Modell falsch herum steht
    const float CampRadius = 18f;
    const int XpPerLevel = 40;

    State state = State.Creator;
    string playerName = "Aska";
    bool female = true;
    int level = 1, xp = 0;
    int previewLevel = 1;

    // Figur
    GameObject figure;
    Transform figureRoot;
    int figureStage = -1;
    readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
    readonly Dictionary<Transform, Quaternion> restLocal = new Dictionary<Transform, Quaternion>();
    float walkPhase, walkAmount;
    Animator anim;   // echte Animation (Humanoid) statt selbstgebauter Beinbewegung
    Vector3 velocity;

    // Lager
    GameObject campRoot, creatorRoot;
    Transform fireLight;
    readonly List<Transform> flames = new List<Transform>();
    Transform elder, dummy, squirrel;
    bool squirrelTamed, elderTalked;
    float scoutTimer; Vector3 scoutTarget;
    float dummyHit;

    // Dialog
    int dialogStep = -1;
    string[] dialogLines;
    string message = ""; float messageTimer;
    string hint = "";

    // Inventar & Kamera
    readonly Dictionary<string, int> inventory = new Dictionary<string, int>();
    bool debugWalk; bool invOpen; bool menuOpen; float camZoom = 1f, camYaw;
    static readonly Vector3 HerbSpot = new Vector3(-3f, 0, -6.8f);
    void AddItem(string n, int c = 1) { inventory[n] = (inventory.TryGetValue(n, out var v) ? v : 0) + c; Say("+ " + c + "x " + n, 1.6f); }
    void InitInventory() { inventory.Clear(); inventory["Schamanenstab"] = 1; inventory["Knochenkette"] = 1; inventory["Pelzmantel"] = 1; inventory["Wasserschlauch"] = 1; }
    int story;   // merkt sich Antworten im Gespraech (beeinflusst den Verlauf)
    GUIStyle big, mid, small, btn, field;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { new GameObject("ShamanGame").AddComponent<ShamanGame>(); }

    // ---------- Helfer ----------
    static Material Mat(string n) { return Resources.Load<Material>("Mats/" + n); }

    static GameObject P(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, string mat, Vector3? euler = null)
    {
        var g = GameObject.CreatePrimitive(t);
        var c = g.GetComponent<Collider>(); if (c) Destroy(c);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        if (euler.HasValue) g.transform.localRotation = Quaternion.Euler(euler.Value);
        var m = Mat(mat); if (m) g.GetComponent<Renderer>().sharedMaterial = m;
        return g;
    }

    // Echter Kegel (Zelte, Tannen) als eigenes Mesh.
    static GameObject Cone(Transform parent, Vector3 pos, float rBottom, float rTop, float height, string mat, int seg = 24)
    {
        var g = new GameObject("Kegel");
        g.transform.SetParent(parent, false); g.transform.localPosition = pos;
        var v = new Vector3[seg * 2]; var tri = new List<int>();
        for (int i = 0; i < seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f;
            v[i] = new Vector3(Mathf.Cos(a) * rBottom, 0, Mathf.Sin(a) * rBottom);
            v[seg + i] = new Vector3(Mathf.Cos(a) * rTop, height, Mathf.Sin(a) * rTop);
        }
        for (int i = 0; i < seg; i++)
        {
            int n = (i + 1) % seg;
            tri.AddRange(new[] { i, seg + i, n, n, seg + i, seg + n });
        }
        var m = new Mesh { vertices = v, triangles = tri.ToArray() };
        m.RecalculateNormals(); m.RecalculateBounds();
        g.AddComponent<MeshFilter>().sharedMesh = m;
        var r = g.AddComponent<MeshRenderer>();
        var mt = Mat(mat); if (mt) r.sharedMaterial = mt;
        return g;
    }

    static Transform FindDeep(Transform t, string n)
    {
        if (t.name == n) return t;
        foreach (Transform c in t) { var r = FindDeep(c, n); if (r) return r; }
        return null;
    }

    static int StageFor(int lvl)
    {
        int s = 0;
        for (int i = 0; i < StageLevels.Length; i++) if (lvl >= StageLevels[i]) s = i;
        return s;
    }

    string ModelName(int stage) { return (female ? "schamanin" : "schamane") + StageSuffix[stage]; }

    // Haengt die Kevin-Iglesias-Animationen (Idle/Walk/Run) an ein Humanoid-Modell. Gibt null zurueck, wenn nicht moeglich.
    static Animator SetupAnimator(GameObject model, bool fem)
    {
        var a = model.GetComponent<Animator>();
        var ctrl = Resources.Load<RuntimeAnimatorController>("Anim/Locomotion_" + (fem ? "F" : "M"));
        if (a == null || ctrl == null || a.avatar == null || !a.avatar.isValid || !a.avatar.isHuman) return null;
        a.runtimeAnimatorController = ctrl;
        a.applyRootMotion = false;
        a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        return a;
    }

    // ---------- Figur laden ----------
    void SpawnFigure(Transform parent, Vector3 pos, int stage, bool animated)
    {
        if (figure) Destroy(figure);
        bones.Clear(); restLocal.Clear();
        var prefab = Resources.Load<GameObject>("Characters/" + ModelName(stage));
        if (prefab == null) { Debug.LogError("Modell fehlt: " + ModelName(stage)); return; }
        figure = new GameObject("Figur");
        figure.transform.SetParent(parent, false);
        figure.transform.position = pos;
        var model = Instantiate(prefab, figure.transform);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.Euler(0, ModelYaw, 0);
        // Blickrichtung des Modells aus den Fuessen bestimmen (Fussspitze zeigt nach vorn)
        // und das Modell so drehen, dass es nach +Z (Laufrichtung der Figur) schaut.
        {
            var foot = FindDeep(model.transform, "foot_l"); var ball = FindDeep(model.transform, "ball_l");
            if (foot && ball)
            {
                var d = ball.position - foot.position; d.y = 0;
                if (d.sqrMagnitude > 1e-6f)
                    model.transform.rotation = Quaternion.FromToRotation(d.normalized, figure.transform.forward) * model.transform.rotation;
            }
        }
        figureRoot = model.transform;
        figureStage = stage;
        anim = SetupAnimator(model, female);
        foreach (var n in new[] { "thigh_l", "thigh_r", "calf_l", "calf_r", "upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r", "spine_02", "head" })
        {
            var b = FindDeep(figureRoot, n);
            if (b) { bones[n] = b; restLocal[b] = b.localRotation; }
        }
        {   // Figur proportional auf die Zielgroesse bringen (Modell ist je Stufe unterschiedlich gross)
            var hb = FindDeep(model.transform, "head");
            if (hb)
            {
                float cur = hb.position.y - figure.transform.position.y;
                if (cur > 0.05f) model.transform.localScale = Vector3.one * (StageHeight[stage] * AdultHeadHeight / cur);
            }
        }
        SetupStaff(model.transform);
        foreach (var r in figure.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; }
    }

    // ---------- Stab: wird nicht mehr mit der Hand verformt, sondern aufrecht gehalten ----------
    Transform staffHolder, staffHand; float staffRestY;
    void SetupStaff(Transform model)
    {
        staffHolder = null; staffHand = null;
        SkinnedMeshRenderer smr = null;
        foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.name.ToLower().Contains("staff")) { smr = r; break; }
        var hand = FindDeep(model, "hand_r");
        if (smr == null || hand == null) return;
        var sk = smr.transform;
        var pivotLocal = sk.InverseTransformPoint(hand.position);
        var mesh = smr.sharedMesh; var mats = smr.sharedMaterials;
        smr.enabled = false;
        staffHolder = new GameObject("StabHalter").transform;
        staffHolder.SetParent(figure.transform, false);
        var vis = new GameObject("Stab");
        vis.transform.SetParent(staffHolder, false);
        vis.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = vis.AddComponent<MeshRenderer>(); mr.sharedMaterials = mats;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        var ls = sk.lossyScale;
        vis.transform.localScale = ls;
        vis.transform.rotation = sk.rotation;       // wie im Modell
        staffHolder.position = hand.position;
        staffHolder.rotation = model.rotation;       // Halter richtet sich am Modell aus
        vis.transform.rotation = sk.rotation;
        vis.transform.position = hand.position;
        vis.transform.position -= vis.transform.rotation * Vector3.Scale(pivotLocal, ls);
        staffHand = hand; staffRestY = hand.position.y - figure.transform.position.y;
    }

    void LateUpdate()
    {
        if (staffHolder == null || staffHand == null || figure == null) return;
        float run = Mathf.Clamp01(velocity.magnitude / 5f);
        float tilt = Mathf.Lerp(6f, 16f, run);
        var hp = staffHand.position;
        float y = figure.transform.position.y + Mathf.Lerp(staffRestY, hp.y - figure.transform.position.y, 0.3f);
        staffHolder.position = new Vector3(hp.x, y, hp.z);
        staffHolder.rotation = Quaternion.AngleAxis(tilt, figure.transform.right) * figureRoot.rotation;
    }

    // Dreht einen Knochen um die Querachse der Figur (Welt), relativ zur Ruhepose.
    void Swing(string bone, float angle)
    {
        if (!bones.TryGetValue(bone, out var b)) return;
        var parent = b.parent;
        var worldRest = parent.rotation * restLocal[b];
        var axis = figure.transform.right;
        var target = Quaternion.AngleAxis(angle, axis) * worldRest;
        b.localRotation = Quaternion.Inverse(parent.rotation) * target;
    }

    void AnimateWalk()
    {
        if (!figure) return;
        if (anim != null)
        {
            float target = (dialogStep >= 0 || invOpen || state == State.Creator) ? 0f : velocity.magnitude;
            if (debugWalk) target = 2f;
            anim.SetFloat("Speed", target, 0.12f, Time.deltaTime);
            return;
        }
        // Die Haut dieses Modells verformt sich ca. 2,5-fach staerker als der Knochen -> kleine Winkel (in Blender geprueft)
        float a = Mathf.Sin(walkPhase) * 12f * walkAmount;
        Swing("thigh_l", a); Swing("thigh_r", -a);
        Swing("calf_l", Mathf.Max(0, -Mathf.Sin(walkPhase)) * 14f * walkAmount);
        Swing("calf_r", Mathf.Max(0, Mathf.Sin(walkPhase)) * 14f * walkAmount);
        Swing("upperarm_l", -a * 0.6f); Swing("upperarm_r", a * 0.6f);
        figureRoot.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(walkPhase)) * 0.04f * walkAmount, 0);
    }

    // ---------- Start ----------
    void Start()
    {
        QualitySettings.SetQualityLevel(0, true);
        var cam = Camera.main;
        if (cam == null) { cam = new GameObject("Cam").AddComponent<Camera>(); cam.tag = "MainCamera"; }
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.fieldOfView = 55;
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) l.gameObject.SetActive(false);
        var sun = new GameObject("Sonne").AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1.1f; sun.color = new Color(1f, 0.93f, 0.8f);
        sun.transform.rotation = Quaternion.Euler(50, -35, 0); sun.shadows = LightShadows.Soft;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.5f);
        BuildCreator();
    }

    // ---------- Charaktererstellung ----------
    void BuildCreator()
    {
        state = State.Creator;
        if (campRoot) campRoot.SetActive(false);
        if (creatorRoot == null)
        {
            creatorRoot = new GameObject("Creator");
            P(PrimitiveType.Cylinder, creatorRoot.transform, new Vector3(0, -0.1f, 0), new Vector3(5, 0.1f, 5), "Dirt");
            for (int i = 0; i < 14; i++)   // Baumkulisse
            {
                float a = i / 14f * Mathf.PI * 2f;
                Tree(creatorRoot.transform, new Vector3(Mathf.Cos(a) * 7.5f, 0, Mathf.Sin(a) * 7.5f), 1f + (i % 3) * 0.25f);
            }
            var l = new GameObject("Feuer").AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(1f, 0.6f, 0.3f); l.range = 9; l.intensity = 2.5f;
            l.transform.SetParent(creatorRoot.transform, false); l.transform.localPosition = new Vector3(-2.2f, 1f, 1.5f);
            P(PrimitiveType.Sphere, creatorRoot.transform, new Vector3(-2.2f, 0.3f, 1.5f), new Vector3(0.35f, 0.5f, 0.35f), "FlameOrange");
        }
        creatorRoot.SetActive(true);
        RenderSettings.fog = true; RenderSettings.fogColor = new Color(0.18f, 0.25f, 0.22f); RenderSettings.fogDensity = 0.03f;
        Camera.main.backgroundColor = new Color(0.18f, 0.25f, 0.22f);
        RespawnPreview();
    }

    void RespawnPreview()
    {
        SpawnFigure(creatorRoot.transform, Vector3.zero, StageFor(previewLevel), false);
    }

    void UpdateCreator()
    {
        var cam = Camera.main;
        cam.transform.position = new Vector3(0, 1.3f, -3.4f);
        cam.transform.LookAt(new Vector3(0, 0.95f, 0));
        if (figure) figure.transform.Rotate(0, 18f * Time.deltaTime, 0);
    }

    string startError = "";
    void StartCamp()
    {
        try { StartCampInner(); }
        catch (System.Exception e) { startError = e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace; Debug.LogError(e); state = State.Creator; }
    }

    void StartCampInner()
    {
        level = previewLevel; xp = 0; InitInventory();
        if (creatorRoot) creatorRoot.SetActive(false);
        if (campRoot == null) BuildCamp(); else campRoot.SetActive(true);
        state = State.Camp;
        RenderSettings.fog = true; RenderSettings.fogColor = new Color(0.62f, 0.72f, 0.7f); RenderSettings.fogDensity = 0.012f;
        Camera.main.backgroundColor = new Color(0.62f, 0.75f, 0.85f);
        SpawnFigure(campRoot.transform, new Vector3(0, 0, -6), StageFor(level), true);
        Say("Willkommen im Schamanenlager, " + playerName + "!", 4f);
    }

    // ---------- Lager bauen ----------
    // Stellt ein Naturmodell (Resources/Nature) auf den Boden und skaliert es auf die gewuenschte Hoehe (oder Breite).
    GameObject NatFit(string name, Transform parent, Vector3 pos, float yaw, float size, bool byWidth = false)
    {
        var prefab = Resources.Load<GameObject>("Nature/" + name);
        if (prefab == null) return null;
        var go = Instantiate(prefab, parent);
        go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
        go.transform.localPosition = Vector3.zero;
        var rends = go.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) { Destroy(go); return null; }
        var b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds);
        float cur = byWidth ? Mathf.Max(b.size.x, b.size.z) : b.size.y;
        float k = cur > 0.001f ? size / cur : 1f;
        go.transform.localScale = Vector3.one * k;
        go.transform.position = parent.TransformPoint(pos);
        b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds);
        go.transform.position += new Vector3(0, parent.TransformPoint(pos).y - b.min.y, 0);
        foreach (var r in rends) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        return go;
    }

    string[] treeNames;
    void Tree(Transform parent, Vector3 pos, float s)
    {
        if (treeNames == null) { var l = new List<string>(); foreach (var n in new[] { "fir_sapling_medium", "pine_sapling_small" }) if (Resources.Load<GameObject>("Nature/" + n)) l.Add(n); treeNames = l.ToArray(); }
        if (treeNames.Length > 0)
        {
            int k = Mathf.Abs((int)(pos.x * 13.1f + pos.z * 7.7f)) % treeNames.Length;
            if (NatFit(treeNames[k], parent, pos, (pos.x * 37f + pos.z * 11f) % 360f, 7.5f * s) != null) return;
        }
        var t = new GameObject("Baum").transform; t.SetParent(parent, false); t.localPosition = pos;
        P(PrimitiveType.Cylinder, t, new Vector3(0, 1.3f * s, 0), new Vector3(0.45f * s, 1.3f * s, 0.45f * s), "Wood");
        for (int i = 0; i < 4; i++)
            Cone(t, new Vector3(0, (1.6f + i * 1.35f) * s, 0), (2.1f - i * 0.4f) * s, 0.05f, 2.4f * s, i % 2 == 0 ? "Leaf" : "Leaf2");
    }

    void Tipi(Transform parent, Vector3 pos, float yaw, float s, string cloth)
    {
        var t = new GameObject("Zelt").transform; t.SetParent(parent, false); t.localPosition = pos; t.localRotation = Quaternion.Euler(0, yaw, 0);
        Cone(t, Vector3.zero, 3.0f * s, 0.18f * s, 4.6f * s, cloth, 28);
        Cone(t, new Vector3(0, 0.0f, 0), 3.04f * s, 2.82f * s, 0.55f * s, "TipiBand", 28);       // dunkler Saum
        Cone(t, new Vector3(0, 2.2f * s, 0), 1.45f * s, 1.3f * s, 0.3f * s, "TipiBand", 28);     // Zierband
        for (int i = 0; i < 7; i++)   // ueberstehende Stangen
            P(PrimitiveType.Cylinder, t, new Vector3(Mathf.Cos(i * 0.9f) * 0.1f * s, 4.9f * s, Mathf.Sin(i * 0.9f) * 0.1f * s), new Vector3(0.07f * s, 0.95f * s, 0.07f * s), "Wood", new Vector3(Mathf.Sin(i * 0.9f) * 11, 0, Mathf.Cos(i * 0.9f) * 11));
        P(PrimitiveType.Cube, t, new Vector3(0, 0.85f * s, -2.0f * s), new Vector3(1.0f * s, 1.7f * s, 0.1f * s), "Dark", new Vector3(-12, 0, 0));   // Eingang
    }

    void Totem(Transform parent, Vector3 pos, float yaw)
    {
        var t = new GameObject("Totem").transform; t.SetParent(parent, false); t.localPosition = pos; t.localRotation = Quaternion.Euler(0, yaw, 0);
        P(PrimitiveType.Cylinder, t, new Vector3(0, 2.2f, 0), new Vector3(0.55f, 2.2f, 0.55f), "Wood");
        string[] cols = { "Red", "Cream", "Blue", "Yellow" };
        for (int i = 0; i < 4; i++)
        {
            float y = 0.9f + i * 1.0f;
            P(PrimitiveType.Cube, t, new Vector3(0, y, -0.28f), new Vector3(0.7f, 0.5f, 0.12f), cols[i]);                 // Gesicht
            P(PrimitiveType.Sphere, t, new Vector3(-0.15f, y + 0.08f, -0.35f), new Vector3(0.12f, 0.12f, 0.06f), "Dark");   // Augen
            P(PrimitiveType.Sphere, t, new Vector3(0.15f, y + 0.08f, -0.35f), new Vector3(0.12f, 0.12f, 0.06f), "Dark");
            P(PrimitiveType.Cube, t, new Vector3(0, y - 0.12f, -0.35f), new Vector3(0.3f, 0.07f, 0.05f), "Dark");           // Mund
        }
        P(PrimitiveType.Cube, t, new Vector3(0, 4.35f, 0), new Vector3(2.2f, 0.18f, 0.2f), "Cream");                          // Fluegel
        P(PrimitiveType.Sphere, t, new Vector3(0, 4.6f, 0), new Vector3(0.6f, 0.55f, 0.6f), "Cream");
    }

    void Rack(Transform parent, Vector3 pos, float yaw)
    {
        var t = new GameObject("Gestell").transform; t.SetParent(parent, false); t.localPosition = pos; t.localRotation = Quaternion.Euler(0, yaw, 0);
        P(PrimitiveType.Cylinder, t, new Vector3(-1.4f, 0.9f, 0), new Vector3(0.1f, 0.9f, 0.1f), "Wood");
        P(PrimitiveType.Cylinder, t, new Vector3(1.4f, 0.9f, 0), new Vector3(0.1f, 0.9f, 0.1f), "Wood");
        P(PrimitiveType.Cylinder, t, new Vector3(0, 1.75f, 0), new Vector3(0.08f, 1.45f, 0.08f), "Wood", new Vector3(0, 0, 90));
        for (int i = 0; i < 5; i++)
            P(PrimitiveType.Cube, t, new Vector3(-1.0f + i * 0.5f, 1.2f, 0), new Vector3(0.38f, 0.9f, 0.03f), i % 2 == 0 ? "Fur" : "Straw");
    }

    void BuildCamp()
    {
        campRoot = new GameObject("Lager");
        var r = campRoot.transform;
        P(PrimitiveType.Cylinder, r, new Vector3(0, -0.15f, 0), new Vector3(70, 0.15f, 70), "Grass");
        P(PrimitiveType.Cylinder, r, new Vector3(0, -0.06f, 0), new Vector3(34, 0.1f, 34), "Dirt");
        // Feuerstelle
        var fire = new GameObject("Feuer").transform; fire.SetParent(r, false); fire.localPosition = Vector3.zero;
        for (int i = 0; i < 12; i++)
        {
            float a = i / 12f * Mathf.PI * 2f;
            P(PrimitiveType.Sphere, fire, new Vector3(Mathf.Cos(a) * 1.3f, 0.2f, Mathf.Sin(a) * 1.3f), new Vector3(0.55f, 0.4f, 0.55f), "Stone");
        }
        for (int i = 0; i < 5; i++)
            P(PrimitiveType.Cylinder, fire, new Vector3(0, 0.25f, 0), new Vector3(0.14f, 0.6f, 0.14f), "Wood", new Vector3(75, i * 72, 0));
        for (int i = 0; i < 4; i++)
            flames.Add(P(PrimitiveType.Sphere, fire, new Vector3(Mathf.Cos(i * 1.6f) * 0.2f, 0.7f, Mathf.Sin(i * 1.6f) * 0.2f), new Vector3(0.5f, 0.9f, 0.5f), i % 2 == 0 ? "FlameOrange" : "FlameYellow").transform);
        var fl = new GameObject("Feuerlicht").AddComponent<Light>(); fl.type = LightType.Point; fl.color = new Color(1f, 0.6f, 0.25f); fl.range = 14; fl.intensity = 3f;
        fl.transform.SetParent(fire, false); fl.transform.localPosition = new Vector3(0, 1.4f, 0); fireLight = fl.transform;
        // Sitzbaumstaemme
        for (int i = 0; i < 5; i++)
        {
            float a = (i / 5f) * Mathf.PI * 2f + 0.4f;
            if (NatFit(i % 2 == 0 ? "tree_stump_01" : "dead_tree_trunk", r, new Vector3(Mathf.Cos(a) * 3.4f, 0, Mathf.Sin(a) * 3.4f), -a * Mathf.Rad2Deg + 90f, i % 2 == 0 ? 0.55f : 2.2f, i % 2 != 0) == null)
            P(PrimitiveType.Cylinder, r, new Vector3(Mathf.Cos(a) * 3.2f, 0.25f, Mathf.Sin(a) * 3.2f), new Vector3(0.45f, 0.7f, 0.45f), "Wood", new Vector3(90, -a * Mathf.Rad2Deg + 90, 0));
        }
        // Zelte im Kreis
        string[] cloth = { "Tipi", "TipiRed", "Tipi", "TipiBlue", "Tipi", "TipiRed" };
        for (int i = 0; i < 6; i++)
        {
            float a = (i / 6f) * Mathf.PI * 2f + 0.25f;
            if (i == 3) continue;   // hier steht der Zugang
            Tipi(r, new Vector3(Mathf.Cos(a) * 13.5f, 0, Mathf.Sin(a) * 13.5f), -a * Mathf.Rad2Deg + 90f, i == 1 ? 1.35f : 1f, cloth[i]);
        }
        // Totems, Gestelle, Kraeuterecke
        Totem(r, new Vector3(-5.5f, 0, 5.5f), 180f - 35f);
        Totem(r, new Vector3(5.5f, 0, 5.5f), 180f + 35f);
        Rack(r, new Vector3(-9, 0, 1.5f), 70f);
        Rack(r, new Vector3(9, 0, -1.5f), -70f);
        for (int i = 0; i < 9; i++)
        {
            var hp = new Vector3(HerbSpot.x - 0.9f + (i % 3) * 0.9f, 0, HerbSpot.z - 0.8f + (i / 3) * 0.8f);
            if (NatFit(i % 3 == 1 ? "wild_rooibos_bush" : "fern_02", r, hp, i * 47f, i % 3 == 1 ? 0.7f : 0.8f) == null)
                P(PrimitiveType.Sphere, r, new Vector3(hp.x, 0.18f, hp.z), new Vector3(0.5f, 0.35f, 0.5f), i % 2 == 0 ? "Green" : "Leaf");
        }
        // Farne, Felsen und junge Baeume zur Auflockerung
        var rr = new System.Random(11);
        for (int i = 0; i < 70; i++)
        {
            float a = (float)(rr.NextDouble() * Mathf.PI * 2f), d = 5f + (float)rr.NextDouble() * 36f;
            var pp = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
            if (d < 16f && (pp - HerbSpot).magnitude < 2.5f) continue;
            if (d < 7f) continue;
            int kind = rr.Next(5);
            if (kind <= 1) NatFit("fern_02", r, pp, (float)rr.NextDouble() * 360f, 0.7f + (float)rr.NextDouble() * 0.6f);
            else if (kind == 2) NatFit(rr.Next(2) == 0 ? "rock_moss_set_01" : "rock_moss_set_02", r, pp, (float)rr.NextDouble() * 360f, 0.8f + (float)rr.NextDouble() * 1.4f, true);
            else if (kind == 3) NatFit(rr.Next(2) == 0 ? "fir_sapling_medium" : "pine_sapling_small", r, pp, (float)rr.NextDouble() * 360f, 1.6f + (float)rr.NextDouble());
            else NatFit("wild_rooibos_bush", r, pp, (float)rr.NextDouble() * 360f, 0.8f);
        }
        NatFit("wooden_barrels_01", r, new Vector3(10.5f, 0, 6.5f), 30f, 1.2f);
        // Wald rundherum
        var rng = new System.Random(5);
        for (int i = 0; i < 90; i++)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2f);
            float d = 19f + (float)rng.NextDouble() * 22f;
            Tree(r, new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d), 0.9f + (float)rng.NextDouble() * 0.8f);
        }
        // Trainingspuppe
        var dm = new GameObject("Puppe").transform; dm.SetParent(r, false); dm.localPosition = new Vector3(8f, 0, 4.5f); dummy = dm;
        P(PrimitiveType.Cylinder, dm, new Vector3(0, 0.9f, 0), new Vector3(0.12f, 0.9f, 0.12f), "Wood");
        P(PrimitiveType.Cylinder, dm, new Vector3(0, 1.4f, 0), new Vector3(0.08f, 0.55f, 0.08f), "Wood", new Vector3(0, 0, 90));
        P(PrimitiveType.Sphere, dm, new Vector3(0, 1.1f, 0), new Vector3(0.6f, 0.8f, 0.45f), "Straw");
        P(PrimitiveType.Sphere, dm, new Vector3(0, 1.75f, 0), new Vector3(0.4f, 0.4f, 0.4f), "Straw");
        // Aeltester (aelterer Schamane am Feuer)
        BuildElder(r);
        // Eichhoernchen
        var sq = new GameObject("Eichhoernchen").transform; sq.SetParent(r, false); sq.localPosition = new Vector3(-7f, 0, 9f); squirrel = sq;
        P(PrimitiveType.Sphere, sq, new Vector3(0, 0.22f, 0), new Vector3(0.22f, 0.22f, 0.36f), "Fur");
        P(PrimitiveType.Sphere, sq, new Vector3(0, 0.34f, 0.2f), new Vector3(0.17f, 0.17f, 0.17f), "Fur");
        P(PrimitiveType.Sphere, sq, new Vector3(0, 0.42f, -0.22f), new Vector3(0.14f, 0.5f, 0.14f), "Fur", new Vector3(-25, 0, 0));
        P(PrimitiveType.Sphere, sq, new Vector3(0, 0.44f, 0.27f), new Vector3(0.04f, 0.04f, 0.04f), "Dark");
    }

    void BuildElder(Transform parent)
    {
        var holder = new GameObject("Aeltester").transform; holder.SetParent(parent, false);
        holder.localPosition = new Vector3(3.2f, 0, 1.2f); holder.localRotation = Quaternion.Euler(0, -70, 0);
        elder = holder;
        var em = Resources.Load<GameObject>("Characters/aeltester");
        if (em != null)
        {
            var m = Instantiate(em, holder);
            m.transform.localPosition = Vector3.zero; m.transform.localRotation = Quaternion.identity;
            SetupAnimator(m, false);
            var fo = FindDeep(m.transform, "foot_l"); var ba = FindDeep(m.transform, "ball_l");
            if (fo && ba) { var d = ba.position - fo.position; d.y = 0; if (d.sqrMagnitude > 1e-6f) m.transform.rotation = Quaternion.FromToRotation(d.normalized, Vector3.forward) * m.transform.rotation; }
            foreach (var rd in m.GetComponentsInChildren<Renderer>()) rd.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return;
        }
        // schlichte Figur aus Formen (Ersatz, falls das Modell fehlt)
        P(PrimitiveType.Capsule, holder, new Vector3(0, 0.85f, 0), new Vector3(0.7f, 0.8f, 0.5f), "TipiBlue");
        P(PrimitiveType.Sphere, holder, new Vector3(0, 1.85f, 0), new Vector3(0.45f, 0.5f, 0.45f), "Skin");
        P(PrimitiveType.Sphere, holder, new Vector3(0, 1.62f, 0.2f), new Vector3(0.3f, 0.45f, 0.2f), "Cream");     // Bart
        P(PrimitiveType.Sphere, holder, new Vector3(0, 2.0f, -0.03f), new Vector3(0.5f, 0.3f, 0.5f), "Cream");     // graues Haar
        P(PrimitiveType.Cylinder, holder, new Vector3(0.55f, 1.0f, 0), new Vector3(0.05f, 1.0f, 0.05f), "Wood");   // Stab
        P(PrimitiveType.Sphere, holder, new Vector3(0.55f, 2.05f, 0), new Vector3(0.18f, 0.18f, 0.18f), "Cream");
    }

    // ---------- Spielschleife ----------
    void Say(string m, float t = 3f) { message = m; messageTimer = t; }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        if (messageTimer > 0) { messageTimer -= Time.deltaTime; if (messageTimer <= 0) message = ""; }
        if (kb.escapeKey.wasPressedThisFrame) { if (menuOpen) menuOpen = false; else if (invOpen) invOpen = false; else menuOpen = true; }
        if (menuOpen) { if (anim != null) anim.SetFloat("Speed", 0f, 0.12f, Time.deltaTime); return; }

        if (state == State.Creator) { UpdateCreator(); if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { if (string.IsNullOrWhiteSpace(playerName)) playerName = "Namenlos"; previewLevel = 1; StartCamp(); } return; }

        // Feuer flackert
        for (int i = 0; i < flames.Count; i++)
        {
            float f = 0.8f + Mathf.PerlinNoise(Time.time * 4f, i * 3.1f) * 0.6f;
            flames[i].localScale = new Vector3(0.45f, 0.8f * f, 0.45f);
        }
        if (fireLight) fireLight.GetComponent<Light>().intensity = 2.6f + Mathf.PerlinNoise(Time.time * 6f, 0) * 1.2f;

        if (kb.iKey.wasPressedThisFrame) invOpen = !invOpen;
        if (dialogStep >= 0) { UpdateDialog(kb); AnimateWalk(); return; }
        if (invOpen) { walkAmount = Mathf.MoveTowards(walkAmount, 0, 6f * Time.deltaTime); AnimateWalk(); UpdateCamera(); return; }

        if (kb.f2Key.wasPressedThisFrame) debugWalk = !debugWalk;
        if (debugWalk)
        {
            if (kb.digit1Key.wasPressedThisFrame) walkPhase = Mathf.PI / 2;
            if (kb.digit2Key.wasPressedThisFrame) walkPhase = -Mathf.PI / 2;
            if (kb.digit3Key.wasPressedThisFrame) walkPhase = 0;
            walkAmount = 1; AnimateWalk();
            var c = Camera.main; var fp = figure.transform.position;
            c.transform.position = fp + figure.transform.right * 3.2f + Vector3.up * 0.9f;
            c.transform.LookAt(fp + Vector3.up * 0.8f);
            return;
        }
        Move(kb);
        AnimateWalk();
        UpdateCamera();
        UpdateSquirrel();
        UpdateHints(kb);
        if (kb.lKey.wasPressedThisFrame) GainLevel();   // Test: Level hoch
        if (dummyHit > 0) { dummyHit -= Time.deltaTime; dummy.localRotation = Quaternion.Euler(Mathf.Sin(dummyHit * 30) * 10 * dummyHit, 0, 0); }
    }

    void Move(Keyboard kb)
    {
        Vector2 inp = Vector2.zero;
        if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) inp.x -= 1;
        if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) inp.x += 1;
        if (kb.wKey.isPressed || kb.upArrowKey.isPressed) inp.y += 1;
        if (kb.sKey.isPressed || kb.downArrowKey.isPressed) inp.y -= 1;
        if (inp.sqrMagnitude > 1) inp.Normalize();
        float speed = (kb.leftShiftKey.isPressed ? 5f : 2.0f);
        var target = new Vector3(inp.x, 0, inp.y) * speed;
        velocity = Vector3.MoveTowards(velocity, target, 25f * Time.deltaTime);
        var p = figure.transform.position + velocity * Time.deltaTime;
        var flat = new Vector2(p.x, p.z);
        if (flat.magnitude > CampRadius) { flat = flat.normalized * CampRadius; p.x = flat.x; p.z = flat.y; }
        // nicht durch das Feuer laufen
        var fromFire = new Vector2(p.x, p.z);
        if (fromFire.magnitude < 1.8f) { fromFire = fromFire.normalized * 1.8f; p.x = fromFire.x; p.z = fromFire.y; }
        figure.transform.position = p;
        float sp = velocity.magnitude;
        walkAmount = Mathf.MoveTowards(walkAmount, Mathf.Clamp01(sp / 2f), 6f * Time.deltaTime);
        walkPhase += sp * 2.6f * Time.deltaTime;
        if (sp > 0.2f)
            figure.transform.rotation = Quaternion.Slerp(figure.transform.rotation, Quaternion.LookRotation(velocity.normalized), 12f * Time.deltaTime);
    }

    void UpdateCamera()
    {
        var cam = Camera.main;
        var mouse = Mouse.current;
        if (mouse != null)
        {
            float sc = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(sc) > 0.01f) camZoom = Mathf.Clamp(camZoom - Mathf.Sign(sc) * 0.12f, 0.25f, 2.2f);
            if (mouse.rightButton.isPressed) camYaw += mouse.delta.ReadValue().x * 0.25f;
        }
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.equalsKey.isPressed || kb.numpadPlusKey.isPressed) camZoom = Mathf.Max(0.25f, camZoom - Time.deltaTime);
            if (kb.minusKey.isPressed || kb.numpadMinusKey.isPressed) camZoom = Mathf.Min(2.2f, camZoom + Time.deltaTime);
        }
        var want = figure.transform.position + Quaternion.Euler(0, camYaw, 0) * (new Vector3(0, 4.3f, -5.4f) * camZoom);
        cam.transform.position = Vector3.Lerp(cam.transform.position, want, 8f * Time.deltaTime);
        cam.transform.LookAt(figure.transform.position + Vector3.up * 1.2f);
    }

    // ---------- Interaktionen ----------
    void UpdateHints(Keyboard kb)
    {
        hint = "";
        var pp = figure.transform.position;
        bool act = kb.eKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
        if (Vector3.Distance(pp, elder.position) < 3.2f)
        {
            hint = "E: Mit dem Ältesten sprechen";
            if (act) StartDialog();
        }
        else if (Vector3.Distance(pp, dummy.position) < 2.4f)
        {
            hint = "E: An der Puppe üben (+10 XP)";
            if (act) { dummyHit = 0.5f; AddXp(10); Say("Treffer! +10 XP", 1.2f); if (Random.value < 0.35f) AddItem("Holzsplitter"); }
        }
        else if (Vector3.Distance(pp, HerbSpot) < 2.2f)
        {
            hint = "E: Kräuter sammeln";
            if (act) AddItem("Heilkraut");
        }
        else if (!squirrelTamed && Vector3.Distance(pp, squirrel.position) < 2.6f)
        {
            hint = level >= 2 ? "E: Eichhörnchen zähmen" : "Das Eichhörnchen ist zu scheu (ab Level 2)";
            if (act && level >= 2) { squirrelTamed = true; AddItem("Eichhörnchen-Freundschaft"); AddXp(40); Say("Du hast das Eichhörnchen gezähmt! Es folgt dir. (Q: als Späher losschicken)", 5f); }
            else if (act) Say("Es flüchtet. Du brauchst mehr Erfahrung (Level 2).", 2.5f);
        }
        else if (squirrelTamed) hint = "Q: Eichhörnchen als Späher losschicken";
        if (squirrelTamed && kb.qKey.wasPressedThisFrame && scoutTimer <= 0)
        {
            scoutTimer = 6f;
            var a = Random.Range(0f, Mathf.PI * 2f);
            scoutTarget = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 16f;
            Say("Dein Späher läuft los und erkundet die Umgebung...", 3f);
        }
    }

    void UpdateSquirrel()
    {
        if (!squirrel) return;
        Vector3 goal;
        if (!squirrelTamed) { squirrel.localPosition = new Vector3(-7f, Mathf.Abs(Mathf.Sin(Time.time * 3f)) * 0.08f, 9f); return; }
        if (scoutTimer > 0)
        {
            scoutTimer -= Time.deltaTime;
            goal = scoutTimer > 3f ? scoutTarget : figure.transform.position;
            if (scoutTimer <= 3f && scoutTimer > 2.9f)
            {
                string[] f = { "Ein Bärenrevier im Norden!", "Eine Höhle hinter dem Hügel.", "Frische Wolfsspuren im Wald.", "Eine versteckte Lichtung mit Heilkräutern." };
                Say("Späher meldet: " + f[Random.Range(0, f.Length)], 4f);
                AddXp(10);
            }
        }
        else
        {
            goal = figure.transform.position + figure.transform.right * -1.4f + figure.transform.forward * -0.6f;
        }
        var d = goal - squirrel.position; d.y = 0;
        float spd = scoutTimer > 0 ? 7f : 4.5f;
        if (d.magnitude > 0.2f) { squirrel.position += d.normalized * Mathf.Min(spd * Time.deltaTime, d.magnitude); squirrel.rotation = Quaternion.LookRotation(d.normalized); }
        var pos = squirrel.position; pos.y = Mathf.Abs(Mathf.Sin(Time.time * 12f)) * (d.magnitude > 0.3f ? 0.12f : 0f); squirrel.position = pos;
    }

    void AddXp(int amount)
    {
        xp += amount;
        while (xp >= XpPerLevel) { xp -= XpPerLevel; GainLevel(); }
    }

    void GainLevel()
    {
        level++;
        Say("Level " + level + " erreicht!", 3f);
        int s = StageFor(level);
        if (s != figureStage)
        {
            var pos = figure.transform.position; var rot = figure.transform.rotation;
            SpawnFigure(campRoot.transform, pos, s, true);
            figure.transform.rotation = rot;
            Say("Du bist gewachsen: " + StageNames[s] + "! (Level " + level + ")", 5f);
        }
    }

    // ---------- Gespraech ----------
    void StartDialog()
    {
        dialogStep = 0;
        if (!elderTalked)
        {
            dialogLines = new[]
            {
                "Ältester: Ah, " + playerName + ". Der Wald hat dir schon lange einen Platz im Kreis vorbehalten. Weißt du, was einen Schamanen ausmacht?",
                "1) Die Geister zu hören.   2) Die Tiere zu verstehen.   3) Stark zu sein, wenn andere fliehen."
            };
        }
        else
        {
            dialogLines = new[] { "Ältester: Das Feuer brennt, " + playerName + ". Übe, lerne, und eines Tages begegnest du dem Drachen." };
        }
    }

    void UpdateDialog(Keyboard kb)
    {
        if (!elderTalked && dialogStep == 1)
        {
            int pick = kb.digit1Key.wasPressedThisFrame ? 1 : kb.digit2Key.wasPressedThisFrame ? 2 : kb.digit3Key.wasPressedThisFrame ? 3 : 0;
            if (pick > 0) AnswerElder(pick);
            return;
        }
        if (kb.eKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame) dialogStep++;
        if (dialogStep >= dialogLines.Length) dialogStep = -1;
    }

    void AnswerElder(int pick)
    {
        story = pick; elderTalked = true; AddXp(20);
        string reply = pick == 1 ? "Ältester: Gut. Die Geister werden dir ihre Namen flüstern. Beginne am Feuer zu lauschen."
                     : pick == 2 ? "Ältester: Ein Zähmer also. Beginne mit dem scheuen Eichhörnchen am Waldrand im Nordwesten."
                     : "Ältester: Ein Krieger-Herz. Übe an der Puppe im Osten, doch vergiss nicht: Kraft allein trägt keinen Schamanen.";
        dialogLines = new[] { reply };
        dialogStep = 0;
        Say("Das Gespräch verändert deinen Weg. (+20 XP)", 3f);
    }

    // ---------- Oberflaeche ----------
    void OnGUI()
    {
        int h = Screen.height, w = Screen.width;
        if (big == null)
        {
            big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            mid = new GUIStyle(big); small = new GUIStyle(big);
            btn = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
            field = new GUIStyle(GUI.skin.textField) { alignment = TextAnchor.MiddleCenter };
        }
        big.fontSize = h / 14; mid.fontSize = h / 30; small.fontSize = h / 42;
        btn.fontSize = h / 34; field.fontSize = h / 30;
        big.normal.textColor = mid.normal.textColor = small.normal.textColor = Color.white;

        var diagStyle = new GUIStyle(small) { alignment = TextAnchor.LowerRight, fontSize = Mathf.Max(11, h / 70) };
        var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        var cams = FindObjectsByType<Camera>(FindObjectsSortMode.None);
        GUI.Label(new Rect(0, h - h / 12f, w - 10, h / 14f), "VERSION 9 | GPU: " + SystemInfo.graphicsDeviceName + " | API: " + SystemInfo.graphicsDeviceType + " | RP: " + (rp ? rp.name : "KEINE") + " | Qualitaet: " + QualitySettings.names[QualitySettings.GetQualityLevel()] + " | Kameras: " + cams.Length + (cams.Length > 0 ? " (enabled=" + cams[0].enabled + ", Objekte=" + FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length + ")" : ""), diagStyle);
        if (menuOpen)
        {
            GUI.Box(new Rect(w * 0.35f, h * 0.25f, w * 0.3f, h * 0.5f), "");
            GUI.Label(new Rect(w * 0.35f, h * 0.27f, w * 0.3f, h * 0.1f), "Pause", big);
            if (GUI.Button(new Rect(w * 0.4f, h * 0.40f, w * 0.2f, h * 0.08f), "Weiter", btn)) menuOpen = false;
            GUI.enabled = false; GUI.Button(new Rect(w * 0.4f, h * 0.51f, w * 0.2f, h * 0.08f), "Speichern (bald)", btn); GUI.enabled = true;
            if (GUI.Button(new Rect(w * 0.4f, h * 0.62f, w * 0.2f, h * 0.08f), "Spiel beenden", btn)) Application.Quit();
            return;
        }
        if (state == State.Creator) { CreatorGUI(w, h); return; }

        // HUD
        mid.alignment = TextAnchor.UpperLeft;
        GUI.Label(new Rect(20, 10, w, h / 20f), playerName + "   Level " + level + "  (" + StageNames[figureStage] + ")", mid);
        mid.alignment = TextAnchor.MiddleCenter;
        var bar = new Rect(20, h / 20f + 14, w * 0.25f, h / 60f);
        GUI.Box(bar, "");
        GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * xp / XpPerLevel, bar.height), Texture2D.whiteTexture);
        GUI.Label(new Rect(20, h - h / 20f, w, h / 22f), "WASD laufen | Shift rennen | E benutzen | I Inventar | Esc Menue | Mausrad/+/- Zoom | Rechte Maustaste drehen | L Level+1 (Test)", new GUIStyle(small) { alignment = TextAnchor.LowerLeft });
        if (invOpen)
        {
            GUI.Box(new Rect(w * 0.3f, h * 0.15f, w * 0.4f, h * 0.65f), "");
            GUI.Label(new Rect(w * 0.3f, h * 0.16f, w * 0.4f, h * 0.08f), "Inventar", mid);
            float yy = h * 0.26f;
            var ls = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft, fontSize = h / 34 };
            foreach (var kv in inventory) { GUI.Label(new Rect(w * 0.33f, yy, w * 0.34f, h * 0.05f), kv.Key + (kv.Value > 1 ? "   x" + kv.Value : ""), ls); yy += h * 0.055f; }
            GUI.Label(new Rect(w * 0.3f, h * 0.74f, w * 0.4f, h * 0.05f), "[I] schließen", small);
        }
        if (message != "") GUI.Label(new Rect(0, h * 0.12f, w, h * 0.08f), message, mid);
        if (hint != "" && dialogStep < 0) GUI.Label(new Rect(0, h * 0.8f, w, h * 0.07f), hint, mid);
        if (dialogStep >= 0 && dialogStep < dialogLines.Length)
        {
            GUI.Box(new Rect(w * 0.1f, h * 0.68f, w * 0.8f, h * 0.26f), "");
            var s = new GUIStyle(small) { alignment = TextAnchor.UpperLeft, wordWrap = true, fontSize = h / 34 };
            s.normal.textColor = Color.white;
            GUI.Label(new Rect(w * 0.12f, h * 0.7f, w * 0.76f, h * 0.22f), dialogLines[dialogStep] + (dialogStep == 1 && !elderTalked ? "" : "\n\n[E] weiter"), s);
        }
    }

    void CreatorGUI(int w, int h)
    {
        GUI.Label(new Rect(0, h * 0.03f, w, h * 0.12f), "Dein Schamane", big);
        float x = w * 0.06f, bw = w * 0.3f;
        GUI.Label(new Rect(x, h * 0.2f, bw, h * 0.06f), "Name", new GUIStyle(mid) { alignment = TextAnchor.MiddleLeft });
        playerName = GUI.TextField(new Rect(x, h * 0.26f, bw, h * 0.07f), playerName, 16, field);
        GUI.Label(new Rect(x, h * 0.37f, bw, h * 0.06f), "Geschlecht", new GUIStyle(mid) { alignment = TextAnchor.MiddleLeft });
        if (GUI.Toggle(new Rect(x, h * 0.43f, bw * 0.48f, h * 0.08f), !female, "Mann", btn) && female) { female = false; RespawnPreview(); }
        if (GUI.Toggle(new Rect(x + bw * 0.52f, h * 0.43f, bw * 0.48f, h * 0.08f), female, "Frau", btn) && !female) { female = true; RespawnPreview(); }
        GUI.Label(new Rect(x, h * 0.55f, bw * 1.5f, h * 0.06f), "Vorschau: Level " + previewLevel + " (" + StageNames[StageFor(previewLevel)] + ")", new GUIStyle(small) { alignment = TextAnchor.MiddleLeft, fontSize = h / 34 });
        int pl = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(x, h * 0.63f, bw, h * 0.04f), previewLevel, 1, 25));
        if (pl != previewLevel) { int old = StageFor(previewLevel); previewLevel = pl; if (StageFor(pl) != old) RespawnPreview(); }
        if (startError != "") GUI.Label(new Rect(w * 0.4f, h * 0.2f, w * 0.58f, h * 0.7f), "FEHLER (bitte Screenshot):\n" + startError, new GUIStyle(small) { alignment = TextAnchor.UpperLeft, wordWrap = true, fontSize = h / 55, normal = { textColor = Color.red } });
        GUI.Label(new Rect(x, h * 0.68f, bw, h * 0.1f), "Du startest als Kind (Level 1) und wächst mit jedem Level.  [Enter] = Los geht's", new GUIStyle(small) { alignment = TextAnchor.UpperLeft, wordWrap = true });
        if (GUI.Button(new Rect(x, h * 0.82f, bw, h * 0.1f), "Los geht's", btn))
        {
            if (string.IsNullOrWhiteSpace(playerName)) playerName = "Namenlos";
            previewLevel = 1; StartCamp();
        }
    }
}
