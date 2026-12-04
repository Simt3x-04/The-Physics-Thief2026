#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PhysicsThief.Level;
using PhysicsThief.Player;
using Object = UnityEngine.Object;
using Random = System.Random;

// Village entrance layout: a wooden fence ring around the whole village (houses, props, apple trees...),
// one gate in it, the player standing in the gate looking in over an open dirt square.
// Rocks and trees outside the fence. Menu: Tools → Physics Thief → Start Area.
// Optional overrides: Temp/startarea_config.json (see Config).
[InitializeOnLoad]
public static class StartAreaTool
{
    [Serializable]
    public class Config
    {
        public float margin = 6f;              // free space between the village and the fence
        public float minRadius = 20f;
        public float maxRadius = 48f;
        public float islandRadius = 60f;
        public float entranceAngle = float.NaN; // compass degrees from the village centre (0 = +Z, 90 = +X); NaN = automatic
        public float gateWidth = 4.5f;
        public float plazaSize = 0.55f;        // dirt square radius as a fraction of the fence radius
        public int seed = 7;
        public bool hideOldFence = true;
        public bool paintDirt = true;
        public string dirtLayer = "LightSoil";
        public string[] contentRoots = { "Village", "Props", "AppleTrees", "Magnet Pack Ground" };
    }

    const string Root = "_StartArea";
    const string ConfigPath = "Temp/startarea_config.json";
    const string ReportPath = "Temp/startarea_report.txt";
    const string CmdPath = "Temp/startarea_cmd.txt";
    const string BackupDir = "Library/StartAreaBackup";
    const string Env = "Assets/_Project/Art/Environment/StylizedEnvironment/Art/";
    const string Parts = "Assets/_Project/Art/Environment/StartArea/";

    static readonly string[] Protected = { "LevelManager", "AppleTrees", "Player", "Magnet Pack Ground", "_Island", Root };

    // ---------------- command file ----------------
    static double nextPoll;
    static StartAreaTool() { EditorApplication.update += Poll; }

    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll) return;
        nextPoll = EditorApplication.timeSinceStartup + 1.0;
        if (!File.Exists(CmdPath) || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        string cmd = File.ReadAllText(CmdPath).Trim().ToLowerInvariant();
        File.Delete(CmdPath);
        if (cmd == "build") Build();
        else if (cmd == "remove") Remove();
        else if (cmd == "snap") Snapshots(true);
    }

    // ---------------- menu ----------------
    [MenuItem("Tools/Physics Thief/Start Area/1. Build Village Entrance (fence ring + gate)", false, 10)]
    public static void Build()
    {
        var log = new StringBuilder();
        try { BuildInner(log); }
        catch (Exception e) { log.AppendLine("EXCEPTION: " + e); }
        File.WriteAllText(ReportPath, log.ToString());
        Debug.Log("[StartArea]\n" + log);
    }

    [MenuItem("Tools/Physics Thief/Start Area/2. Remove Start Area (put everything back)", false, 20)]
    public static void Remove()
    {
        var log = new StringBuilder();
        try { RemoveInner(log, true); }
        catch (Exception e) { log.AppendLine("EXCEPTION: " + e); }
        File.WriteAllText(ReportPath, log.ToString());
        Debug.Log("[StartArea]\n" + log);
    }

    [MenuItem("Tools/Physics Thief/Start Area/3. Save Preview Pictures", false, 30)]
    public static void SnapMenu() => Snapshots(true);

    // ---------------- helpers ----------------
    static Config LoadConfig()
    {
        var c = new Config();
        if (File.Exists(ConfigPath)) JsonUtility.FromJsonOverwrite(File.ReadAllText(ConfigPath), c);
        return c;
    }

    static float GroundY(Vector3 p)
    {
        float best = float.NegativeInfinity;
        foreach (var t in Terrain.activeTerrains)
        {
            var td = t.terrainData; var tp = t.transform.position;
            if (p.x < tp.x || p.z < tp.z || p.x > tp.x + td.size.x || p.z > tp.z + td.size.z) continue;
            best = Mathf.Max(best, t.SampleHeight(p) + tp.y);
        }
        return float.IsNegativeInfinity(best) ? 0f : best;
    }

    static Vector3 OnGround(Vector3 p) { p.y = GroundY(p); return p; }
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    static Vector3 Dir(float deg) => new Vector3(Mathf.Sin(deg * Mathf.Deg2Rad), 0, Mathf.Cos(deg * Mathf.Deg2Rad));
    static float AngleOf(Vector3 d) { float a = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; return a < 0 ? a + 360 : a; }
    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

    static bool IsProtected(Transform t)
    {
        if (Protected.Contains(t.root.name)) return true;
        foreach (var mb in t.GetComponentsInParent<MonoBehaviour>(true))
            if (mb && mb.GetType().Namespace != null && mb.GetType().Namespace.StartsWith("PhysicsThief")) return true;
        return false;
    }

    static bool IsVegetation(GameObject go)
    {
        var near = PrefabUtility.GetCorrespondingObjectFromSource(go);
        string a = near ? AssetDatabase.GetAssetPath(near) : "";
        var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(go);
        string b = src ? AssetDatabase.GetAssetPath(src) : "";
        foreach (var p in new[] { a, b })
        {
            if (p.Contains("/Vegetation/") && !p.Contains("/Tree/") && !p.Contains("/Bush/")) return true;
            if (p.Contains("/MeshDistance/") || p.Contains("/MeshGrass/") || p.Contains("/Flowers/")) return true;
        }
        return false;
    }

    static Bounds RendererBounds(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>().Where(r => !(r is ParticleSystemRenderer)).ToArray();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.one);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }

    class Solid { public Bounds b; public Transform t; }

    // Everything solid standing on the ground that a fence post must not go through.
    static List<Solid> CollectSolids(Transform oldFence)
    {
        var list = new List<Solid>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            var t = r.transform;
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            if (t.GetComponentInParent<Terrain>()) continue;
            if (t.root.name == "_Island" || t.root.name == Root || t.root.name == "Player") continue;
            if (oldFence && t.IsChildOf(oldFence)) continue;
            var b = r.bounds;
            if (Mathf.Max(b.size.x, b.size.z) > 60f || b.size.y < 0.25f) continue;
            if (b.min.y > GroundY(b.center) + 4f) continue;          // birds, clouds
            var pr = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
            if (pr && IsVegetation(pr)) continue;
            list.Add(new Solid { b = b, t = t });
        }
        return list;
    }

    // ---------------- the ring ----------------
    class Ring
    {
        public Vector3 C;                 // village centre (y = 0)
        public float[] r = new float[90]; // radius every 4 degrees
        public float gateAngle;
        public Vector3 gate, P, look, plaza;
        public Config c; public Random rng; public Vector2 noiseOff;
        public float R(float deg)
        {
            deg = Mathf.Repeat(deg, 360f) / 4f;
            int i = Mathf.FloorToInt(deg); float f = deg - i;
            return Mathf.Lerp(r[i % 90], r[(i + 1) % 90], f);
        }
        public Vector3 Point(float deg, float offset = 0) => OnGround(C + Dir(deg) * (R(deg) + offset));
        public float Noise(float a, float b) => Mathf.PerlinNoise(noiseOff.x + a * 0.15f, noiseOff.y + b * 0.15f) - 0.5f;
        public float Inside(Vector3 p) { var d = Flat(p - C); return d.magnitude / Mathf.Max(0.01f, R(AngleOf(d))); } // <1 inside the fence
        // 0..1 how much dirt there is at p: an open square in the middle plus a path from the gate
        public float Dirt(Vector3 p)
        {
            var d = Flat(p - plaza); float ang = AngleOf(d);
            float pr = R(ang) * c.plazaSize * (1f + Noise(ang * 0.25f, 3) * 0.35f);
            float sq = 1 - Smooth(pr - 2f, pr, d.magnitude);
            var a = gate; var b = plaza;
            var ab = Flat(b - a); float t = Mathf.Clamp01(Vector3.Dot(Flat(p - a), ab) / Mathf.Max(0.01f, ab.sqrMagnitude));
            float ds = Flat(p - (a + ab * t)).magnitude;
            float half = 2.3f + Noise(t * 10f, 9) * 1.4f;
            float path = 1 - Smooth(half - 1f, half, ds);
            float keepGrass = Smooth(2.5f, 4.5f, Flat(p - P).magnitude);   // player stands on grass
            float inside = 1 - Smooth(0.85f, 0.95f, Inside(p));
            return Mathf.Max(sq, path) * keepGrass * inside;
        }
    }

    static Ring MakeRing(Config c, List<Bounds> content, Vector3 islandCenter, Vector3 houseCenter, List<Solid> solids, StringBuilder log)
    {
        var g = new Ring { c = c };
        g.rng = new Random(c.seed);
        g.noiseOff = new Vector2(c.seed * 13.1f, c.seed * 7.7f);
        var C = Vector3.zero; foreach (var b in content) C += Flat(b.center); C /= content.Count;
        g.C = C;
        // radius at each angle = farthest village object in that direction + margin
        for (int i = 0; i < 90; i++)
        {
            float ang = i * 4f; var dir = Dir(ang); float best = c.minRadius;
            foreach (var b in content)
            {
                var d = Flat(b.center - C); float rad = Mathf.Max(b.extents.x, b.extents.z);
                float dist = d.magnitude;
                float cos = dist < 0.01f ? 1f : Vector3.Dot(d / dist, dir);
                if (cos < 0.5f) continue;
                best = Mathf.Max(best, dist * cos + rad + c.margin);
            }
            g.r[i] = Mathf.Min(best, c.maxRadius);
        }
        // smooth so the fence is a soft round shape, then keep it on the island
        for (int pass = 0; pass < 3; pass++)
        {
            var n = new float[90];
            for (int i = 0; i < 90; i++) n[i] = Mathf.Max(g.r[i], (g.r[(i + 89) % 90] + g.r[i] * 2 + g.r[(i + 1) % 90]) / 4f);
            g.r = n;
        }
        for (int i = 0; i < 90; i++)
        {
            var dir = Dir(i * 4f);
            while (g.r[i] > 10f && Vector2.Distance(new Vector2(C.x + dir.x * g.r[i], C.z + dir.z * g.r[i]), new Vector2(islandCenter.x, islandCenter.z)) > c.islandRadius - 7f)
                g.r[i] -= 0.5f;
        }

        // gate: where there is room outside for the player, preferably opposite the main house
        float houseAng = AngleOf(Flat(houseCenter - C));
        float bestScore = float.MinValue, bestAng = 0;
        for (int i = 0; i < 90; i++)
        {
            float ang = float.IsNaN(c.entranceAngle) ? i * 4f : c.entranceAngle;
            var pt = g.Point(ang);
            float room = c.islandRadius - Vector2.Distance(new Vector2(pt.x, pt.z), new Vector2(islandCenter.x, islandCenter.z));
            float score = Mathf.Min(room, 14f) + 8f * Mathf.Cos((ang - houseAng - 180f) * Mathf.Deg2Rad);
            foreach (var s in solids)
            {
                var bb = s.b; bb.Expand(new Vector3(2f, 100f, 2f));
                for (float o = -3f; o <= 2f; o += 1f)
                {
                    var q = g.Point(ang, o);
                    if (bb.Contains(new Vector3(q.x, bb.center.y, q.z))) { score -= 4f; break; }
                }
            }
            float h1 = g.Point(ang - 6).y, h2 = g.Point(ang + 6).y, h3 = g.Point(ang, 4).y;
            score -= (Mathf.Max(h1, h2, h3) - Mathf.Min(h1, h2, h3)) * 4f;
            if (score > bestScore) { bestScore = score; bestAng = ang; }
            if (!float.IsNaN(c.entranceAngle)) break;
        }
        g.gateAngle = bestAng;
        g.gate = g.Point(bestAng);
        g.P = g.Point(bestAng, 1.2f);   // just outside the gate
        g.plaza = OnGround(Vector3.Lerp(C, Flat(houseCenter), 0.25f));
        var target = Vector3.Lerp(C, Flat(houseCenter), 0.45f);
        g.look = Flat(target - g.P).normalized;
        log.AppendLine($"Village centre {C:F1}, fence radius {g.r.Min():F1}–{g.r.Max():F1} m, gate at {bestAng:F0}° ({g.gate:F1})");
        return g;
    }

    // ---------------- build ----------------
    static void BuildInner(StringBuilder log)
    {
        if (EditorApplication.isPlaying) { log.AppendLine("ERROR: stop Play mode first."); return; }
        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.name.Contains("Village")) { log.AppendLine("ERROR: open VillageScene first (current: " + scene.name + ")."); return; }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Build Village Entrance");

        if (GameObject.Find(Root)) { RemoveInner(log, false); log.AppendLine("(previous start area removed first)"); }
        var c = LoadConfig();
        var player = Object.FindFirstObjectByType<PlayerController>();
        if (!player) { log.AppendLine("ERROR: no PlayerController in the scene."); return; }
        var oldFence = GameObject.Find("Fence");
        var sea = GameObject.Find("_Island/Sea");
        Vector3 islandCenter = sea ? Flat(sea.transform.position) : Flat(player.transform.position);

        // what belongs inside the fence
        var content = new List<Bounds>();
        Vector3 houseCenter = Vector3.zero; float houseSize = -1;
        log.AppendLine("Inside the fence:");
        foreach (var rn in c.contentRoots)
        {
            var root0 = GameObject.Find(rn);
            if (!root0) continue;
            var items = root0.transform.childCount > 0 ? root0.transform.Cast<Transform>().ToArray() : new[] { root0.transform };
            foreach (var t in items)
            {
                if (!t.gameObject.activeInHierarchy) continue;
                var b = RendererBounds(t);
                if (Vector2.Distance(new Vector2(b.center.x, b.center.z), new Vector2(islandCenter.x, islandCenter.z)) > c.islandRadius - 4f) continue;
                content.Add(b);
                log.AppendLine($"  {rn}/{t.name} at {b.center:F1}");
                if (rn == "Village" && b.size.x * b.size.z > houseSize) { houseSize = b.size.x * b.size.z; houseCenter = b.center; }
            }
        }
        if (content.Count == 0) { log.AppendLine("ERROR: found nothing to put inside the fence."); return; }
        if (houseSize < 0) houseCenter = content[0].center;

        var solids = CollectSolids(oldFence ? oldFence.transform : null);
        var ring = MakeRing(c, content, islandCenter, houseCenter, solids, log);

        var root = new GameObject(Root);
        Undo.RegisterCreatedObjectUndo(root, "Start Area");
        var rec = root.AddComponent<StartAreaRecord>();
        rec.chosenHouse = "ring";

        void Hide(GameObject go)
        {
            if (!go.activeSelf || rec.hiddenObjects.Contains(go)) return;
            Undo.RecordObject(go, "Hide");
            go.SetActive(false);
            rec.hiddenObjects.Add(go);
        }

        // 1. old fence → hidden (the new ring replaces it)
        if (c.hideOldFence && oldFence) { Hide(oldFence); log.AppendLine("Old fence hidden."); }

        // 2. grass and flowers standing on the new dirt
        int vegHidden = 0;
        var roots = new HashSet<GameObject>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            var pr = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
            if (pr) roots.Add(pr);
        }
        foreach (var go in roots)
        {
            if (go.transform.root.name == Root || !IsVegetation(go) || IsProtected(go.transform)) continue;
            if (ring.Dirt(go.transform.position) > 0.3f) { Hide(go); vegHidden++; }
        }
        log.AppendLine($"Hidden {vegHidden} grass/flower clumps on the dirt.");

        // 3. dirt on the terrain (and terrain grass removed there)
        if (c.paintDirt) PaintDirt(ring, c, log);

        // 4. fence ring with a gate
        var fenceRoot = new GameObject("Fence_Ring"); fenceRoot.transform.SetParent(root.transform, false);
        BuildFences(ring, fenceRoot.transform, solids, log);

        // 5. rocks, trees, bushes, grass
        var decoRoot = new GameObject("Decoration"); decoRoot.transform.SetParent(root.transform, false);
        BuildDecoration(ring, decoRoot.transform, solids, islandCenter, c, log);

        // 6. player + spawn point
        var pt = player.transform;
        rec.oldPlayerPosition = pt.position; rec.oldPlayerRotation = pt.rotation;
        var cc = player.GetComponent<CharacterController>();
        bool en = cc && cc.enabled; if (cc) cc.enabled = false;
        Undo.RecordObject(pt, "Move player");
        pt.position = ring.P + Vector3.up * 0.1f;
        pt.rotation = Quaternion.LookRotation(ring.look);
        if (cc) cc.enabled = en;
        var spawn = FindSpawn();
        if (spawn)
        {
            rec.hasSpawn = true; rec.oldSpawnPosition = spawn.position; rec.oldSpawnRotation = spawn.rotation;
            Undo.RecordObject(spawn, "Move spawn");
            spawn.position = pt.position; spawn.rotation = pt.rotation;
        }
        log.AppendLine($"Player moved {rec.oldPlayerPosition:F1} → {pt.position:F1}, facing {pt.eulerAngles.y:F0}°" + (spawn ? ", SpawnPoint too." : " (no SpawnPoint found)."));

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        log.AppendLine("Scene saved.");
        Snapshots(false);
        log.AppendLine("Preview pictures: Temp/StartArea_view.png, Temp/StartArea_behind.png, Temp/StartArea_top.png");
        var sv = SceneView.lastActiveSceneView;
        if (sv != null)
        {
            sv.orthographic = false;
            sv.LookAt(ring.P + ring.look * 10f + Vector3.up * 2f, Quaternion.LookRotation(ring.look + Vector3.down * 0.2f), 14f);
            sv.Repaint();
        }
    }

    static Transform FindSpawn()
    {
        var lm = Object.FindFirstObjectByType<LevelManager>();
        if (lm)
        {
            var p = new SerializedObject(lm).FindProperty("defaultSpawnPoint");
            if (p != null && p.objectReferenceValue) return (Transform)p.objectReferenceValue;
        }
        var go = GameObject.Find("SpawnPoint");
        return go ? go.transform : null;
    }

    // ---------------- terrain ----------------
    static IEnumerable<Terrain> UniqueTerrains() => Terrain.activeTerrains.GroupBy(t => t.terrainData).Select(g => g.First());

    static string BackupPath(TerrainData td)
    {
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(td, out string guid, out long _);
        return Path.Combine(BackupDir, "terrain_" + (string.IsNullOrEmpty(guid) ? td.name : guid) + ".bin");
    }

    static void PaintDirt(Ring g, Config c, StringBuilder log)
    {
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(Env + "Terrain/" + c.dirtLayer + ".terrainlayer");
        Directory.CreateDirectory(BackupDir);
        float rMax = g.r.Max() + 2f;
        foreach (var t in UniqueTerrains())
        {
            var td = t.terrainData; var tp = t.transform.position;
            int li = Array.FindIndex(td.terrainLayers, x => x && (x == layer || x.name.Contains(c.dirtLayer)));
            if (li < 0)
            {
                if (!layer) { log.AppendLine("Dirt layer not found, painting skipped."); return; }
                Undo.RegisterCompleteObjectUndo(td, "Add dirt layer");
                td.terrainLayers = td.terrainLayers.Concat(new[] { layer }).ToArray();
                li = td.terrainLayers.Length - 1;
                log.AppendLine($"Added terrain layer {layer.name}.");
            }
            Undo.RegisterCompleteObjectUndo(td, "Paint dirt");
            using (var bw = new BinaryWriter(File.Create(BackupPath(td))))
            {
                // --- splat (colour) map ---
                int res = td.alphamapResolution;
                int x0 = Mathf.Clamp(Mathf.FloorToInt((g.C.x - rMax - tp.x) / td.size.x * res), 0, res - 1);
                int x1 = Mathf.Clamp(Mathf.CeilToInt((g.C.x + rMax - tp.x) / td.size.x * res), 0, res - 1);
                int z0 = Mathf.Clamp(Mathf.FloorToInt((g.C.z - rMax - tp.z) / td.size.z * res), 0, res - 1);
                int z1 = Mathf.Clamp(Mathf.CeilToInt((g.C.z + rMax - tp.z) / td.size.z * res), 0, res - 1);
                int w = x1 - x0 + 1, h = z1 - z0 + 1;
                var a = td.GetAlphamaps(x0, z0, w, h);
                int nl = a.GetLength(2);
                bw.Write(x0); bw.Write(z0); bw.Write(w); bw.Write(h); bw.Write(nl);
                for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) for (int l = 0; l < nl; l++) bw.Write(a[z, x, l]);
                int painted = 0;
                for (int z = 0; z < h; z++)
                    for (int x = 0; x < w; x++)
                    {
                        var wp = new Vector3(tp.x + (x0 + x + 0.5f) / res * td.size.x, 0, tp.z + (z0 + z + 0.5f) / res * td.size.z);
                        float d = g.Dirt(wp);
                        if (d <= 0.001f) continue;
                        for (int l = 0; l < nl; l++) a[z, x, l] = Mathf.Lerp(a[z, x, l], l == li ? 1f : 0f, d);
                        painted++;
                    }
                td.SetAlphamaps(x0, z0, a);

                // --- terrain grass (detail) ---
                int dres = td.detailResolution; int nd = td.detailPrototypes.Length;
                int dx0 = Mathf.Clamp(Mathf.FloorToInt((g.C.x - rMax - tp.x) / td.size.x * dres), 0, dres - 1);
                int dx1 = Mathf.Clamp(Mathf.CeilToInt((g.C.x + rMax - tp.x) / td.size.x * dres), 0, dres - 1);
                int dz0 = Mathf.Clamp(Mathf.FloorToInt((g.C.z - rMax - tp.z) / td.size.z * dres), 0, dres - 1);
                int dz1 = Mathf.Clamp(Mathf.CeilToInt((g.C.z + rMax - tp.z) / td.size.z * dres), 0, dres - 1);
                int dw = dx1 - dx0 + 1, dh = dz1 - dz0 + 1;
                bw.Write(nd); bw.Write(dx0); bw.Write(dz0); bw.Write(dw); bw.Write(dh);
                int cleared = 0;
                for (int l = 0; l < nd; l++)
                {
                    var m = td.GetDetailLayer(dx0, dz0, dw, dh, l);
                    for (int z = 0; z < dh; z++) for (int x = 0; x < dw; x++) bw.Write(m[z, x]);
                    for (int z = 0; z < dh; z++)
                        for (int x = 0; x < dw; x++)
                        {
                            if (m[z, x] == 0) continue;
                            var wp = new Vector3(tp.x + (dx0 + x + 0.5f) / dres * td.size.x, 0, tp.z + (dz0 + z + 0.5f) / dres * td.size.z);
                            float d = g.Dirt(wp);
                            if (d > 0.3f) { m[z, x] = d > 0.7f ? 0 : m[z, x] / 3; cleared++; }
                        }
                    td.SetDetailLayer(dx0, dz0, l, m);
                }
                log.AppendLine($"Dirt painted on {td.name}: {painted} cells; terrain grass thinned in {cleared} cells.");
            }
            EditorUtility.SetDirty(td);
        }
        AssetDatabase.SaveAssets();
    }

    static void RestoreTerrain(StringBuilder log)
    {
        // extra backups made by "Even Grass" (newest first), then the original one
        if (Directory.Exists(BackupDir))
            foreach (var t in UniqueTerrains())
            {
                var td = t.terrainData;
                var stem = Path.GetFileNameWithoutExtension(BackupPath(td));
                var extras = Directory.GetFiles(BackupDir, stem + "_extra_*.bin").OrderByDescending(f => f).ToList();
                foreach (var f in extras)
                {
                    Undo.RegisterCompleteObjectUndo(td, "Restore terrain");
                    using (var br = new BinaryReader(File.OpenRead(f)))
                    {
                        int x0 = br.ReadInt32(), z0 = br.ReadInt32(), w = br.ReadInt32(), h = br.ReadInt32(), nl = br.ReadInt32();
                        var a = td.GetAlphamaps(x0, z0, w, h); int L = a.GetLength(2);
                        for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) for (int l = 0; l < nl; l++) { float v = br.ReadSingle(); if (l < L) a[z, x, l] = v; }
                        td.SetAlphamaps(x0, z0, a);
                    }
                    File.Move(f, f + ".used");
                    EditorUtility.SetDirty(td);
                }
            }
        foreach (var t in UniqueTerrains())
        {
            var td = t.terrainData; var path = BackupPath(td);
            if (!File.Exists(path)) continue;
            Undo.RegisterCompleteObjectUndo(td, "Restore terrain");
            using (var br = new BinaryReader(File.OpenRead(path)))
            {
                int x0 = br.ReadInt32(), z0 = br.ReadInt32(), w = br.ReadInt32(), h = br.ReadInt32(), nl = br.ReadInt32();
                var a = td.GetAlphamaps(x0, z0, w, h);
                int L = a.GetLength(2);
                for (int z = 0; z < h; z++) for (int x = 0; x < w; x++)
                        for (int l = 0; l < nl; l++) { float v = br.ReadSingle(); if (l < L) a[z, x, l] = v; }
                td.SetAlphamaps(x0, z0, a);
                int nd = br.ReadInt32(), dx0 = br.ReadInt32(), dz0 = br.ReadInt32(), dw = br.ReadInt32(), dh = br.ReadInt32();
                for (int l = 0; l < nd; l++)
                {
                    var m = new int[dh, dw];
                    for (int z = 0; z < dh; z++) for (int x = 0; x < dw; x++) m[z, x] = br.ReadInt32();
                    if (l < td.detailPrototypes.Length) td.SetDetailLayer(dx0, dz0, l, m);
                }
            }
            EditorUtility.SetDirty(td);
            File.Move(path, path + ".used." + DateTime.Now.Ticks);
            log.AppendLine("Terrain restored on " + td.name + ".");
        }
    }

    // ---------------- fences ----------------
    static void BuildFences(Ring g, Transform parent, List<Solid> solids, StringBuilder log)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(Env + "Materials/_MAT_Fence.mat");
        var posts = new[] { "StartArea_FencePost64", "StartArea_FencePost112" }.Select(n => AssetDatabase.LoadAssetAtPath<Mesh>(Parts + n + ".asset")).Where(m => m).ToArray();
        var rails = new[] { "StartArea_FenceRail194", "StartArea_FenceRail132" }.Select(n => AssetDatabase.LoadAssetAtPath<Mesh>(Parts + n + ".asset")).Where(m => m).ToArray();
        if (posts.Length == 0 || rails.Length == 0 || !mat) { log.AppendLine("ERROR: fence parts or material missing."); return; }
        var rng = g.rng;
        float Rf(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        bool Blocked(Vector3 p)
        {
            foreach (var s in solids)
            {
                var b = s.b; b.Expand(new Vector3(0.5f, 100f, 0.5f));
                if (b.Contains(new Vector3(p.x, b.center.y, p.z))) return true;
            }
            return false;
        }

        void Piece(string name, Mesh m, Vector3 pos, Quaternion rot, Vector3 scale, Transform par)
        {
            var go = new GameObject(name);
            go.transform.SetParent(par, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var bc = go.AddComponent<BoxCollider>();
            bc.center = m.bounds.center; bc.size = m.bounds.size;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }

        int nPosts = 0, nRails = 0, nBlocked = 0;
        void Run(List<Vector3> pts, Transform line, bool gatePostsAtEnds, bool allowBroken)
        {
            var ok = pts.Select(p => !Blocked(p)).ToList();
            for (int i = 0; i < pts.Count; i++)
            {
                if (!ok[i]) { nBlocked++; continue; }
                var p = pts[i];
                bool big = gatePostsAtEnds && (i == 0 || i == pts.Count - 1);
                var rot = Quaternion.Euler(Rf(-3f, 3f), Rf(0f, 360f), Rf(-3f, 3f));
                var sc = big ? new Vector3(1.3f, 1.45f, 1.3f) : Vector3.one * Rf(0.95f, 1.08f);
                Piece(big ? "GatePost" : "Post", posts[rng.Next(posts.Length)], p + Vector3.down * 0.3f, rot, sc, line);
                nPosts++;
                if (i == 0 || !ok[i - 1]) continue;
                if (allowBroken && rng.NextDouble() < 0.08) continue;   // an old broken span here and there
                var a = pts[i - 1]; var dir = p - a; float len = dir.magnitude;
                if (len < 0.3f) continue;
                var rRot = Quaternion.LookRotation(dir / len) * Quaternion.Euler(0, 0, Rf(-2f, 2f));
                var mesh = rails[rng.Next(rails.Length)];
                float sz = len / mesh.bounds.size.z * 1.03f;
                var mid = (a + p) * 0.5f;
                Piece("Rail_Top", mesh, mid + Vector3.up * Rf(1.0f, 1.1f), rRot, new Vector3(1, 1, sz), line);
                Piece("Rail_Low", rails[rng.Next(rails.Length)], mid + Vector3.up * Rf(0.45f, 0.55f), rRot * Quaternion.Euler(Rf(-3f, 3f), 0, 0), new Vector3(1, 1, sz), line);
                nRails += 2;
            }
        }

        // the ring, walked by distance, leaving the gate open
        float step = 2.3f;
        float halfGateDeg = g.c.gateWidth * 0.5f / g.R(g.gateAngle) * Mathf.Rad2Deg;
        float start = g.gateAngle + halfGateDeg, end = g.gateAngle + 360f - halfGateDeg;
        var ringPts = new List<Vector3> { g.Point(start) };
        float ang = start;
        while (true)
        {
            float dDeg = step / Mathf.Max(5f, g.R(ang)) * Mathf.Rad2Deg;
            if (ang + dDeg > end - dDeg * 0.4f) break;
            ang += dDeg; ringPts.Add(g.Point(ang));
        }
        ringPts.Add(g.Point(end));
        var ringLine = new GameObject("Ring").transform; ringLine.SetParent(parent, false);
        Run(ringPts, ringLine, true, true);

        // two short wings going outwards from the gate, framing the player like in the reference
        foreach (int side in new[] { -1, 1 })
        {
            var gp = g.Point(g.gateAngle + side * halfGateDeg);
            var outDir = Dir(g.gateAngle);
            var tangent = Dir(g.gateAngle + side * 90f);
            var wdir = (outDir * 0.75f + tangent * 0.65f).normalized;
            var pts = new List<Vector3> { gp };
            for (int i = 1; i <= 2; i++) pts.Add(OnGround(gp + wdir * step * i));
            var wing = new GameObject(side < 0 ? "Wing_Left" : "Wing_Right").transform; wing.SetParent(parent, false);
            Run(pts, wing, false, false);
        }
        log.AppendLine($"Fence ring: {nPosts} posts, {nRails} rails, {nBlocked} posts left out because something stands there.");
    }

    // ---------------- rocks, trees, grass ----------------
    static void BuildDecoration(Ring g, Transform parent, List<Solid> solids, Vector3 islandCenter, Config c, StringBuilder log)
    {
        var rng = g.rng;
        float Rf(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        var rocks = new[] { "Rock01", "Rock02", "Rock03", "Rock04" }.Select(n => AssetDatabase.LoadAssetAtPath<GameObject>(Env + "Prefabs/" + n + ".prefab")).Where(x => x).ToArray();
        var trees = new[] { "Tree01", "Tree02", "SmallTree" }.Select(n => AssetDatabase.LoadAssetAtPath<GameObject>(Env + "Vegetation/Prefabs/Tree/" + n + ".prefab")).Where(x => x).ToArray();
        var bushes = new[] { "Bush01", "Bush02" }.Select(n => AssetDatabase.LoadAssetAtPath<GameObject>(Env + "Vegetation/Prefabs/Bush/" + n + ".prefab")).Where(x => x).ToArray();
        var grass = AssetDatabase.LoadAssetAtPath<GameObject>(Env + "Vegetation/Prefabs/Grass/Grass.prefab");
        var grassSmall = AssetDatabase.LoadAssetAtPath<GameObject>(Env + "Vegetation/Prefabs/GroundVegetation/GrassSmall.prefab");

        var sceneScale = new Dictionary<GameObject, Vector3>();
        foreach (var r in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (r.root.name == Root || !PrefabUtility.IsOutermostPrefabInstanceRoot(r.gameObject)) continue;
            var src = PrefabUtility.GetCorrespondingObjectFromSource(r.gameObject);
            if (src && !sceneScale.ContainsKey(src) && r.lossyScale.x > 0.2f) sceneScale[src] = r.localScale;
        }
        Vector3 BaseScale(GameObject pf) => sceneScale.TryGetValue(pf, out var s) ? s : pf.transform.localScale;

        bool Free(Vector3 p, float pad)
        {
            if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(islandCenter.x, islandCenter.z)) > c.islandRadius - 4f) return false;
            if (Flat(p - g.P).magnitude < 5f) return false;   // keep the view out of the gate clear
            foreach (var s in solids)
            {
                var b = s.b; b.Expand(new Vector3(pad, 100f, pad));
                if (b.Contains(new Vector3(p.x, b.center.y, p.z))) return false;
            }
            return true;
        }

        void Place(GameObject pf, Vector3 p, float scaleMul, string group)
        {
            var gr = parent.Find(group);
            if (!gr) { gr = new GameObject(group).transform; gr.SetParent(parent, false); }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, gr);
            go.transform.position = p;
            go.transform.rotation = Quaternion.Euler(0, Rf(0, 360), 0);
            go.transform.localScale = BaseScale(pf) * scaleMul;
        }

        bool NearGate(float ang, float deg) => Mathf.Abs(Mathf.DeltaAngle(ang, g.gateAngle)) < deg;
        int rocksN = 0, treesN = 0, grassN = 0, bushN = 0;
        if (rocks.Length > 0)
            for (float a = 0; a < 360f; a += Rf(6f, 11f))
            {
                if (NearGate(a, 25f)) continue;
                float back = Mathf.Abs(Mathf.DeltaAngle(a, g.gateAngle + 180f)) / 180f; // 0 = far side
                var p = g.Point(a, Rf(2.5f, 5.5f));
                float s = Mathf.Lerp(3.2f, 1.2f, back) * Rf(0.75f, 1.25f);
                if (!Free(p, 1f + s * 0.6f)) continue;
                Place(rocks[rng.Next(rocks.Length)], p + Vector3.down * 0.15f * s, s, "Rocks");
                rocksN++;
            }
        if (trees.Length > 0)
            for (float a = Rf(0, 10); a < 360f; a += Rf(12f, 20f))
            {
                if (NearGate(a, 18f)) continue;
                var p = g.Point(a, Rf(6f, 11f));
                if (!Free(p, 3f)) continue;
                Place(trees[rng.Next(trees.Length)], p, Rf(0.85f, 1.2f), "Trees");
                treesN++;
            }
        if (bushes.Length > 0)
            for (float a = 0; a < 360f; a += Rf(10f, 18f))
            {
                if (NearGate(a, 25f)) continue;
                var p = g.Point(a, -Rf(1.0f, 2.0f));   // just inside the fence
                if (g.Dirt(p) > 0.2f || !Free(p, 1f)) continue;
                Place(bushes[rng.Next(bushes.Length)], p, Rf(0.8f, 1.1f), "Bushes");
                bushN++;
            }
        if (grass)
        {
            // tall grass around the player's feet, outside and just inside the gate
            var outDir = Dir(g.gateAngle); var side = Dir(g.gateAngle + 90f);
            for (int i = 0; i < 110; i++)
            {
                var p = OnGround(g.P + outDir * Rf(-3.5f, 4f) + side * Rf(-6f, 6f));
                if (g.Dirt(p) > 0.2f) continue;
                Place(grass, p, Rf(0.8f, 1.3f), "Grass");
                grassN++;
            }
            // tufts along the inside of the fence
            for (float a = 0; a < 360f; a += Rf(1.5f, 3.5f))
            {
                if (NearGate(a, 6f)) continue;
                var p = g.Point(a, -Rf(0.3f, 1.6f));
                if (g.Dirt(p) > 0.3f) continue;
                Place(rng.NextDouble() < 0.7 || !grassSmall ? grass : grassSmall, p, Rf(0.7f, 1.2f), "Grass");
                grassN++;
            }
        }
        log.AppendLine($"Decoration: {rocksN} rocks, {treesN} trees, {bushN} bushes, {grassN} grass clumps.");
    }

    // ---------------- remove ----------------
    static void RemoveInner(StringBuilder log, bool save)
    {
        var root = GameObject.Find(Root);
        if (!root) { log.AppendLine("Nothing to remove: no _StartArea in the scene."); return; }
        var rec = root.GetComponent<StartAreaRecord>();
        if (rec)
        {
            foreach (var go in rec.hiddenObjects.Where(x => x))
            { Undo.RecordObject(go, "Unhide"); go.SetActive(true); }
            var player = Object.FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include);
            if (player)
            {
                var cc = player.GetComponent<CharacterController>();
                bool en = cc && cc.enabled; if (cc) cc.enabled = false;
                Undo.RecordObject(player.transform, "Restore player");
                player.transform.SetPositionAndRotation(rec.oldPlayerPosition, rec.oldPlayerRotation);
                if (cc) cc.enabled = en;
            }
            var spawn = FindSpawn();
            if (spawn && rec.hasSpawn)
            { Undo.RecordObject(spawn, "Restore spawn"); spawn.SetPositionAndRotation(rec.oldSpawnPosition, rec.oldSpawnRotation); }
            for (int i = 0; i < rec.trimmedFilters.Count && i < rec.originalMeshes.Count; i++)
                if (rec.trimmedFilters[i] && rec.originalMeshes[i])
                { Undo.RecordObject(rec.trimmedFilters[i], "Restore mesh"); rec.trimmedFilters[i].sharedMesh = rec.originalMeshes[i]; }
            log.AppendLine($"Restored {rec.hiddenObjects.Count} hidden objects, {rec.trimmedFilters.Count} clover/grass meshes and the player position.");
        }
        RestoreTerrain(log);
        Undo.DestroyObjectImmediate(root);
        AssetDatabase.SaveAssets();
        if (save)
        {
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.AppendLine("Scene saved.");
        }
    }

    // ---------------- preview pictures ----------------
    static void Snapshots(bool writeReport)
    {
        var player = Object.FindFirstObjectByType<PlayerController>();
        if (!player) return;
        var pt = player.transform;
        var go = new GameObject("_StartAreaPreviewCam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        if (Camera.main) cam.CopyFrom(Camera.main);
        cam.enabled = false;
        try
        {
            cam.orthographic = false; cam.fieldOfView = 60f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 1500f;
            go.transform.SetPositionAndRotation(pt.position + Vector3.up * player.cameraHeight, pt.rotation);
            Render(cam, "Temp/StartArea_view.png");
            go.transform.SetPositionAndRotation(pt.position - pt.forward * 3.5f + Vector3.up * 2.6f, pt.rotation * Quaternion.Euler(12f, 0, 0));
            Render(cam, "Temp/StartArea_behind.png");
            cam.orthographic = true; cam.orthographicSize = 50f;
            go.transform.SetPositionAndRotation(pt.position + pt.forward * 30f + Vector3.up * 150f, Quaternion.Euler(90f, pt.eulerAngles.y, 0));
            Render(cam, "Temp/StartArea_top.png");
            if (writeReport) File.WriteAllText(ReportPath, "Preview saved. Player " + pt.position.ToString("F1"));
        }
        finally { Object.DestroyImmediate(go); }
    }

    static void Render(Camera cam, string path)
    {
        var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
        var prev = RenderTexture.active;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = prev;
        cam.targetTexture = null;
        Object.DestroyImmediate(tex);
        rt.Release(); Object.DestroyImmediate(rt);
    }
}
#endif
