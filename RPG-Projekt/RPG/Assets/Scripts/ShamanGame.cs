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
    static readonly float[] StageHeight = { 0.55f, 0.74f, 0.88f, 1.0f };   // Kleinkind ~1 m, Heranwachsender ~1,35 m, Teenager ~1,6 m
    const float AdultHeadHeight = 1.686f;
    // Groesse waechst mit jedem Level fliessend (Kinder schnell, spaeter langsamer): Level 1 = 55 %, Level 25 = 100 %
    static float HeightFor(int lvl) { float t = Mathf.Clamp01((lvl - 1) / 24f); return Mathf.Lerp(0.55f, 1f, 1f - Mathf.Pow(1f - t, 1.5f)); }
    float curHeight = -1f, modelUnitScale = 1f; Transform modelTf;   // Kopf-Knochen des Erwachsenen (m)
    static readonly string[] StageNames = { "Kleinkind", "Heranwachsender", "Teenager", "Erwachsener" };
    const float ModelYaw = 0f;           // falls das Modell falsch herum steht
    const float CampRadius = 100f;   // so weit darf man laufen (Lager + Wald + See)
    static readonly Vector3 LakePos = new Vector3(-52f, 0, -14f); const float LakeRadius = 11f;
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
    bool debugWalk; bool invOpen; bool menuOpen; bool overview; float camZoom = 1f, camYaw;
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
        var v = new Vector3[(seg + 1) * 2]; var uv = new Vector2[(seg + 1) * 2]; var tri = new List<int>();
        float uMax = Mathf.Max(1f, Mathf.Round(rBottom * Mathf.PI / 2f));
        float slant = Mathf.Sqrt(height * height + (rBottom - rTop) * (rBottom - rTop));
        for (int i = 0; i <= seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f;
            v[i] = new Vector3(Mathf.Cos(a) * rBottom, 0, Mathf.Sin(a) * rBottom);
            v[seg + 1 + i] = new Vector3(Mathf.Cos(a) * rTop, height, Mathf.Sin(a) * rTop);
            uv[i] = new Vector2(i / (float)seg * uMax, 0);
            uv[seg + 1 + i] = new Vector2(i / (float)seg * uMax, slant / 2f);
        }
        for (int i = 0; i < seg; i++)
        {
            int n = i + 1;
            tri.AddRange(new[] { i, seg + 1 + i, n, n, seg + 1 + i, seg + 1 + n });
        }
        var m = new Mesh { vertices = v, uv = uv, triangles = tri.ToArray() };
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        g.AddComponent<MeshFilter>().sharedMesh = m;
        var r = g.AddComponent<MeshRenderer>();
        var mt = Mat(mat); if (mt) r.sharedMaterial = mt;
        return g;
    }

    // Stab/Stange zwischen zwei Punkten (lokal)
    static GameObject Pole(Transform parent, Vector3 a, Vector3 b, float radius, string mat)
    {
        var g = P(PrimitiveType.Cylinder, parent, (a + b) / 2f, new Vector3(radius * 2f, (b - a).magnitude / 2f, radius * 2f), mat);
        g.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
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
        var prefab = Resources.Load<GameObject>("CharactersLic/" + ModelName(stage));   // fertige Figur (falls vorhanden) bevorzugen
        if (prefab == null) prefab = Resources.Load<GameObject>("Characters/" + ModelName(stage));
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
                if (cur > 0.05f)
                {
                    modelUnitScale = AdultHeadHeight / cur; modelTf = model.transform;
                    float target = HeightFor(state == State.Creator ? previewLevel : level);
                    if (curHeight < 0f || state == State.Creator) curHeight = target;
                    model.transform.localScale = Vector3.one * (modelUnitScale * curHeight);
                }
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
        if (modelTf != null && state != State.Creator)
        {   // sichtbares, langsames Wachsen nach einem Levelaufstieg
            float target = HeightFor(level);
            if (Mathf.Abs(curHeight - target) > 0.0005f)
            {
                curHeight = Mathf.MoveTowards(curHeight, target, 0.06f * Time.deltaTime);
                modelTf.localScale = Vector3.one * (modelUnitScale * curHeight);
            }
        }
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
        level = previewLevel; xp = 0; InitInventory(); curHeight = HeightFor(level);
        if (creatorRoot) creatorRoot.SetActive(false);
        if (campRoot == null) BuildCamp(); else campRoot.SetActive(true);
        state = State.Camp;
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.66f, 0.74f, 0.78f); RenderSettings.fogDensity = 0.0055f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.58f, 0.66f, 0.75f); RenderSettings.ambientEquatorColor = new Color(0.46f, 0.48f, 0.42f); RenderSettings.ambientGroundColor = new Color(0.24f, 0.21f, 0.17f);
        Camera.main.backgroundColor = new Color(0.66f, 0.74f, 0.78f);
        Camera.main.farClipPlane = 600f;
        QualitySettings.shadowDistance = 60f;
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
        var wp = parent.TransformPoint(pos);
        if (groundFollow && terrain) wp.y = GroundY(wp);
        go.transform.position = wp;
        b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds);
        go.transform.position += new Vector3(0, wp.y - b.min.y - (groundFollow ? 0.05f : 0f), 0);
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
            var go = NatFit(treeNames[k], parent, pos, (pos.x * 37f + pos.z * 11f) % 360f, 7.5f * s);
            if (go != null)
            {   // Detailstufen: nah = echtes Modell, fern = einfacher Kegelbaum
                var far = new GameObject("BaumFern").transform; far.SetParent(go.transform.parent, false); far.position = go.transform.position;
                var c1 = Cone(far, new Vector3(0, 1.2f * s, 0), 1.7f * s, 0.05f, 6.3f * s, "Leaf", 10); var c2 = Cone(far, new Vector3(0, 0, 0), 0.18f * s, 0.12f * s, 1.3f * s, "Wood", 6);
                var root = new GameObject("Baum").transform; root.SetParent(go.transform.parent, false); root.position = go.transform.position;
                go.transform.SetParent(root, true); far.SetParent(root, true);
                var lod = root.gameObject.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(0.05f, go.GetComponentsInChildren<Renderer>()), new LOD(0.004f, new Renderer[] { c1.GetComponent<Renderer>(), c2.GetComponent<Renderer>() }) });
                lod.RecalculateBounds();
                return;
            }
        }
        var t = new GameObject("Baum").transform; t.SetParent(parent, false); t.localPosition = pos;
        P(PrimitiveType.Cylinder, t, new Vector3(0, 1.3f * s, 0), new Vector3(0.45f * s, 1.3f * s, 0.45f * s), "Wood");
        for (int i = 0; i < 4; i++)
            Cone(t, new Vector3(0, (1.6f + i * 1.35f) * s, 0), (2.1f - i * 0.4f) * s, 0.05f, 2.4f * s, i % 2 == 0 ? "Leaf" : "Leaf2");
    }

    void Tipi(Transform parent, Vector3 pos, float yaw, float s, string cloth)
    {
        var t = new GameObject("Zelt").transform; t.SetParent(parent, false); t.localPosition = pos; t.localRotation = Quaternion.Euler(0, yaw, 0);
        float R = 3.0f * s, H = 4.8f * s;
        var apex = new Vector3(0, H, 0);
        // Saubere, bemalte Lederplane, zwischen den Stangen leicht durchhaengend
        TentSkin(t, R, H * 0.9f, 12, cloth);
        // Stangen: vom Boden ausserhalb der Haut durch die Spitze und darueber hinaus (gekreuzt)
        for (int i = 0; i < 12; i++)
        {
            float a = i / 12f * Mathf.PI * 2f + 0.13f;
            var foot = new Vector3(Mathf.Cos(a) * R * 1.02f, 0, Mathf.Sin(a) * R * 1.02f);
            var dir = (apex - foot).normalized;
            Pole(t, foot, apex + dir * (0.9f + (i % 3) * 0.25f) * s, 0.045f * s, "Wood");
        }
        // Rauchklappen oben
        for (int k = -1; k <= 1; k += 2)
        {
            var f = P(PrimitiveType.Cube, t, new Vector3(k * 0.32f * s, H * 0.86f, -0.32f * s), new Vector3(0.55f * s, 0.9f * s, 0.03f), cloth, new Vector3(-20, k * 35, k * 8));
        }
        // Eingang: offene Klappe
        P(PrimitiveType.Cube, t, new Vector3(0, 0.75f * s, -R * 0.87f), new Vector3(0.9f * s, 1.5f * s, 0.05f), "Dark", new Vector3(-31, 0, 0));
        P(PrimitiveType.Cube, t, new Vector3(0.55f * s, 0.8f * s, -R * 0.8f), new Vector3(0.6f * s, 1.5f * s, 0.04f), cloth, new Vector3(-30, -35, 0));
        // Heringe und Steine am Rand
        for (int i = 0; i < 14; i++)
        {
            float a = i / 14f * Mathf.PI * 2f;
            var q = new Vector3(Mathf.Cos(a) * R * 1.03f, 0.08f, Mathf.Sin(a) * R * 1.03f);
            if (i % 2 == 0) P(PrimitiveType.Cylinder, t, q, new Vector3(0.05f, 0.12f, 0.05f), "Wood", new Vector3(Mathf.Sin(a) * 25, 0, -Mathf.Cos(a) * 25));
            else P(PrimitiveType.Sphere, t, q, new Vector3(0.28f, 0.16f, 0.24f) * s, "Stone");
        }
        // Brennholz-Stapel neben dem Zelt
        for (int i = 0; i < 6; i++)
            P(PrimitiveType.Cylinder, t, new Vector3(R * 0.75f + (i % 3) * 0.17f, 0.09f + (i / 3) * 0.15f, -R * 0.8f), new Vector3(0.14f, 0.5f, 0.14f), "Wood", new Vector3(0, 0, 90));
    }

    // Rundhuette: Steinsockel, Wand aus Holzstaemmen, Strohdach mit Ueberstand, Tuer mit Rahmen
    void Roundhouse(Transform parent, Vector3 pos, float yaw, float s, int seed)
    {
        var t = new GameObject("Rundhuette").transform; t.SetParent(parent, false); t.localPosition = pos; t.localRotation = Quaternion.Euler(0, yaw, 0);
        var rnd = new System.Random(seed * 17 + 3);
        float R = 2.7f * s, W = 1.9f * s;
        // Sockel aus Feldsteinen
        for (int i = 0; i < 26; i++)
        {
            float a = i / 26f * Mathf.PI * 2f;
            float sz = (0.32f + (float)rnd.NextDouble() * 0.12f) * s;
            P(PrimitiveType.Sphere, t, new Vector3(Mathf.Cos(a) * (R + 0.05f), 0.1f * s, Mathf.Sin(a) * (R + 0.05f)), new Vector3(sz * 1.3f, sz * 0.7f, sz), "Stone", new Vector3(0, -a * Mathf.Rad2Deg + (float)rnd.NextDouble() * 20f, 0));
        }
        // Innenwand (schliesst Luecken) + senkrechte Staemme
        var inner = Cone(t, new Vector3(0, 0.15f * s, 0), R - 0.06f, R - 0.06f, W, "Wood", 32);
        int logs = Mathf.RoundToInt(48 * s);
        for (int i = 0; i < logs; i++)
        {
            float a = i / (float)logs * Mathf.PI * 2f;
            if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, 270f)) < 13f) continue;   // Tuer (vorne = -Z)
            float h = W * (0.97f + (float)rnd.NextDouble() * 0.06f);
            P(PrimitiveType.Cylinder, t, new Vector3(Mathf.Cos(a) * R, 0.15f * s + h / 2f, Mathf.Sin(a) * R), new Vector3(0.2f * s, h / 2f, 0.2f * s), "Wood", new Vector3(0, (float)rnd.NextDouble() * 360f, 0));
        }
        // Querbalken oben
        Cone(t, new Vector3(0, 0.15f * s + W - 0.12f * s, 0), R + 0.12f, R + 0.12f, 0.16f * s, "Counter", 32);
        // Strohdach: zwei Lagen fuer Dicke, weit ueberstehend
        float roofH = 2.9f * s;
        Cone(t, new Vector3(0, 0.15f * s + W - 0.35f * s, 0), R + 0.95f * s, 0.25f * s, roofH, "Straw", 40);
        Cone(t, new Vector3(0, 0.15f * s + W - 0.2f * s, 0), R + 0.8f * s, 0.22f * s, roofH * 0.97f, "Straw", 40);
        Cone(t, new Vector3(0, 0.15f * s + W - 0.35f * s + roofH - 0.05f, 0), 0.3f * s, 0.05f * s, 0.45f * s, "Straw", 12);   // Dachspitze
        // Dachkante (Unterseite, damit man nicht durchschaut)
        var under = Cone(t, new Vector3(0, 0.15f * s + W - 0.36f * s, 0), R + 0.95f * s, R - 0.1f, 0.34f * s, "Straw", 40);
        under.transform.localScale = new Vector3(1, 1, 1);
        FlipMesh(under);
        // Tuer: Rahmen + dunkle Oeffnung + Brettertuer halb offen
        float dz = -R;
        P(PrimitiveType.Cube, t, new Vector3(0, 0.15f * s + 0.8f * s, dz + 0.02f), new Vector3(0.95f * s, 1.6f * s, 0.05f), "Dark");
        P(PrimitiveType.Cylinder, t, new Vector3(-0.55f * s, 0.15f * s + 0.9f * s, dz - 0.05f), new Vector3(0.14f * s, 0.9f * s, 0.14f * s), "Wood");
        P(PrimitiveType.Cylinder, t, new Vector3(0.55f * s, 0.15f * s + 0.9f * s, dz - 0.05f), new Vector3(0.14f * s, 0.9f * s, 0.14f * s), "Wood");
        P(PrimitiveType.Cylinder, t, new Vector3(0, 0.15f * s + 1.75f * s, dz - 0.05f), new Vector3(0.13f * s, 0.7f * s, 0.13f * s), "Wood", new Vector3(0, 0, 90));
        P(PrimitiveType.Cube, t, new Vector3(0.75f * s, 0.15f * s + 0.78f * s, dz - 0.3f * s), new Vector3(0.85f * s, 1.55f * s, 0.07f), "Counter", new Vector3(0, -65, 0));
        // Fell ueber der Tuer, Brennholz, Schaedel-/Kraeuterbuendel
        P(PrimitiveType.Cube, t, new Vector3(0, 0.15f * s + 1.95f * s, dz - 0.12f), new Vector3(0.7f * s, 0.3f * s, 0.04f), "Fur", new Vector3(-10, 0, 0));
        for (int i = 0; i < 9; i++)
            P(PrimitiveType.Cylinder, t, new Vector3(R * 0.62f + (i % 3) * 0.2f * s, (0.1f + (i / 3) * 0.19f) * s, dz + 0.45f * s), new Vector3(0.18f * s, 0.45f * s, 0.18f * s), "Wood", new Vector3(90, 0, 0));
        if (seed % 2 == 0) NatFit("wooden_barrels_01", t, new Vector3(-R * 0.75f, 0, dz + 0.5f * s), (float)rnd.NextDouble() * 360f, 1.0f);
    }

    static void TentSkin(Transform t, float R, float H, int poles, string mat)
    {
        int seg = poles * 6, rings = 8;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        for (int r = 0; r <= rings; r++)
        {
            float f = r / (float)rings;                     // 0 = Boden, 1 = oben
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f + 0.13f;
                float between = Mathf.Abs(Mathf.Sin((i / 6f) * Mathf.PI));   // 0 an Stange, 1 dazwischen
                float rad = R * (1f - f * 0.94f) * (1f - 0.035f * between * Mathf.Sin(f * Mathf.PI));
                v.Add(new Vector3(Mathf.Cos(a) * rad, f * H, Mathf.Sin(a) * rad));
                uv.Add(new Vector2(i / (float)seg * 6f, f));
            }
        }
        int row = seg + 1;
        for (int r = 0; r < rings; r++)
            for (int i = 0; i < seg; i++)
            {
                int a0 = r * row + i, b0 = a0 + 1, a1 = a0 + row, b1 = a1 + 1;
                tri.AddRange(new[] { a0, a1, b0, b0, a1, b1 });
            }
        var m = new Mesh { vertices = v.ToArray(), uv = uv.ToArray(), triangles = tri.ToArray() };
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        var g = new GameObject("Zeltplane"); g.transform.SetParent(t, false);
        g.AddComponent<MeshFilter>().sharedMesh = m;
        var mr = g.AddComponent<MeshRenderer>(); var mt = Mat(mat); if (mt) mr.sharedMaterial = mt;
    }

    static void FlipMesh(GameObject g)
    {
        var mf = g.GetComponent<MeshFilter>(); var m = mf.sharedMesh;
        var tr = m.triangles; for (int i = 0; i < tr.Length; i += 3) { var x = tr[i]; tr[i] = tr[i + 1]; tr[i + 1] = x; }
        m.triangles = tr; m.RecalculateNormals();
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

    // Echtes Feuer: Steinkreis, verkohlte Scheite, Glut und Partikel (Flammen, Funken, Rauch)
    void BuildFire(Transform fire)
    {
        var rs = new System.Random(3);
        for (int i = 0; i < 14; i++)
        {
            float a = i / 14f * Mathf.PI * 2f;
            var q = new Vector3(Mathf.Cos(a) * 1.25f, 0, Mathf.Sin(a) * 1.25f);
            if (NatFit(i % 2 == 0 ? "rock_moss_set_01" : "rock_moss_set_02", fire, q, (float)rs.NextDouble() * 360f, 0.6f + (float)rs.NextDouble() * 0.2f, true) == null)
                P(PrimitiveType.Sphere, fire, q + Vector3.up * 0.15f, new Vector3(0.45f, 0.3f, 0.4f), "Stone");
        }
        P(PrimitiveType.Cylinder, fire, new Vector3(0, 0.01f, 0), new Vector3(2.2f, 0.01f, 2.2f), "Dark");      // Asche
        P(PrimitiveType.Sphere, fire, new Vector3(0, 0.04f, 0), new Vector3(1.0f, 0.12f, 1.0f), "Embers");        // Glut
        for (int i = 0; i < 6; i++)   // Scheite, schraeg gegeneinander gelehnt
            P(PrimitiveType.Cylinder, fire, new Vector3(Mathf.Cos(i * 1.047f) * 0.28f, 0.28f, Mathf.Sin(i * 1.047f) * 0.28f), new Vector3(0.13f, 0.45f, 0.13f), "Wood", new Vector3(0, -i * 60f, 0) + new Vector3(0, 0, 0)).transform.localRotation = Quaternion.LookRotation(new Vector3(-Mathf.Cos(i * 1.047f), 1.3f, -Mathf.Sin(i * 1.047f))) * Quaternion.Euler(90, 0, 0);
        // Flammen
        var flame = MakeFx(fire, "Flammen", "FxFlame", new Vector3(0, 0.15f, 0));
        { var m = flame.main; m.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.3f); m.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.1f); m.maxParticles = 250; m.startRotation = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f); }
        { var e = flame.emission; e.rateOverTime = 70; }
        { var sh = flame.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 6; sh.radius = 0.32f; sh.rotation = new Vector3(-90, 0, 0); }
        { var c = flame.colorOverLifetime; c.enabled = true; var g = new Gradient();
          g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.7f), 0f), new GradientColorKey(new Color(1f, 0.6f, 0.15f), 0.35f), new GradientColorKey(new Color(0.9f, 0.25f, 0.05f), 0.75f), new GradientColorKey(new Color(0.3f, 0.05f, 0.02f), 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.12f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
          c.color = g; }
        { var z = flame.sizeOverLifetime; z.enabled = true; z.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.7f), new Keyframe(0.3f, 1f), new Keyframe(1, 0.25f))); }
        { var n = flame.noise; n.enabled = true; n.strength = 0.35f; n.frequency = 1.2f; n.scrollSpeed = 1.5f; }
        // Funken
        var spark = MakeFx(fire, "Funken", "FxSpark", new Vector3(0, 0.4f, 0));
        { var m = spark.main; m.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f); m.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 2.2f); m.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f); m.startColor = new Color(1f, 0.6f, 0.2f); m.maxParticles = 80; }
        { var e = spark.emission; e.rateOverTime = 9; }
        { var sh = spark.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 18; sh.radius = 0.25f; sh.rotation = new Vector3(-90, 0, 0); }
        { var n = spark.noise; n.enabled = true; n.strength = 0.8f; n.frequency = 0.8f; }
        { var c = spark.colorOverLifetime; c.enabled = true; var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 0.6f), new GradientAlphaKey(0, 1) }); c.color = g; }
        // Rauch
        var smoke = MakeFx(fire, "Rauch", "FxSmoke", new Vector3(0, 1.0f, 0));
        { var m = smoke.main; m.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5.5f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 0.9f); m.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.0f); m.startColor = new Color(0.35f, 0.34f, 0.33f, 1f); m.maxParticles = 60; m.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f); }
        { var e = smoke.emission; e.rateOverTime = 5; }
        { var sh = smoke.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 10; sh.radius = 0.2f; sh.rotation = new Vector3(-90, 0, 0); }
        { var z = smoke.sizeOverLifetime; z.enabled = true; z.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(1, 3.2f))); }
        { var c = smoke.colorOverLifetime; c.enabled = true; var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.32f, 0.2f), new GradientAlphaKey(0, 1) }); c.color = g; }
        { var v = smoke.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = new ParticleSystem.MinMaxCurve(0.25f, 0.45f); v.y = new ParticleSystem.MinMaxCurve(0f, 0f); v.z = new ParticleSystem.MinMaxCurve(0.05f, 0.15f); }
        var fl = new GameObject("Feuerlicht").AddComponent<Light>(); fl.type = LightType.Point; fl.color = new Color(1f, 0.55f, 0.22f); fl.range = 14; fl.intensity = 3f; fl.shadows = LightShadows.None;
        fl.transform.SetParent(fire, false); fl.transform.localPosition = new Vector3(0, 1.1f, 0); fireLight = fl.transform;
    }

    static ParticleSystem MakeFx(Transform parent, string name, string mat, Vector3 pos)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = pos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main; m.simulationSpace = ParticleSystemSimulationSpace.World; m.loop = true; m.playOnAwake = true; m.duration = 5f;
        var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = Mat(mat); r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        ps.Play();
        return ps;
    }

    // ---------- Landschaft (Unity-Terrain): flaches Lager, Huegel, Berge, Seesenke, Pfad ----------
    Terrain terrain; bool groundFollow;
    const float TerrainSize = 420f, TerrainBase = -6f, TerrainHeight = 170f;
    public float GroundY(Vector3 w) { return terrain ? terrain.SampleHeight(w) + terrain.transform.position.y : 0f; }

    static float SStep(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
    static float Fbm(float x, float z, int oct)
    {
        float v = 0, amp = 1, tot = 0, f = 1;
        for (int i = 0; i < oct; i++) { v += Mathf.PerlinNoise(x * f + 31.7f * i, z * f + 17.3f * i) * amp; tot += amp; amp *= 0.5f; f *= 2f; }
        return v / tot;
    }
    float PathOffset(float x, float z, out float along)
    {
        var dir = new Vector2(LakePos.x, LakePos.z).normalized; var p = new Vector2(x, z);
        along = Vector2.Dot(p, dir);
        var side = new Vector2(-dir.y, dir.x);
        float wiggle = Mathf.Sin(along * 0.15f) * 1.6f;
        return Mathf.Abs(Vector2.Dot(p, side) - wiggle);
    }
    float HeightAt(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z);
        float hills = (Fbm(x * 0.011f + 50f, z * 0.011f + 50f, 4) - 0.38f) * 26f;
        float h = hills * SStep(21f, 58f, r);
        float ridge = 1f - Mathf.Abs(Fbm(x * 0.0065f + 200f, z * 0.0065f, 4) * 2f - 1f);
        float mMask = SStep(112f, 185f, r);
        h += mMask * (20f + ridge * ridge * 115f);
        // Pfad zum See bleibt begehbar
        float along; float off = PathOffset(x, z, out along);
        float lakeDist = new Vector2(x - LakePos.x, z - LakePos.z).magnitude;
        if (along > 8f && along < LakePos.magnitude + 4f) h = Mathf.Lerp(Mathf.Min(h, 0.6f), h, SStep(3f, 12f, off));
        // Seesenke mit flachem Ufer
        h = Mathf.Lerp(0f, h, SStep(LakeRadius + 3f, LakeRadius + 16f, lakeDist));
        h = Mathf.Lerp(-1.8f, h, SStep(LakeRadius - 4f, LakeRadius + 1.5f, lakeDist));
        return h;
    }

    void BuildTerrain(Transform parent)
    {
        int res = 513;
        var td = new TerrainData { heightmapResolution = res };
        td.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
        var hs = new float[res, res];
        for (int zi = 0; zi < res; zi++)
            for (int xi = 0; xi < res; xi++)
            {
                float x = -TerrainSize / 2f + xi / (float)(res - 1) * TerrainSize, z = -TerrainSize / 2f + zi / (float)(res - 1) * TerrainSize;
                hs[zi, xi] = Mathf.Clamp01((HeightAt(x, z) - TerrainBase) / TerrainHeight);
            }
        td.SetHeights(0, 0, hs);
        // Bodenschichten: Gras, Erde, Fels, Waldboden
        TerrainLayer L(string tex, float tile)
        {
            var l = new TerrainLayer { diffuseTexture = Resources.Load<Texture2D>("Tex/" + tex + "_d"), normalMapTexture = Resources.Load<Texture2D>("Tex/" + tex + "_n"), tileSize = new Vector2(tile, tile) };
            l.normalScale = 1f; l.smoothness = 0.05f; return l;
        }
        var lg = L("grass", 5f); lg.diffuseRemapMax = new Vector4(0.8f, 1.0f, 0.65f, 1f);    // saftigeres Gruen
        var lr = L("rock", 9f); lr.diffuseRemapMax = new Vector4(0.85f, 0.85f, 0.88f, 1f);
        td.terrainLayers = new[] { lg, L("mud", 4f), lr, L("ground", 5f) };
        int ar = 512; td.alphamapResolution = ar;
        var al = new float[ar, ar, 4];
        for (int zi = 0; zi < ar; zi++)
            for (int xi = 0; xi < ar; xi++)
            {
                float u = xi / (float)(ar - 1), v = zi / (float)(ar - 1);
                float x = -TerrainSize / 2f + u * TerrainSize, z = -TerrainSize / 2f + v * TerrainSize;
                float r = Mathf.Sqrt(x * x + z * z);
                float h = HeightAt(x, z), steep = td.GetSteepness(u, v);
                float n = Mathf.PerlinNoise(x * 0.08f, z * 0.08f);
                float along; float off = PathOffset(x, z, out along);
                float lakeDist = new Vector2(x - LakePos.x, z - LakePos.z).magnitude;
                float rock = Mathf.Max(SStep(26f, 40f, steep), SStep(40f, 70f, h + n * 10f));
                float dirt = Mathf.Max(1f - SStep(12f + n * 4f, 17f + n * 4f, r), along > 8f && along < LakePos.magnitude ? 1f - SStep(1.4f, 2.8f + n, off) : 0f);
                dirt = Mathf.Max(dirt, 1f - SStep(LakeRadius - 0.5f, LakeRadius + 2.5f + n * 2f, lakeDist));
                float forest = 0.6f * SStep(0.5f, 0.7f, Mathf.PerlinNoise(x * 0.02f + 9f, z * 0.02f + 3f)) * SStep(20f, 30f, r);
                float grass = 1f;
                float[] w = { grass * (1 - forest), dirt * 1.5f, rock * 2f, forest };
                if (dirt > 0.01f) { w[0] *= 1 - dirt; w[3] *= 1 - dirt; }
                if (rock > 0.01f) { w[0] *= 1 - rock; w[1] *= 1 - rock; w[3] *= 1 - rock; }
                float sum = w[0] + w[1] + w[2] + w[3] + 1e-4f;
                for (int k = 0; k < 4; k++) al[zi, xi, k] = w[k] / sum;
            }
        td.SetAlphamaps(0, 0, al);
        var go = Terrain.CreateTerrainGameObject(td);
        go.name = "Landschaft";
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(-TerrainSize / 2f, TerrainBase, -TerrainSize / 2f);
        terrain = go.GetComponent<Terrain>();
        var tm = Mat("TerrainLit"); if (tm) terrain.materialTemplate = tm;
        terrain.heightmapPixelError = 4f; terrain.basemapDistance = 180f;
        terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        var col = go.GetComponent<Collider>(); if (col) Destroy(col);
    }

    // Grosse Welt: Wald mit Detailstufen, See, Weg, Berge am Horizont
    void BuildWorld(Transform r)
    {
        // See (Wasserflaeche in der Senke der Landschaft)
        P(PrimitiveType.Cylinder, r, LakePos + new Vector3(0, -0.35f, 0), new Vector3(LakeRadius * 2.3f, 0.01f, LakeRadius * 2.3f), "Water");
        var rl = new System.Random(8);
        for (int i = 0; i < 26; i++)
        {
            float a = i / 26f * Mathf.PI * 2f;
            var q = LakePos + new Vector3(Mathf.Cos(a) * LakeRadius * 1.05f, 0, Mathf.Sin(a) * LakeRadius * 1.02f);
            if (i % 3 == 0) NatFit(rl.Next(2) == 0 ? "rock_moss_set_01" : "rock_moss_set_02", r, q, (float)rl.NextDouble() * 360f, 0.8f + (float)rl.NextDouble(), true);
            else NatFit("fern_02", r, q, (float)rl.NextDouble() * 360f, 0.8f + (float)rl.NextDouble() * 0.4f);
        }
        var dir = new Vector3(LakePos.x, 0, LakePos.z).normalized;
        // Wald: viele Baeume, ferne Baeume werden zu einfachen Kegeln (Detailstufen) -> laeuft fluessig
        var rng = new System.Random(5);
        int placed = 0;
        for (int i = 0; i < 1200 && placed < 380; i++)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2f);
            float d = 19f + (float)rng.NextDouble() * 95f;
            var pp = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
            var flat = new Vector2(pp.x - LakePos.x, pp.z - LakePos.z);
            if (flat.magnitude < LakeRadius + 3f) continue;
            var along = Vector3.Dot(pp, dir); var off = (pp - dir * along).magnitude;
            if (along > 10f && along < LakePos.magnitude && off < 4f) continue;   // Weg frei lassen
            if (d < 30f && rng.NextDouble() < 0.4) continue;
            if (HeightAt(pp.x, pp.z) > 38f) continue;
            Tree(r, pp, 0.9f + (float)rng.NextDouble() * 0.8f);
            placed++;
        }
        // Unterholz
        for (int i = 0; i < 160; i++)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2f), d = 20f + (float)rng.NextDouble() * 80f;
            var pp = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
            if (new Vector2(pp.x - LakePos.x, pp.z - LakePos.z).magnitude < LakeRadius + 1f) continue;
            int kind = rng.Next(4);
            GameObject go = kind <= 1 ? NatFit("fern_02", r, pp, (float)rng.NextDouble() * 360f, 0.8f + (float)rng.NextDouble() * 0.6f)
                     : kind == 2 ? NatFit(rng.Next(2) == 0 ? "rock_moss_set_01" : "rock_moss_set_02", r, pp, (float)rng.NextDouble() * 360f, 1f + (float)rng.NextDouble() * 2.5f, true)
                     : NatFit("wild_rooibos_bush", r, pp, (float)rng.NextDouble() * 360f, 0.9f);
            if (go) AddCull(go, 0.012f);
        }
    }

    // Kleine Objekte in grosser Entfernung nicht mehr zeichnen
    static void AddCull(GameObject go, float screenSize)
    {
        var lod = go.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(screenSize, go.GetComponentsInChildren<Renderer>()) });
        lod.RecalculateBounds();
    }

    void BuildCamp()
    {
        campRoot = new GameObject("Lager");
        var r = campRoot.transform;
        BuildTerrain(r); groundFollow = true;
        // Feuerstelle
        var fire = new GameObject("Feuer").transform; fire.SetParent(r, false); fire.localPosition = Vector3.zero;
        BuildFire(fire);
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
            Tipi(r, new Vector3(Mathf.Cos(a) * 13.5f, 0, Mathf.Sin(a) * 13.5f), -a * Mathf.Rad2Deg + 90f, i == 1 ? 1.35f : 1f, "Tent");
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
        BuildWorld(r);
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
        // nicht in den See laufen
        var fromLake = new Vector2(p.x - LakePos.x, p.z - LakePos.z);
        if (fromLake.magnitude < LakeRadius - 0.6f) { fromLake = fromLake.normalized * (LakeRadius - 0.6f); p.x = LakePos.x + fromLake.x; p.z = LakePos.z + fromLake.y; }
        // nicht durch das Feuer laufen
        var fromFire = new Vector2(p.x, p.z);
        if (fromFire.magnitude < 1.8f) { fromFire = fromFire.normalized * 1.8f; p.x = fromFire.x; p.z = fromFire.y; }
        p.y = GroundY(p);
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
        if (kb != null && kb.f3Key.wasPressedThisFrame) overview = !overview;
        if (overview)
        {   // Vogelperspektive ueber die Landschaft
            var ov = figure.transform.position + Quaternion.Euler(0, camYaw, 0) * new Vector3(0, 55f, -95f) * camZoom;
            cam.transform.position = Vector3.Lerp(cam.transform.position, ov, 3f * Time.deltaTime);
            cam.transform.LookAt(figure.transform.position + Quaternion.Euler(0, camYaw, 0) * new Vector3(0, 0, 40f));
            return;
        }
        float hs = curHeight > 0f ? curHeight : StageHeight[figureStage];
        var want = figure.transform.position + Quaternion.Euler(0, camYaw, 0) * (new Vector3(0, 4.3f, -5.4f) * camZoom * (0.75f + 0.25f * hs));
        want.y = Mathf.Max(want.y, GroundY(want) + 0.6f);
        cam.transform.position = Vector3.Lerp(cam.transform.position, want, 8f * Time.deltaTime);
        cam.transform.LookAt(figure.transform.position + Vector3.up * 1.2f * (0.6f + 0.4f * hs));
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
        GUI.Label(new Rect(0, h - h / 12f, w - 10, h / 14f), "VERSION 14 | GPU: " + SystemInfo.graphicsDeviceName + " | API: " + SystemInfo.graphicsDeviceType + " | RP: " + (rp ? rp.name : "KEINE") + " | Qualitaet: " + QualitySettings.names[QualitySettings.GetQualityLevel()] + " | Kameras: " + cams.Length + (cams.Length > 0 ? " (enabled=" + cams[0].enabled + ", Objekte=" + FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length + ")" : ""), diagStyle);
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
        GUI.Label(new Rect(20, h - h / 20f, w, h / 22f), "WASD laufen | Shift rennen | E benutzen | I Inventar | F3 Uebersicht | Esc Menue | Mausrad/+/- Zoom | Rechte Maustaste drehen | L Level+1 (Test)", new GUIStyle(small) { alignment = TextAnchor.LowerLeft });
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
