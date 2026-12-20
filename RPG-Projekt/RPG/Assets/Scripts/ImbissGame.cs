using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Prototyp "Imbiss-Chaos": Hol Essen an den Stationen und bediene die Gaeste, bevor sie die Geduld verlieren.
// Alles wird zur Laufzeit aus Primitiven gebaut, es sind keine Szenenobjekte noetig.
public class ImbissGame : MonoBehaviour
{
    enum State { Menu, Play, Over }

    class Customer
    {
        public GameObject root, want, bar;
        public int type, slot;
        public float patience, maxPatience;
    }

    static readonly string[] Names = { "Burger", "Pommes", "Getraenk" };
    static readonly string[] MatNames = { "Red", "Yellow", "Blue" };

    const float ArenaX = 9f, ArenaZ = 6f;
    static readonly Vector3[] StationPos = { new Vector3(-5, 0, 4), new Vector3(0, 0, 4), new Vector3(5, 0, 4) };
    static readonly Vector3[] SlotPos = { new Vector3(-6, 0, -5), new Vector3(-2, 0, -5), new Vector3(2, 0, -5), new Vector3(6, 0, -5) };

    State state = State.Menu;
    Transform player;
    GameObject[] carryItems;
    Transform[] playerJoints;
    void ShowCarry(int t) { for (int i = 0; i < 3; i++) carryItems[i].SetActive(i == t); }
    int carrying = -1;
    Vector3 velocity;
    readonly List<Customer> customers = new List<Customer>();
    readonly bool[] slotUsed = new bool[4];
    float spawnTimer, eventTimer, slipperyTimer, playTime, messageTimer, shake;
    int score, lives, combo, best;
    string message = "";
    GUIStyle big, mid, small;

    // Der Imbiss-Prototyp startet nicht mehr automatisch (das Schamanenspiel ist jetzt der Standard).
    // [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        new GameObject("ImbissGame").AddComponent<ImbissGame>();
    }

    static Material Mat(string n)
    {
        var m = Resources.Load<Material>("Mats/" + n);
        return m;
    }

    GameObject Prim(PrimitiveType t, Vector3 pos, Vector3 scale, string mat, Transform parent = null)
    {
        var g = GameObject.CreatePrimitive(t);
        var col = g.GetComponent<Collider>();
        if (col) Destroy(col);
        g.transform.SetParent(parent, false);
        g.transform.position = pos;
        g.transform.localScale = scale;
        var m = Mat(mat);
        if (m) g.GetComponent<Renderer>().sharedMaterial = m;
        return g;
    }


    GameObject Part(Transform parent, PrimitiveType t, Vector3 lp, Vector3 ls, string mat)
    {
        var g = GameObject.CreatePrimitive(t);
        var col = g.GetComponent<Collider>();
        if (col) Destroy(col);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = lp;
        g.transform.localScale = ls;
        var m = Mat(mat);
        if (m) g.GetComponent<Renderer>().sharedMaterial = m;
        return g;
    }

    // Baut ein erkennbares Essen aus Einzelteilen. Hoehe ca. 1 Einheit.
    GameObject BuildItem(int type, Vector3 pos, float scale, Transform parent)
    {
        var root = new GameObject("Item" + type).transform;
        root.SetParent(parent, false);
        root.position = pos;
        root.localScale = Vector3.one * scale;
        if (type == 0) // Burger
        {
            Part(root, PrimitiveType.Sphere, new Vector3(0, 0.12f, 0), new Vector3(1.1f, 0.28f, 1.1f), "Bun");
            Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.27f, 0), new Vector3(1.05f, 0.07f, 1.05f), "Patty");
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.37f, 0), new Vector3(1.12f, 0.05f, 1.12f), "Yellow");
            Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.44f, 0), new Vector3(1.2f, 0.04f, 1.2f), "Green");
            Part(root, PrimitiveType.Sphere, new Vector3(0, 0.6f, 0), new Vector3(1.1f, 0.62f, 1.1f), "Bun");
            for (int i = 0; i < 6; i++)
            {
                float a = i * 1.047f;
                Part(root, PrimitiveType.Sphere, new Vector3(Mathf.Cos(a) * 0.3f, 0.86f - Mathf.Sin(a * 0.5f) * 0.02f, Mathf.Sin(a) * 0.3f), new Vector3(0.12f, 0.05f, 0.12f), "Cream");
            }
        }
        else if (type == 1) // Pommes
        {
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.25f, 0), new Vector3(0.8f, 0.5f, 0.45f), "Red");
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.28f, 0.23f), new Vector3(0.45f, 0.25f, 0.02f), "Cream");
            for (int i = 0; i < 7; i++)
            {
                float x = -0.3f + i * 0.1f;
                Part(root, PrimitiveType.Cube, new Vector3(x, 0.72f + (i % 3) * 0.06f, (i % 2) * 0.08f - 0.04f), new Vector3(0.09f, 0.5f + (i % 3) * 0.1f, 0.09f), "Yellow").transform.localRotation = Quaternion.Euler(0, 0, (i - 3) * 4);
            }
        }
        else // Getraenk
        {
            Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.4f, 0), new Vector3(0.55f, 0.4f, 0.55f), "Blue");
            Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.45f, 0), new Vector3(0.6f, 0.08f, 0.6f), "Cream");
            Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.82f, 0), new Vector3(0.62f, 0.03f, 0.62f), "Cream");
            Part(root, PrimitiveType.Cylinder, new Vector3(0.08f, 1.0f, 0), new Vector3(0.06f, 0.3f, 0.06f), "Red").transform.localRotation = Quaternion.Euler(0, 0, -12);
        }
        return root.gameObject;
    }

    // Baut eine Figur mit Torso, Kopf, Armen, Haenden, Beinen und Schuhen. Blickrichtung +z.
    // Gibt die Gelenke zurueck: 0 = Bein links, 1 = Bein rechts, 2 = Arm links, 3 = Arm rechts.
    Transform[] BuildHuman(Transform root, Vector3 pos, string shirt, string pants, string hair, bool chef)
    {
        var j = new Transform[4];
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? -0.2f : 0.2f;
            var hip = new GameObject("Hip").transform;
            hip.SetParent(root, false);
            hip.localPosition = pos + new Vector3(x, 1.0f, 0);
            Part(hip, PrimitiveType.Capsule, new Vector3(0, -0.45f, 0), new Vector3(0.3f, 0.47f, 0.3f), pants);
            Part(hip, PrimitiveType.Cube, new Vector3(0, -0.93f, 0.08f), new Vector3(0.3f, 0.16f, 0.5f), "Shoe");
            j[side] = hip;

            float ax = side == 0 ? -0.56f : 0.56f;
            var sh = new GameObject("Shoulder").transform;
            sh.SetParent(root, false);
            sh.localPosition = pos + new Vector3(ax, 1.9f, 0);
            Part(sh, PrimitiveType.Capsule, new Vector3(0, -0.38f, 0), new Vector3(0.22f, 0.4f, 0.22f), shirt);
            Part(sh, PrimitiveType.Sphere, new Vector3(0, -0.82f, 0), new Vector3(0.2f, 0.2f, 0.2f), "Skin");
            j[2 + side] = sh;
        }
        Part(root, PrimitiveType.Cube, pos + new Vector3(0, 1.45f, 0), new Vector3(0.82f, 0.95f, 0.46f), shirt);
        Part(root, PrimitiveType.Cube, pos + new Vector3(0, 0.98f, 0), new Vector3(0.82f, 0.14f, 0.47f), "Dark"); // Guertel
        Part(root, PrimitiveType.Cylinder, pos + new Vector3(0, 2.0f, 0), new Vector3(0.2f, 0.08f, 0.2f), "Skin"); // Hals
        Part(root, PrimitiveType.Sphere, pos + new Vector3(0, 2.4f, 0), new Vector3(0.72f, 0.78f, 0.72f), "Skin"); // Kopf
        Part(root, PrimitiveType.Sphere, pos + new Vector3(-0.37f, 2.4f, 0), new Vector3(0.1f, 0.2f, 0.12f), "Skin"); // Ohren
        Part(root, PrimitiveType.Sphere, pos + new Vector3(0.37f, 2.4f, 0), new Vector3(0.1f, 0.2f, 0.12f), "Skin");
        Part(root, PrimitiveType.Sphere, pos + new Vector3(0, 2.34f, 0.37f), new Vector3(0.12f, 0.12f, 0.12f), "Skin"); // Nase
        foreach (float ex in new[] { -0.15f, 0.15f })
        {
            Part(root, PrimitiveType.Sphere, pos + new Vector3(ex, 2.46f, 0.31f), new Vector3(0.14f, 0.15f, 0.07f), "White");
            Part(root, PrimitiveType.Sphere, pos + new Vector3(ex, 2.46f, 0.355f), new Vector3(0.07f, 0.08f, 0.04f), "Dark");
            Part(root, PrimitiveType.Cube, pos + new Vector3(ex, 2.57f, 0.33f), new Vector3(0.15f, 0.025f, 0.03f), hair); // Augenbraue
        }
        Part(root, PrimitiveType.Cube, pos + new Vector3(0, 2.2f, 0.34f), new Vector3(0.2f, 0.035f, 0.04f), "Red"); // Mund
        if (chef)
        {
            Part(root, PrimitiveType.Cylinder, pos + new Vector3(0, 2.85f, 0), new Vector3(0.62f, 0.2f, 0.62f), "White");
            Part(root, PrimitiveType.Sphere, pos + new Vector3(0, 3.12f, 0), new Vector3(0.74f, 0.4f, 0.74f), "White");
        }
        else
        {
            Part(root, PrimitiveType.Sphere, pos + new Vector3(0, 2.62f, -0.06f), new Vector3(0.78f, 0.44f, 0.8f), hair);
        }
        return j;
    }

    GameObject BuildGuest(Transform root, Vector3 pos, int look)
    {
        string[] shirts = { "Red", "Blue", "Green", "Yellow", "Purple" };
        string[] pants = { "Jeans", "Dark", "Jeans", "Patty", "Dark" };
        string[] hair = { "Dark", "Patty", "Yellow", "Red", "Dark" };
        BuildHuman(root, pos, shirts[look % 5], pants[look % 5], hair[(look * 3) % 5], false);
        return null;
    }

    void Start()
    {
        best = PlayerPrefs.GetInt("best", 0);
        QualitySettings.SetQualityLevel(0, true);
        Debug.Log("DIAG pipeline=" + (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.name : "none") + " cams=" + Camera.allCamerasCount + " mat=" + (Mat("Floor") != null));
        var cam = Camera.main;
        if (cam == null) { cam = new GameObject("Cam").AddComponent<Camera>(); cam.tag = "MainCamera"; }
        cam.transform.position = new Vector3(0, 15, -10.5f);
        cam.transform.LookAt(new Vector3(0, 0, -0.5f));
        cam.backgroundColor = new Color(0.12f, 0.12f, 0.16f);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.orthographic = false;
        cam.fieldOfView = 50;

        if (FindFirstObjectByType<Light>() == null)
        {
            var l = new GameObject("Light").AddComponent<Light>();
            l.type = LightType.Directional;
            l.transform.rotation = Quaternion.Euler(55, -25, 0);
        }

        Prim(PrimitiveType.Cube, new Vector3(0, -0.3f, 0), new Vector3(ArenaX * 2 + 2, 0.5f, ArenaZ * 2 + 4), "Floor");
        for (int x = -9; x < 9; x++)
            for (int z = -7; z < 6; z++)
                Prim(PrimitiveType.Cube, new Vector3(x + 0.5f, -0.02f, z + 0.5f), new Vector3(0.96f, 0.06f, 0.96f), ((x + z) & 1) == 0 ? "Floor" : "Floor2");
        Prim(PrimitiveType.Cube, new Vector3(0, 2f, 7.2f), new Vector3(20f, 4.5f, 0.5f), "Wall");
        Prim(PrimitiveType.Cube, new Vector3(-10.2f, 1f, 0.5f), new Vector3(0.5f, 2.5f, 15f), "Wall");
        Prim(PrimitiveType.Cube, new Vector3(10.2f, 1f, 0.5f), new Vector3(0.5f, 2.5f, 15f), "Wall");
        Prim(PrimitiveType.Cube, new Vector3(0, 0.08f, 7f), new Vector3(20f, 0.3f, 0.2f), "Counter");
        // Theke vor den Gaesten
        Prim(PrimitiveType.Cube, new Vector3(0, 0.5f, -3.9f), new Vector3(15, 1f, 0.8f), "Counter");
        Prim(PrimitiveType.Cube, new Vector3(0, 1.04f, -3.9f), new Vector3(15.2f, 0.08f, 1.0f), "CounterTop");
        for (int i = 0; i < 3; i++)
        {
            Prim(PrimitiveType.Cube, StationPos[i] + Vector3.up * 1.23f, new Vector3(2.8f, 0.08f, 1.8f), "CounterTop");
            Prim(PrimitiveType.Cube, StationPos[i] + Vector3.up * 0.6f, new Vector3(2.6f, 1.2f, 1.6f), "Counter");
            BuildItem(i, StationPos[i] + Vector3.up * 1.2f, 1.4f, null);
        }

        player = new GameObject("Player").transform;
        player.position = Vector3.zero;
        playerJoints = BuildHuman(player, Vector3.zero, "White", "Jeans", "Dark", true);
        carryItems = new GameObject[3];
        for (int i = 0; i < 3; i++)
        {
            carryItems[i] = BuildItem(i, Vector3.zero, 0.8f, player);
            carryItems[i].transform.localPosition = new Vector3(0, 1.45f, 0.75f);
            carryItems[i].SetActive(false);
        }
    }

    void StartGame()
    {
        foreach (var c in customers) Destroy(c.root);
        customers.Clear();
        for (int i = 0; i < slotUsed.Length; i++) slotUsed[i] = false;
        score = 0; lives = 3; combo = 0; carrying = -1; playTime = 0; slipperyTimer = 0;
        spawnTimer = 1f; eventTimer = 20f;
        player.position = Vector3.zero;
        velocity = Vector3.zero;
        ShowCarry(-1);
        message = "";
        state = State.Play;
    }

    void Say(string m, float t = 2.5f) { message = m; messageTimer = t; }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        bool action = kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame;

        if (state == State.Menu || state == State.Over)
        {
            if (action) StartGame();
            return;
        }

        playTime += Time.deltaTime;
        if (messageTimer > 0) { messageTimer -= Time.deltaTime; if (messageTimer <= 0) message = ""; }

        Move(kb);
        if (action) Interact();
        UpdateCustomers();
        UpdateEvents();
        if (shake > 0) shake -= Time.deltaTime;
    }

    void Move(Keyboard kb)
    {
        Vector2 inp = Vector2.zero;
        if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) inp.x -= 1;
        if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) inp.x += 1;
        if (kb.wKey.isPressed || kb.upArrowKey.isPressed) inp.y += 1;
        if (kb.sKey.isPressed || kb.downArrowKey.isPressed) inp.y -= 1;
        if (inp.sqrMagnitude > 1) inp.Normalize();

        Vector3 target = new Vector3(inp.x, 0, inp.y) * 6.5f;
        float accel = slipperyTimer > 0 ? 1.2f : 20f;
        velocity = Vector3.MoveTowards(velocity, target, accel * Time.deltaTime * 6.5f);

        var p = player.position + velocity * Time.deltaTime;
        p.x = Mathf.Clamp(p.x, -ArenaX + 0.5f, ArenaX - 0.5f);
        p.z = Mathf.Clamp(p.z, -3f, ArenaZ - 0.5f);
        p.y = 0;
        player.position = p;
        float walk = Mathf.Clamp01(velocity.magnitude / 6.5f);
        float sw = Mathf.Sin(Time.time * 12f) * 38f * walk;
        playerJoints[0].localRotation = Quaternion.Euler(sw, 0, 0);
        playerJoints[1].localRotation = Quaternion.Euler(-sw, 0, 0);
        playerJoints[2].localRotation = Quaternion.Euler(carrying >= 0 ? -70f : -sw, 0, 0);
        playerJoints[3].localRotation = Quaternion.Euler(carrying >= 0 ? -70f : sw, 0, 0);
        if (velocity.sqrMagnitude > 0.5f)
            player.rotation = Quaternion.Slerp(player.rotation, Quaternion.LookRotation(velocity.normalized), 15 * Time.deltaTime);
    }

    void Interact()
    {
        Vector3 pp = player.position; pp.y = 0;

        // Zuerst Gaeste an der Theke
        Customer hit = null; float bestD = 3.2f;
        foreach (var c in customers)
        {
            float d = Vector3.Distance(pp, SlotPos[c.slot] + Vector3.forward * 1.2f);
            if (d < bestD) { bestD = d; hit = c; }
        }
        if (hit != null && carrying >= 0)
        {
            Deliver(hit);
            return;
        }

        for (int i = 0; i < 3; i++)
        {
            if (Vector3.Distance(pp, StationPos[i] + Vector3.back * 1f) < 2.8f)
            {
                carrying = i;
                ShowCarry(i);
                return;
            }
        }
    }

    void Deliver(Customer c)
    {
        if (c.type == carrying)
        {
            combo++;
            int pts = 10 + Mathf.RoundToInt(10 * (c.patience / c.maxPatience)) + (combo - 1) * 2;
            score += pts;
            Say("+" + pts + (combo > 2 ? "   Combo x" + combo + "!" : ""), 1.2f);
            RemoveCustomer(c);
        }
        else
        {
            combo = 0;
            score = Mathf.Max(0, score - 5);
            c.patience -= c.maxPatience * 0.25f;
            Say("Falsche Bestellung! -5", 1.5f);
            shake = 0.25f;
        }
        carrying = -1;
        ShowCarry(-1);
    }

    void RemoveCustomer(Customer c)
    {
        slotUsed[c.slot] = false;
        Destroy(c.root);
        customers.Remove(c);
    }

    void SpawnCustomer()
    {
        var free = new List<int>();
        for (int i = 0; i < slotUsed.Length; i++) if (!slotUsed[i]) free.Add(i);
        if (free.Count == 0) return;
        int slot = free[Random.Range(0, free.Count)];
        slotUsed[slot] = true;

        var c = new Customer { slot = slot, type = Random.Range(0, 3) };
        c.maxPatience = Mathf.Max(9f, 22f - playTime * 0.12f);
        c.patience = c.maxPatience;
        var root = new GameObject("Customer");
        root.transform.position = SlotPos[slot];
        BuildGuest(root.transform, Vector3.zero, Random.Range(0, 5));
        var bubble = Part(root.transform, PrimitiveType.Sphere, new Vector3(0, 4.9f, 0.1f), new Vector3(1.6f, 1.6f, 0.25f), "White");
        c.want = BuildItem(c.type, SlotPos[slot] + new Vector3(0, 4.45f, -0.1f), 1.0f, root.transform);
        c.bar = Prim(PrimitiveType.Cube, SlotPos[slot] + new Vector3(0, 5.95f, 0), new Vector3(1.8f, 0.2f, 0.2f), "Green", root.transform);
        c.root = root;
        customers.Add(c);
    }

    void UpdateCustomers()
    {
        spawnTimer -= Time.deltaTime;
        if (spawnTimer <= 0)
        {
            SpawnCustomer();
            spawnTimer = Mathf.Max(1.6f, 4.5f - playTime * 0.03f);
        }

        for (int i = customers.Count - 1; i >= 0; i--)
        {
            var c = customers[i];
            c.patience -= Time.deltaTime;
            float f = Mathf.Clamp01(c.patience / c.maxPatience);
            c.bar.transform.localScale = new Vector3(Mathf.Max(0.01f, 1.8f * f), 0.2f, 0.2f);
            var r = c.bar.GetComponent<Renderer>();
            var m = Mat(f > 0.35f ? "Green" : "Red");
            if (m) r.sharedMaterial = m;
            c.want.transform.localRotation = Quaternion.Euler(0, Mathf.Sin(Time.time * 3 + c.slot) * 15f, 0);
            if (c.patience <= 0)
            {
                RemoveCustomer(c);
                lives--;
                combo = 0;
                shake = 0.4f;
                Say("Ein Gast ist gegangen!", 1.5f);
                if (lives <= 0) { EndGame(); return; }
            }
        }
    }

    void UpdateEvents()
    {
        if (slipperyTimer > 0) slipperyTimer -= Time.deltaTime;
        eventTimer -= Time.deltaTime;
        if (eventTimer > 0) return;
        eventTimer = Random.Range(18f, 26f);
        if (Random.value < 0.5f)
        {
            slipperyTimer = 7f;
            Say("CHAOS: Glatter Boden! Du rutschst!", 3f);
        }
        else
        {
            for (int i = 0; i < 3; i++) SpawnCustomer();
            Say("CHAOS: Gaeste-Ansturm!", 3f);
        }
    }

    void EndGame()
    {
        state = State.Over;
        if (score > best) { best = score; PlayerPrefs.SetInt("best", best); PlayerPrefs.Save(); }
    }

    void LateUpdate()
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 basePos = new Vector3(0, 15, -10.5f);
        cam.transform.position = basePos + (shake > 0 ? (Vector3)Random.insideUnitCircle * 0.25f : Vector3.zero);
        cam.transform.LookAt(new Vector3(0, 0, -0.5f));
    }

    void Label(string text, Vector3 world, GUIStyle s)
    {
        var cam = Camera.main;
        if (cam == null) return;
        var sp = cam.WorldToScreenPoint(world);
        if (sp.z < 0) return;
        GUI.Label(new Rect(sp.x - 150, Screen.height - sp.y - 15, 300, 30), text, s);
    }

    void OnGUI()
    {
        int h = Screen.height;
        if (big == null)
        {
            big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            mid = new GUIStyle(big);
            small = new GUIStyle(big);
        }
        big.fontSize = h / 12; mid.fontSize = h / 28; small.fontSize = h / 42;
        big.normal.textColor = Color.white; mid.normal.textColor = Color.white; small.normal.textColor = Color.white;

        if (state == State.Menu)
        {
            GUI.Label(new Rect(0, h * 0.2f, Screen.width, h * 0.15f), "IMBISS-CHAOS", big);
            GUI.Label(new Rect(0, h * 0.4f, Screen.width, h * 0.3f),
                "Hol Essen an den Stationen oben (rot / gelb / blau)\nund bringe es dem Gast mit der passenden Farbe.\n\nWASD / Pfeiltasten = laufen     Leertaste / E = nehmen & abgeben\n\nLeertaste zum Starten", mid);
            return;
        }

        for (int i = 0; i < 3; i++) Label(Names[i], StationPos[i] + Vector3.up * 2.4f, small);
        mid.alignment = TextAnchor.UpperLeft;
        GUI.Label(new Rect(20, 10, 600, h / 20), "Punkte: " + score + "    Leben: " + new string('*', Mathf.Max(0, lives)) + "    Beste: " + best, mid);
        mid.alignment = TextAnchor.MiddleCenter;
        if (combo > 1) GUI.Label(new Rect(0, h / 20f + 10, Screen.width, h / 20), "Combo x" + combo, mid);
        if (message != "") GUI.Label(new Rect(0, h * 0.85f, Screen.width, h * 0.08f), message, mid);

        if (state == State.Over)
        {
            GUI.Label(new Rect(0, h * 0.3f, Screen.width, h * 0.15f), "GAME OVER", big);
            GUI.Label(new Rect(0, h * 0.48f, Screen.width, h * 0.2f), "Punkte: " + score + "\nBeste: " + best + "\n\nLeertaste = nochmal", mid);
        }
    }
}
