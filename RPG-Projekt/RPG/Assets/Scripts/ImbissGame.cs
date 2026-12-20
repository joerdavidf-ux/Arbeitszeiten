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
    Transform carryVisual;
    int carrying = -1;
    Vector3 velocity;
    readonly List<Customer> customers = new List<Customer>();
    readonly bool[] slotUsed = new bool[4];
    float spawnTimer, eventTimer, slipperyTimer, playTime, messageTimer, shake;
    int score, lives, combo, best;
    string message = "";
    GUIStyle big, mid, small;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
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

        Prim(PrimitiveType.Cube, new Vector3(0, -0.25f, 0), new Vector3(ArenaX * 2 + 2, 0.5f, ArenaZ * 2 + 4), "Floor");
        // Theke vor den Gaesten
        Prim(PrimitiveType.Cube, new Vector3(0, 0.5f, -3.9f), new Vector3(15, 1f, 0.8f), "Counter");
        for (int i = 0; i < 3; i++)
        {
            Prim(PrimitiveType.Cube, StationPos[i] + Vector3.up * 0.6f, new Vector3(2.6f, 1.2f, 1.6f), "Counter");
            Prim(PrimitiveType.Sphere, StationPos[i] + Vector3.up * 1.6f, Vector3.one * 0.9f, MatNames[i]);
        }

        player = Prim(PrimitiveType.Capsule, new Vector3(0, 1, 0), new Vector3(0.9f, 1f, 0.9f), "Player").transform;
        carryVisual = Prim(PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.6f, "Red", player).transform;
        carryVisual.localPosition = new Vector3(0, 1.5f, 0);
        carryVisual.gameObject.SetActive(false);
    }

    void StartGame()
    {
        foreach (var c in customers) Destroy(c.root);
        customers.Clear();
        for (int i = 0; i < slotUsed.Length; i++) slotUsed[i] = false;
        score = 0; lives = 3; combo = 0; carrying = -1; playTime = 0; slipperyTimer = 0;
        spawnTimer = 1f; eventTimer = 20f;
        player.position = new Vector3(0, 1, 0);
        velocity = Vector3.zero;
        carryVisual.gameObject.SetActive(false);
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
        p.y = 1;
        player.position = p;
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
                carryVisual.GetComponent<Renderer>().sharedMaterial = Mat(MatNames[i]);
                carryVisual.gameObject.SetActive(true);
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
        carryVisual.gameObject.SetActive(false);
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
        Prim(PrimitiveType.Capsule, SlotPos[slot] + Vector3.up * 1f, new Vector3(1f, 1f, 1f), "Customer", root.transform);
        c.want = Prim(PrimitiveType.Sphere, SlotPos[slot] + Vector3.up * 3.1f, Vector3.one * 0.9f, MatNames[c.type], root.transform);
        c.bar = Prim(PrimitiveType.Cube, SlotPos[slot] + new Vector3(0, 2.4f, 0), new Vector3(1.8f, 0.2f, 0.2f), "Green", root.transform);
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
            c.want.transform.localPosition += Vector3.zero;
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
