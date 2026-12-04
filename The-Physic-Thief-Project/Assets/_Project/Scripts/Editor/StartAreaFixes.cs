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
using Object = UnityEngine.Object;
using Random = System.Random;

// Follow-up tools for the start area that work on what is already in the scene
// (they never rebuild it, so trees and rocks moved by hand stay where they are).
public static class StartAreaFixes
{
    const string Root = "_StartArea";
    const string ReportPath = "Temp/startarea_report.txt";
    const string BackupDir = "Library/StartAreaBackup";
    const string Env = "Assets/_Project/Art/Environment/StylizedEnvironment/Art/";
    const string Parts = "Assets/_Project/Art/Environment/StartArea/";

    [MenuItem("Tools/Physics Thief/Start Area/4. Complete The Fence (fill the gaps)", false, 40)]
    public static void CompleteFence() => Run(CompleteFenceInner);

    [MenuItem("Tools/Physics Thief/Start Area/5. Even Grass Inside The Fence", false, 50)]
    public static void EvenGrass() => Run(EvenGrassInner);

    static void Run(Action<StringBuilder> a)
    {
        var log = new StringBuilder();
        try
        {
            if (EditorApplication.isPlaying) log.AppendLine("ERROR: stop Play mode first.");
            else a(log);
        }
        catch (Exception e) { log.AppendLine("EXCEPTION: " + e); }
        File.WriteAllText(ReportPath, log.ToString());
        Debug.Log("[StartArea]\n" + log);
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
    static float AngleOf(Vector3 d) { float a = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; return a < 0 ? a + 360 : a; }
    static Vector3 Dir(float deg) => new Vector3(Mathf.Sin(deg * Mathf.Deg2Rad), 0, Mathf.Cos(deg * Mathf.Deg2Rad));

    // The fence ring as it is now in the scene: posts ordered from one gate post round to the other.
    class RingNow
    {
        public Transform ringParent;
        public Vector3 C;
        public List<Transform> ordered = new List<Transform>();
        public List<float> angles = new List<float>(), radii = new List<float>();
        public float R(float ang)
        {
            // radius at an angle, from the nearest posts on both sides
            int n = angles.Count; if (n == 0) return 0;
            float bestL = 999, bestR = 999; float rl = radii[0], rr = radii[0];
            for (int i = 0; i < n; i++)
            {
                float d = Mathf.DeltaAngle(ang, angles[i]);
                if (d >= 0 && d < bestR) { bestR = d; rr = radii[i]; }
                if (d <= 0 && -d < bestL) { bestL = -d; rl = radii[i]; }
            }
            return bestL + bestR < 0.001f ? rl : Mathf.Lerp(rl, rr, bestL / (bestL + bestR));
        }
        public bool Inside(Vector3 p, float pad) { var d = Flat(p - C); return d.magnitude < R(AngleOf(d)) - pad; }
    }

    static RingNow FindRing(StringBuilder log)
    {
        var root = GameObject.Find(Root);
        if (!root) { log.AppendLine("ERROR: no _StartArea in the scene. Run '1. Build Village Entrance' first."); return null; }
        var ring = root.transform.Find("Fence_Ring/Ring");
        if (!ring) { log.AppendLine("ERROR: _StartArea/Fence_Ring/Ring not found."); return null; }
        var posts = ring.Cast<Transform>().Where(t => t.name == "Post" || t.name == "GatePost").ToList();
        if (posts.Count < 6) { log.AppendLine("ERROR: too few fence posts found."); return null; }
        var g = new RingNow { ringParent = ring };
        g.C = Vector3.zero; foreach (var p in posts) g.C += Flat(p.position); g.C /= posts.Count;
        var sorted = posts.OrderBy(p => AngleOf(Flat(p.position - g.C))).ToList();
        // the gate is the biggest angular gap between two neighbouring posts (that is where the gate posts are)
        int n = sorted.Count, gapAfter = 0; float biggest = -1;
        for (int i = 0; i < n; i++)
        {
            float a = AngleOf(Flat(sorted[i].position - g.C)), b = AngleOf(Flat(sorted[(i + 1) % n].position - g.C));
            float gap = Mathf.Repeat(b - a, 360f);
            bool gatePair = sorted[i].name == "GatePost" && sorted[(i + 1) % n].name == "GatePost";
            if (gatePair) gap += 1000f;   // prefer the real gate
            if (gap > biggest) { biggest = gap; gapAfter = i; }
        }
        for (int k = 1; k <= n; k++) g.ordered.Add(sorted[(gapAfter + k) % n]);
        foreach (var p in g.ordered) { var d = Flat(p.position - g.C); g.angles.Add(AngleOf(d)); g.radii.Add(d.magnitude); }
        return g;
    }

    static Mesh[] LoadMeshes(params string[] names) => names.Select(n => AssetDatabase.LoadAssetAtPath<Mesh>(Parts + n + ".asset")).Where(m => m).ToArray();

    static GameObject Piece(string name, Mesh m, Material mat, Vector3 pos, Quaternion rot, Vector3 scale, Transform par)
    {
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Fence piece");
        go.transform.SetParent(par, false);
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = m;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        var bc = go.AddComponent<BoxCollider>();
        bc.center = m.bounds.center; bc.size = m.bounds.size;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        return go;
    }

    // ---------------- 4. complete fence ----------------
    static void CompleteFenceInner(StringBuilder log)
    {
        var g = FindRing(log); if (g == null) return;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(Env + "Materials/_MAT_Fence.mat");
        var posts = LoadMeshes("StartArea_FencePost64", "StartArea_FencePost112");
        var rails = LoadMeshes("StartArea_FenceRail194", "StartArea_FenceRail132");
        if (!mat || posts.Length == 0 || rails.Length == 0) { log.AppendLine("ERROR: fence parts missing."); return; }
        var rng = new Random(11);
        float Rf(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        Undo.IncrementCurrentGroup(); int grp = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Complete fence");

        // 1. new posts in every gap that is wider than a normal span
        const float step = 2.3f;
        var line = new List<Vector3>();
        int added = 0;
        for (int i = 0; i < g.ordered.Count; i++)
        {
            var p = g.ordered[i].position; line.Add(p);
            if (i == g.ordered.Count - 1) break;
            var q = g.ordered[i + 1].position;
            float d = Flat(q - p).magnitude;
            int extra = Mathf.CeilToInt(d / step) - 1;
            if (d < step * 1.3f || extra < 1) continue;
            float a0 = g.angles[i], a1 = g.angles[i] + Mathf.Repeat(g.angles[i + 1] - g.angles[i], 360f);
            for (int k = 1; k <= extra; k++)
            {
                float t = (float)k / (extra + 1);
                float ang = Mathf.Lerp(a0, a1, t), rad = Mathf.Lerp(g.radii[i], g.radii[i + 1], t);
                var np = OnGround(g.C + Dir(ang) * rad);
                Piece("Post", posts[rng.Next(posts.Length)], mat, np + Vector3.down * 0.3f,
                      Quaternion.Euler(Rf(-3f, 3f), Rf(0f, 360f), Rf(-3f, 3f)), Vector3.one * Rf(0.95f, 1.08f), g.ringParent);
                line.Add(np + Vector3.down * 0.3f);
                added++;
            }
        }

        // 2. all rails again, one continuous run from gate post to gate post
        var oldRails = g.ringParent.Cast<Transform>().Where(t => t.name.StartsWith("Rail")).ToList();
        foreach (var r in oldRails) Undo.DestroyObjectImmediate(r.gameObject);
        int railN = 0;
        for (int i = 1; i < line.Count; i++)
        {
            // post positions are stored 0.3 m into the ground; rails measure from ground level
            var a = line[i - 1]; var b = line[i];
            a.y = GroundY(a); b.y = GroundY(b);
            var dir = b - a; float len = dir.magnitude;
            if (len < 0.3f) continue;
            var rot = Quaternion.LookRotation(dir / len) * Quaternion.Euler(0, 0, Rf(-2f, 2f));
            var mesh = rails[rng.Next(rails.Length)];
            float sz = len / mesh.bounds.size.z * 1.03f;
            var mid = (a + b) * 0.5f;
            Piece("Rail_Top", mesh, mat, mid + Vector3.up * Rf(1.0f, 1.1f), rot, new Vector3(1, 1, sz), g.ringParent);
            Piece("Rail_Low", rails[rng.Next(rails.Length)], mat, mid + Vector3.up * Rf(0.45f, 0.55f), rot * Quaternion.Euler(Rf(-3f, 3f), 0, 0), new Vector3(1, 1, sz), g.ringParent);
            railN += 2;
        }
        Undo.CollapseUndoOperations(grp);
        Save();
        log.AppendLine($"Fence completed: {added} posts added, {railN} rails (was {oldRails.Count}). Only the gate is open now.");
    }

    // ---------------- 5. even grass ----------------
    static void EvenGrassInner(StringBuilder log)
    {
        var g = FindRing(log); if (g == null) return;
        var root = GameObject.Find(Root);
        var rec = root.GetComponent<StartAreaRecord>();
        Undo.IncrementCurrentGroup(); int grp = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Even grass");

        // which terrain cells are the dirt square we painted (dirt now, but not dirt before)
        var plaza = new Dictionary<TerrainData, Func<Vector3, bool>>();
        int repainted = 0;
        float ringR = g.radii.Max() + 2f;
        foreach (var t in Terrain.activeTerrains.GroupBy(x => x.terrainData).Select(x => x.First()))
        {
            var td = t.terrainData; var tp = t.transform.position;
            int grassL = Array.FindIndex(td.terrainLayers, l => l && l.name == "Grass");
            if (grassL < 0) grassL = Array.FindIndex(td.terrainLayers, l => l && l.name.Contains("Grass") && !l.name.Contains("Rock"));
            int dirtL = Array.FindIndex(td.terrainLayers, l => l && l.name.Contains("LightSoil"));
            if (grassL < 0 || dirtL < 0) { log.AppendLine($"Terrain {td.name}: grass/dirt layer missing, terrain colour left as it is."); continue; }
            int res = td.alphamapResolution;
            // main backup = the ground before the start area existed (tells which dirt is ours)
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(td, out string guid, out long _);
            string key = string.IsNullOrEmpty(guid) ? td.name : guid;
            string bpath = Path.Combine(BackupDir, "terrain_" + key + ".bin");
            int bx0 = 0, bz0 = 0, bw = 0, bh = 0, bnl = 0; float[,,] before = null;
            if (File.Exists(bpath))
                using (var br = new BinaryReader(File.OpenRead(bpath)))
                {
                    bx0 = br.ReadInt32(); bz0 = br.ReadInt32(); bw = br.ReadInt32(); bh = br.ReadInt32(); bnl = br.ReadInt32();
                    before = new float[bh, bw, bnl];
                    for (int z = 0; z < bh; z++) for (int x = 0; x < bw; x++) for (int l = 0; l < bnl; l++) before[z, x, l] = br.ReadSingle();
                }
            // area of the (possibly bigger) fence ring
            int x0 = Mathf.Clamp(Mathf.FloorToInt((g.C.x - ringR - tp.x) / td.size.x * res), 0, res - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((g.C.x + ringR - tp.x) / td.size.x * res), 0, res - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((g.C.z - ringR - tp.z) / td.size.z * res), 0, res - 1);
            int z1 = Mathf.Clamp(Mathf.CeilToInt((g.C.z + ringR - tp.z) / td.size.z * res), 0, res - 1);
            int w = x1 - x0 + 1, h = z1 - z0 + 1;
            var a = td.GetAlphamaps(x0, z0, w, h);
            int L = a.GetLength(2);
            // extra backup of this area, so "Remove Start Area" can still put everything back
            Directory.CreateDirectory(BackupDir);
            using (var bwr = new BinaryWriter(File.Create(Path.Combine(BackupDir, $"terrain_{key}_extra_{DateTime.Now.Ticks}.bin"))))
            {
                bwr.Write(x0); bwr.Write(z0); bwr.Write(w); bwr.Write(h); bwr.Write(L);
                for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) for (int l = 0; l < L; l++) bwr.Write(a[z, x, l]);
            }
            Undo.RegisterCompleteObjectUndo(td, "Even grass terrain");
            var isPlaza = new bool[h, w];
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    var wp = new Vector3(tp.x + (x0 + x + 0.5f) / res * td.size.x, 0, tp.z + (z0 + z + 0.5f) / res * td.size.z);
                    int ox = x0 + x - bx0, oz = z0 + z - bz0;
                    float was = (before != null && ox >= 0 && oz >= 0 && ox < bw && oz < bh && dirtL < bnl) ? before[oz, ox, dirtL] : a[z, x, dirtL];
                    float ours = a[z, x, dirtL] - was;
                    if (ours > 0.15f) { isPlaza[z, x] = a[z, x, dirtL] > 0.45f; continue; }
                    if (!g.Inside(wp, 0f)) continue;
                    // inside the fence and not our dirt square: plain grass (old path patches go away)
                    for (int l = 0; l < L; l++) a[z, x, l] = l == grassL ? 1f : 0f;
                    repainted++;
                }
            td.SetAlphamaps(x0, z0, a);
            EditorUtility.SetDirty(td);
            int cx0 = x0, cz0 = z0, cw = w, ch = h; var tpos = tp; var tsize = td.size;
            plaza[td] = p =>
            {
                int cx = Mathf.FloorToInt((p.x - tpos.x) / tsize.x * res) - cx0, cz = Mathf.FloorToInt((p.z - tpos.z) / tsize.z * res) - cz0;
                return cx >= 0 && cz >= 0 && cx < cw && cz < ch && isPlaza[cz, cx];
            };
        }
        bool OnPlaza(Vector3 p) => plaza.Values.Any(f => f(p));
        log.AppendLine($"Terrain inside the fence made plain grass: {repainted} cells.");

        // old scattered grass / clover / flowers inside the fence → hidden, our earlier tufts inside → removed
        int hidden = 0, removed = 0;
        var roots = new HashSet<GameObject>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            var pr = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
            if (pr) roots.Add(pr);
        }
        foreach (var go in roots)
        {
            if (!IsVegetation(go) || !g.Inside(go.transform.position, -0.5f)) continue;
            if (go.transform.IsChildOf(root.transform))
            {
                var par = go.transform.parent;
                if (par && par.name == "Grass") { Undo.DestroyObjectImmediate(go); removed++; }
                continue;   // hand-placed decoration stays
            }
            if (go.transform.root.name == "Magnet Pack Ground" || go.transform.root.name == "AppleTrees") continue;
            Undo.RecordObject(go, "Hide"); go.SetActive(false);
            if (rec && !rec.hiddenObjects.Contains(go)) rec.hiddenObjects.Add(go);
            hidden++;
        }
        if (rec) EditorUtility.SetDirty(rec);
        var oldLawn = root.transform.Find("Decoration/Lawn");
        if (oldLawn) Undo.DestroyObjectImmediate(oldLawn.gameObject);
        log.AppendLine($"Old grass inside the fence: {hidden} hidden, {removed} earlier tufts removed.");

        // things the grass must not grow through (houses, props, rocks, trees...)
        var solids = new List<Bounds>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (r is ParticleSystemRenderer || r.GetComponentInParent<Terrain>()) continue;
            if (r.transform.root.name == "Player" || r.transform.root.name == "_Island") continue;
            var pr = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
            if (pr && IsVegetation(pr)) continue;
            var b = r.bounds;
            if (Mathf.Max(b.size.x, b.size.z) > 60f || b.size.y < 0.3f) continue;
            if (b.min.y > GroundY(b.center) + 1.5f) continue;   // tree crowns, birds
            if (!g.Inside(b.center, -3f)) continue;
            solids.Add(b);
        }

        // new even lawn: one grass clump on a jittered grid
        var grass = AssetDatabase.LoadAssetAtPath<GameObject>(Env + "Vegetation/Prefabs/Grass/Grass.prefab");
        var grassSmall = AssetDatabase.LoadAssetAtPath<GameObject>(Env + "Vegetation/Prefabs/GroundVegetation/GrassSmall.prefab");
        if (!grass) { log.AppendLine("ERROR: Grass prefab missing."); return; }
        Vector3 baseScale = grass.transform.localScale, baseSmall = grassSmall ? grassSmall.transform.localScale : Vector3.one;
        foreach (var tr in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (tr.IsChildOf(root.transform) || !PrefabUtility.IsOutermostPrefabInstanceRoot(tr.gameObject)) continue;
            var src = PrefabUtility.GetCorrespondingObjectFromSource(tr.gameObject);
            if (src == grass) baseScale = tr.localScale;
            if (grassSmall && src == grassSmall) baseSmall = tr.localScale;
        }
        var lawn = new GameObject("Lawn");
        Undo.RegisterCreatedObjectUndo(lawn, "Lawn");
        var deco = root.transform.Find("Decoration"); if (deco == null) deco = root.transform;
        lawn.transform.SetParent(deco, false);
        var rng = new Random(5);
        float Rf(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        float rMax = g.radii.Max() + 1f; const float spacing = 0.7f;
        int placed = 0;
        for (float x = -rMax; x <= rMax; x += spacing)
            for (float z = -rMax; z <= rMax; z += spacing)
            {
                var p = g.C + new Vector3(x + Rf(-0.25f, 0.25f), 0, z + Rf(-0.25f, 0.25f));
                if (!g.Inside(p, 0.5f) || OnPlaza(p)) continue;
                bool blocked = false;
                foreach (var b in solids)
                {
                    var bb = b; bb.Expand(new Vector3(0.3f, 100f, 0.3f));
                    if (bb.Contains(new Vector3(p.x, bb.center.y, p.z))) { blocked = true; break; }
                }
                if (blocked) continue;
                bool small = false;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(small ? grassSmall : grass, lawn.transform);
                go.transform.position = OnGround(p);
                go.transform.rotation = Quaternion.Euler(0, Rf(0, 360), 0);
                go.transform.localScale = (small ? baseSmall : baseScale) * Rf(0.95f, 1.08f);
                placed++;
            }
        Undo.CollapseUndoOperations(grp);
        AssetDatabase.SaveAssets();
        Save();
        log.AppendLine($"Even lawn: {placed} grass clumps every {spacing} m inside the fence (dirt square, houses and props left clear).");
    }

    // ---------------- 6. round / oval, bigger fence ----------------
    [MenuItem("Tools/Physics Thief/Start Area/6. Make The Fence Round And Bigger", false, 60)]
    public static void Reshape() => Run(ReshapeInner);

    const float ReshapeScale = 1.3f;   // how much bigger than the current fence
    const float IslandRadius = 60f, IslandMargin = 6f;

    static void ReshapeInner(StringBuilder log)
    {
        var g = FindRing(log); if (g == null) return;
        var root = GameObject.Find(Root);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(Env + "Materials/_MAT_Fence.mat");
        var posts = LoadMeshes("StartArea_FencePost64", "StartArea_FencePost112");
        var rails = LoadMeshes("StartArea_FenceRail194", "StartArea_FenceRail132");
        if (!mat || posts.Length == 0 || rails.Length == 0) { log.AppendLine("ERROR: fence parts missing."); return; }
        var sea = GameObject.Find("_Island/Sea");
        var I = sea ? Flat(sea.transform.position) : g.C;

        // gate direction = between the two gate posts
        var gates = g.ringParent.Cast<Transform>().Where(t => t.name == "GatePost").ToList();
        Vector3 gateMid = gates.Count >= 2 ? Flat((gates[0].position + gates[1].position) * 0.5f) : Flat(g.ordered[0].position);
        float gateAng = AngleOf(gateMid - g.C);

        // main axes of the current fence (so the oval follows its shape), then bigger
        float sxx = 0, szz = 0, sxz = 0;
        foreach (var p in g.ordered) { var d = Flat(p.position - g.C); sxx += d.x * d.x; szz += d.z * d.z; sxz += d.x * d.z; }
        float theta = 0.5f * Mathf.Atan2(2 * sxz, sxx - szz);
        var U = new Vector3(Mathf.Cos(theta), 0, Mathf.Sin(theta)); var V = new Vector3(-U.z, 0, U.x);
        float a = 0, b = 0;
        foreach (var p in g.ordered) { var d = Flat(p.position - g.C); a = Mathf.Max(a, Mathf.Abs(Vector3.Dot(d, U))); b = Mathf.Max(b, Mathf.Abs(Vector3.Dot(d, V))); }
        a *= ReshapeScale; b *= ReshapeScale;
        if (a > b * 1.35f) a = b * 1.35f; if (b > a * 1.35f) b = a * 1.35f;   // keep it a gentle oval
        var C = g.C;
        // stay on the island: first slide away from the sea, then shrink if still needed
        bool Fits() { for (int i = 0; i < 72; i++) { float t = i * Mathf.PI * 2 / 72; var p = C + U * a * Mathf.Cos(t) + V * b * Mathf.Sin(t); if (Flat(p - I).magnitude > IslandRadius - IslandMargin) return false; } return true; }
        int guard = 0;
        while (!Fits() && guard++ < 400)
        {
            if (Flat(C - g.C).magnitude < 12f && Flat(I - C).magnitude > 0.5f) C += Flat(I - C).normalized * 0.5f;
            else { a *= 0.98f; b *= 0.98f; }
        }
        log.AppendLine($"Fence oval: centre {C:F1}, half sizes {a:F1} x {b:F1} m (was about {g.radii.Min():F1}–{g.radii.Max():F1} m radius).");

        Undo.IncrementCurrentGroup(); int grp = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Round fence");
        var fenceRoot = g.ringParent.parent;
        foreach (var t in fenceRoot.Cast<Transform>().ToList()) Undo.DestroyObjectImmediate(t.gameObject);

        // walk the oval by distance, gate left open
        Vector3 E(float t) => OnGround(C + U * a * Mathf.Cos(t) + V * b * Mathf.Sin(t));
        float gateT = 0; float bestDot = -2;
        for (int i = 0; i < 3600; i++) { float t = i * Mathf.PI * 2 / 3600; float d = Vector3.Dot(Flat(E(t) - C).normalized, Dir(gateAng)); if (d > bestDot) { bestDot = d; gateT = t; } }
        const float step = 2.3f, gateWidth = 4.5f;
        var pts = new List<Vector3>();
        float circ = 0; { var prev = E(0); for (int i = 1; i <= 720; i++) { var q = E(i * Mathf.PI * 2 / 720); circ += Flat(q - prev).magnitude; prev = q; } }
        float dt = Mathf.PI * 2 / 4000f;
        float tStart = gateT + gateWidth * 0.5f / circ * Mathf.PI * 2, tEnd = gateT + Mathf.PI * 2 - gateWidth * 0.5f / circ * Mathf.PI * 2;
        pts.Add(E(tStart)); float acc = 0; var last = E(tStart);
        for (float t = tStart + dt; t < tEnd; t += dt)
        {
            var q = E(t); acc += Flat(q - last).magnitude; last = q;
            if (acc >= step) { pts.Add(q); acc = 0; }
        }
        if (Flat(pts[pts.Count - 1] - E(tEnd)).magnitude < step * 0.5f) pts.RemoveAt(pts.Count - 1);
        pts.Add(E(tEnd));

        var rng = new Random(23);
        float Rf(float x, float y) => x + (float)rng.NextDouble() * (y - x);
        void Line(List<Vector3> P, string name, bool gateEnds)
        {
            var par = new GameObject(name); Undo.RegisterCreatedObjectUndo(par, "Fence"); par.transform.SetParent(fenceRoot, false);
            for (int i = 0; i < P.Count; i++)
            {
                bool big = gateEnds && (i == 0 || i == P.Count - 1);
                Piece(big ? "GatePost" : "Post", posts[rng.Next(posts.Length)], mat, P[i] + Vector3.down * 0.3f,
                      Quaternion.Euler(Rf(-3f, 3f), Rf(0f, 360f), Rf(-3f, 3f)), big ? new Vector3(1.3f, 1.45f, 1.3f) : Vector3.one * Rf(0.95f, 1.08f), par.transform);
                if (i == 0) continue;
                var p0 = P[i - 1]; var dir = P[i] - p0; float len = dir.magnitude; if (len < 0.3f) continue;
                var rot = Quaternion.LookRotation(dir / len) * Quaternion.Euler(0, 0, Rf(-2f, 2f));
                var mesh = rails[rng.Next(rails.Length)]; float sz = len / mesh.bounds.size.z * 1.03f; var mid = (p0 + P[i]) * 0.5f;
                Piece("Rail_Top", mesh, mat, mid + Vector3.up * Rf(1.0f, 1.1f), rot, new Vector3(1, 1, sz), par.transform);
                Piece("Rail_Low", rails[rng.Next(rails.Length)], mat, mid + Vector3.up * Rf(0.45f, 0.55f), rot * Quaternion.Euler(Rf(-3f, 3f), 0, 0), new Vector3(1, 1, sz), par.transform);
            }
        }
        Line(pts, "Ring", true);
        // short wings outwards from the gate posts
        var gp = E(gateT); var outDir = Flat(gp - C).normalized;
        foreach (var (end, side) in new[] { (pts[0], 1f), (pts[pts.Count - 1], -1f) })
        {
            var tangent = Flat(end - gp).normalized;
            var wdir = (outDir * 0.75f + tangent * 0.65f).normalized;
            Line(new List<Vector3> { end, OnGround(end + wdir * step), OnGround(end + wdir * step * 2) }, side > 0 ? "Wing_A" : "Wing_B", false);
        }

        // player (and spawn point) to the new gate, looking in
        var player = Object.FindFirstObjectByType<PhysicsThief.Player.PlayerController>();
        if (player)
        {
            var P0 = OnGround(gp + outDir * 1.2f) + Vector3.up * 0.1f;
            var look = Quaternion.LookRotation(Flat(C - P0).normalized);
            var cc = player.GetComponent<CharacterController>(); bool en = cc && cc.enabled; if (cc) cc.enabled = false;
            Undo.RecordObject(player.transform, "Move player"); player.transform.SetPositionAndRotation(P0, look);
            if (cc) cc.enabled = en;
            var lm = Object.FindFirstObjectByType<LevelManager>();
            Transform spawn = null;
            if (lm) { var sp = new SerializedObject(lm).FindProperty("defaultSpawnPoint"); if (sp != null) spawn = sp.objectReferenceValue as Transform; }
            if (!spawn) { var sg = GameObject.Find("SpawnPoint"); if (sg) spawn = sg.transform; }
            if (spawn) { Undo.RecordObject(spawn, "Move spawn"); spawn.SetPositionAndRotation(P0, look); }
            log.AppendLine($"Player and spawn point moved to the new gate {P0:F1}.");
        }
        Undo.CollapseUndoOperations(grp);
        Save();
        log.AppendLine($"Fence rebuilt as an oval: {pts.Count} posts, no gaps except the gate. Run 5 again to grass the new area.");
    }

    // ---------------- 7. clean grass + wide dirt paths to the houses ----------------
    [MenuItem("Tools/Physics Thief/Start Area/7. Clean Grass + Paths To Houses", false, 70)]
    public static void Paths() => Run(PathsInner);

    static void PathsInner(StringBuilder log)
    {
        var g = FindRing(log); if (g == null) return;
        var root = GameObject.Find(Root);
        var rec = root.GetComponent<StartAreaRecord>();
        Undo.IncrementCurrentGroup(); int grp = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Paths to houses");

        // 1. clean grass: remove the grass clumps we added inside the fence (the plain terrain grass stays)
        int removed = 0;
        var lawn = root.transform.Find("Decoration/Lawn");
        if (lawn) { removed += lawn.childCount; Undo.DestroyObjectImmediate(lawn.gameObject); }
        var tufts = root.transform.Find("Decoration/Grass");
        if (tufts)
            foreach (var t in tufts.Cast<Transform>().ToList())
                if (g.Inside(t.position, -0.5f)) { Undo.DestroyObjectImmediate(t.gameObject); removed++; }
        log.AppendLine($"Removed {removed} grass clumps inside the fence (clean terrain grass only now).");

        // 2. where the paths go: gate → middle → every visible house door
        var gates = g.ringParent.Cast<Transform>().Where(t => t.name == "GatePost").ToList();
        Vector3 gate = gates.Count >= 2 ? Flat((gates[0].position + gates[1].position) * 0.5f) : Flat(g.ordered[0].position);
        var mid = g.C;
        float avgR = g.radii.Average();
        var segs = new List<(Vector3 a, Vector3 b)> { (gate + Flat(gate - mid).normalized * 2f, mid) };
        var village = GameObject.Find("Village");
        var houseBounds = new List<Bounds>();
        if (village)
            foreach (Transform h in village.transform)
            {
                if (!h.gameObject.activeInHierarchy || !h.name.StartsWith("House")) continue;
                var rs = h.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue;
                var hb = rs[0].bounds; foreach (var r in rs) hb.Encapsulate(r.bounds);
                houseBounds.Add(hb);
                var door = h.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Door");
                var target = Flat(door ? door.position : hb.center);
                // stop a little in front of the door, on the side facing the middle
                segs.Add((mid, target + Flat(mid - target).normalized * 1.0f));
                log.AppendLine($"  path to {h.name} ({target:F1})");
            }
        float plazaR = Mathf.Clamp(avgR * 0.33f, 7f, 14f);
        var off = new Vector2(Random01() * 100f, Random01() * 100f);
        float Noise(float a, float b) => Mathf.PerlinNoise(off.x + a * 0.15f, off.y + b * 0.15f) - 0.5f;
        float Smooth(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3 - 2 * t); }
        float Dirt(Vector3 p)
        {
            p = Flat(p);
            var d = p - mid; float ang = AngleOf(d);
            float pr = plazaR * (1f + Noise(ang * 0.2f, 5f) * 0.3f);
            float best = 1 - Smooth(pr - 2f, pr, d.magnitude);
            foreach (var (a, b) in segs)
            {
                var ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.01f, ab.sqrMagnitude));
                float ds = (p - (a + ab * t)).magnitude;
                float half = 3.0f + Noise(t * 8f + a.x, b.z) * 1.4f;   // wide road
                best = Mathf.Max(best, 1 - Smooth(half - 1.2f, half, ds));
            }
            return best * (g.Inside(p, 0.8f) ? 1f : 0f);
        }

        // 3. paint the dirt on the terrain (with a backup so "Remove" can undo it)
        int painted = 0;
        float ringR = g.radii.Max() + 2f;
        foreach (var t in Terrain.activeTerrains.GroupBy(x => x.terrainData).Select(x => x.First()))
        {
            var td = t.terrainData; var tp = t.transform.position;
            int dirtL = Array.FindIndex(td.terrainLayers, l => l && l.name.Contains("LightSoil"));
            if (dirtL < 0) { log.AppendLine("No LightSoil layer on " + td.name + ", run 1 first."); continue; }
            int res = td.alphamapResolution;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((g.C.x - ringR - tp.x) / td.size.x * res), 0, res - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((g.C.x + ringR - tp.x) / td.size.x * res), 0, res - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((g.C.z - ringR - tp.z) / td.size.z * res), 0, res - 1);
            int z1 = Mathf.Clamp(Mathf.CeilToInt((g.C.z + ringR - tp.z) / td.size.z * res), 0, res - 1);
            int w = x1 - x0 + 1, h = z1 - z0 + 1;
            var a = td.GetAlphamaps(x0, z0, w, h); int L = a.GetLength(2);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(td, out string guid, out long _);
            string key = string.IsNullOrEmpty(guid) ? td.name : guid;
            Directory.CreateDirectory(BackupDir);
            using (var bwr = new BinaryWriter(File.Create(Path.Combine(BackupDir, $"terrain_{key}_extra_{DateTime.Now.Ticks}.bin"))))
            {
                bwr.Write(x0); bwr.Write(z0); bwr.Write(w); bwr.Write(h); bwr.Write(L);
                for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) for (int l = 0; l < L; l++) bwr.Write(a[z, x, l]);
            }
            Undo.RegisterCompleteObjectUndo(td, "Paint paths");
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    var wp = new Vector3(tp.x + (x0 + x + 0.5f) / res * td.size.x, 0, tp.z + (z0 + z + 0.5f) / res * td.size.z);
                    float d = Dirt(wp); if (d <= 0.001f) continue;
                    for (int l = 0; l < L; l++) a[z, x, l] = Mathf.Max(a[z, x, l] * (1 - d), l == dirtL ? d : 0f);
                    float sum = 0; for (int l = 0; l < L; l++) sum += a[z, x, l];
                    if (sum > 0) for (int l = 0; l < L; l++) a[z, x, l] /= sum;
                    painted++;
                }
            td.SetAlphamaps(x0, z0, a);
            EditorUtility.SetDirty(td);
        }
        log.AppendLine($"Dirt square (radius {plazaR:F0} m) and {segs.Count} wide paths painted: {painted} cells.");

        // 4. any grass/flower objects still standing on the new dirt → hidden
        int hidden = 0;
        var roots = new HashSet<GameObject>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        { var pr = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject); if (pr) roots.Add(pr); }
        foreach (var go in roots)
        {
            if (!IsVegetation(go) || Dirt(go.transform.position) < 0.3f) continue;
            if (go.transform.IsChildOf(root.transform)) { Undo.DestroyObjectImmediate(go); hidden++; continue; }
            if (go.transform.root.name == "Magnet Pack Ground" || go.transform.root.name == "AppleTrees") continue;
            Undo.RecordObject(go, "Hide"); go.SetActive(false);
            if (rec && !rec.hiddenObjects.Contains(go)) rec.hiddenObjects.Add(go);
            hidden++;
        }
        if (rec) EditorUtility.SetDirty(rec);
        log.AppendLine($"Grass objects cleared from the paths: {hidden}.");
        Undo.CollapseUndoOperations(grp);
        AssetDatabase.SaveAssets();
        Save();
        log.AppendLine("Saved.");
    }

    static float Random01() => (float)new Random(Environment.TickCount).NextDouble();

    // ---------------- 8. paint a hand-drawn path layout (mask file) ----------------
    [MenuItem("Tools/Physics Thief/Start Area/8. Paint My Drawn Path Layout", false, 80)]
    public static void PaintDrawing() => Run(PaintDrawingInner);

    const string MaskPath = "Library/StartAreaBackup/path_mask.bin";

    static void PaintDrawingInner(StringBuilder log)
    {
        var g = FindRing(log); if (g == null) return;
        if (!File.Exists(MaskPath)) { log.AppendLine("ERROR: " + MaskPath + " missing."); return; }
        int nx, nz; float mx0, mz0, cell; byte[] mask;
        using (var br = new BinaryReader(File.OpenRead(MaskPath)))
        { nx = br.ReadInt32(); nz = br.ReadInt32(); mx0 = br.ReadSingle(); mz0 = br.ReadSingle(); cell = br.ReadSingle(); mask = br.ReadBytes(nx * nz); }
        float Mask(Vector3 p)
        {
            float fx = (p.x - mx0) / cell - 0.5f, fz = (p.z - mz0) / cell - 0.5f;
            int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
            if (ix < 0 || iz < 0 || ix >= nx - 1 || iz >= nz - 1) return 0f;
            float tx = fx - ix, tz = fz - iz;
            float a = mask[iz * nx + ix], b = mask[iz * nx + ix + 1], c = mask[(iz + 1) * nx + ix], d = mask[(iz + 1) * nx + ix + 1];
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), tz) / 255f;
        }
        var root = GameObject.Find(Root);
        var rec = root.GetComponent<StartAreaRecord>();
        Undo.IncrementCurrentGroup(); int grp = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Paint drawn paths");

        // short connectors so every visible house door touches the dirt
        var connectors = new List<(Vector3 a, Vector3 b)>();
        var village = GameObject.Find("Village");
        if (village)
            foreach (Transform h in village.transform)
            {
                if (!h.gameObject.activeInHierarchy || !h.name.StartsWith("House")) continue;
                var door = h.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Door");
                if (!door) continue;
                var dp = Flat(door.position);
                if (Mask(dp) > 0.5f) continue;
                Vector3 best = dp; float bd = float.MaxValue;
                for (float x = -25; x <= 25; x += 0.5f)
                    for (float z = -25; z <= 25; z += 0.5f)
                    {
                        var q = dp + new Vector3(x, 0, z);
                        if (Mask(q) > 0.7f && g.Inside(q, 1f)) { float dd = x * x + z * z; if (dd < bd) { bd = dd; best = q; } }
                    }
                if (bd < float.MaxValue) { connectors.Add((dp, best)); log.AppendLine($"  connector from {h.name} door, {Mathf.Sqrt(bd):F1} m"); }
            }
        float Dirt(Vector3 p)
        {
            p = Flat(p);
            if (!g.Inside(p, 0.6f)) return 0f;
            float best = Mask(p);
            foreach (var (a, b) in connectors)
            {
                var ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.01f, ab.sqrMagnitude));
                float ds = (p - (a + ab * t)).magnitude;
                best = Mathf.Max(best, 1f - Mathf.Clamp01((ds - 1.8f) / 0.8f));
            }
            return best;
        }

        // 1. terrain: drawing = pure dirt, everything else inside the fence = pure grass
        int dirtCells = 0, grassCells = 0;
        float ringR = g.radii.Max() + 2f;
        foreach (var t in Terrain.activeTerrains.GroupBy(x => x.terrainData).Select(x => x.First()))
        {
            var td = t.terrainData; var tp = t.transform.position;
            int dirtL = Array.FindIndex(td.terrainLayers, l => l && l.name.Contains("LightSoil"));
            int grassL = Array.FindIndex(td.terrainLayers, l => l && l.name == "Grass");
            if (dirtL < 0 || grassL < 0) { log.AppendLine("Grass or LightSoil layer missing on " + td.name); continue; }
            int res = td.alphamapResolution;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((g.C.x - ringR - tp.x) / td.size.x * res), 0, res - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((g.C.x + ringR - tp.x) / td.size.x * res), 0, res - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((g.C.z - ringR - tp.z) / td.size.z * res), 0, res - 1);
            int z1 = Mathf.Clamp(Mathf.CeilToInt((g.C.z + ringR - tp.z) / td.size.z * res), 0, res - 1);
            int w = x1 - x0 + 1, h = z1 - z0 + 1;
            var a = td.GetAlphamaps(x0, z0, w, h); int L = a.GetLength(2);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(td, out string guid, out long _);
            string key = string.IsNullOrEmpty(guid) ? td.name : guid;
            using (var bwr = new BinaryWriter(File.Create(Path.Combine(BackupDir, $"terrain_{key}_extra_{DateTime.Now.Ticks}.bin"))))
            {
                bwr.Write(x0); bwr.Write(z0); bwr.Write(w); bwr.Write(h); bwr.Write(L);
                for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) for (int l = 0; l < L; l++) bwr.Write(a[z, x, l]);
            }
            Undo.RegisterCompleteObjectUndo(td, "Paint drawn paths");
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    var wp = new Vector3(tp.x + (x0 + x + 0.5f) / res * td.size.x, 0, tp.z + (z0 + z + 0.5f) / res * td.size.z);
                    if (!g.Inside(wp, 0f)) continue;
                    float d = Mathf.Clamp01((Dirt(wp) - 0.35f) / 0.3f);   // crisp edge
                    for (int l = 0; l < L; l++) a[z, x, l] = l == dirtL ? d : l == grassL ? 1f - d : 0f;
                    if (d > 0.5f) dirtCells++; else grassCells++;
                }
            td.SetAlphamaps(x0, z0, a);
            EditorUtility.SetDirty(td);
        }
        log.AppendLine($"Terrain inside the fence: {dirtCells} dirt cells, {grassCells} grass cells.");

        // 2. grass / clover / flower objects on the dirt → hidden (ours deleted)
        int hidden = 0;
        var roots = new HashSet<GameObject>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        { var pr = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject); if (pr) roots.Add(pr); }
        foreach (var go in roots)
        {
            if (!IsVegetation(go) || !g.Inside(go.transform.position, -0.5f)) continue;
            if (go.transform.IsChildOf(root.transform)) { Undo.DestroyObjectImmediate(go); hidden++; continue; }
            if (go.transform.root.name == "Magnet Pack Ground" || go.transform.root.name == "AppleTrees") continue;
            Undo.RecordObject(go, "Hide"); go.SetActive(false);
            if (rec && !rec.hiddenObjects.Contains(go)) rec.hiddenObjects.Add(go);
            hidden++;
        }
        log.AppendLine($"Grass/clover/flower objects inside the fence removed: {hidden}.");

        // 3. big combined clover / far-grass meshes: cut out everything inside the fence
        const string TrimDir = "Assets/_Project/Art/Environment/StartArea/Trimmed";
        if (!AssetDatabase.IsValidFolder(TrimDir)) AssetDatabase.CreateFolder("Assets/_Project/Art/Environment/StartArea", "Trimmed");
        int trimmed = 0;
        foreach (var rn in new[] { "CombinedMesh-Trefle", "Distance" })
        {
            var r0 = GameObject.Find(rn); if (!r0) continue;
            foreach (var mf in r0.GetComponentsInChildren<MeshFilter>())
            {
                var src = mf.sharedMesh; if (!src) continue;
                var m = mf.transform.localToWorldMatrix;
                var verts = src.vertices;
                var nm = Object.Instantiate(src); nm.name = src.name + "_startarea";
                int removedTris = 0, keptIdx = 0;
                for (int sm = 0; sm < src.subMeshCount; sm++)
                {
                    var tris = src.GetTriangles(sm); var keep = new List<int>(tris.Length);
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        var c = (m.MultiplyPoint3x4(verts[tris[i]]) + m.MultiplyPoint3x4(verts[tris[i + 1]]) + m.MultiplyPoint3x4(verts[tris[i + 2]])) / 3f;
                        if (g.Inside(c, -1f)) { removedTris++; continue; }
                        keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]);
                    }
                    nm.SetTriangles(keep, sm); keptIdx += keep.Count;
                }
                if (removedTris == 0) { Object.DestroyImmediate(nm); continue; }
                nm.RecalculateBounds();
                AssetDatabase.CreateAsset(nm, AssetDatabase.GenerateUniqueAssetPath($"{TrimDir}/{mf.gameObject.name.Trim()}_{trimmed}.asset"));
                if (rec && !rec.trimmedFilters.Contains(mf)) { rec.trimmedFilters.Add(mf); rec.originalMeshes.Add(src); }
                Undo.RecordObject(mf, "Trim mesh"); mf.sharedMesh = nm;
                trimmed++;
                log.AppendLine($"  {rn}/{mf.gameObject.name}: removed {removedTris} triangles inside the fence");
            }
        }
        if (rec) EditorUtility.SetDirty(rec);
        Undo.CollapseUndoOperations(grp);
        AssetDatabase.SaveAssets();
        Save();
        log.AppendLine($"Trimmed {trimmed} combined meshes. Saved.");
    }

    // ---------------- 9. short grass tufts on the grass areas only ----------------
    [MenuItem("Tools/Physics Thief/Start Area/9. Short Grass On The Lawn (not on paths)", false, 90)]
    public static void ShortGrass() => Run(ShortGrassInner);

    const float ShortSpacing = 1.1f;     // distance between tufts
    const float ShortHeight = 0.45f;     // height compared to the original grass

    static void ShortGrassInner(StringBuilder log)
    {
        var g = FindRing(log); if (g == null) return;
        var root = GameObject.Find(Root);
        Undo.IncrementCurrentGroup(); int grp = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Short grass");
        var old = root.transform.Find("Decoration/ShortGrass");
        if (old) Undo.DestroyObjectImmediate(old.gameObject);

        // dirt test straight from the terrain paint
        var terrains = Terrain.activeTerrains.GroupBy(x => x.terrainData).Select(x => x.First()).ToList();
        float DirtAt(Vector3 p)
        {
            foreach (var t in terrains)
            {
                var td = t.terrainData; var tp = t.transform.position;
                int dl = Array.FindIndex(td.terrainLayers, l => l && l.name.Contains("LightSoil"));
                if (dl < 0) continue;
                int res = td.alphamapResolution;
                int cx = Mathf.FloorToInt((p.x - tp.x) / td.size.x * res), cz = Mathf.FloorToInt((p.z - tp.z) / td.size.z * res);
                if (cx < 1 || cz < 1 || cx >= res - 1 || cz >= res - 1) continue;
                var a = td.GetAlphamaps(cx - 1, cz - 1, 3, 3);
                float m = 0; for (int z = 0; z < 3; z++) for (int x = 0; x < 3; x++) m = Mathf.Max(m, a[z, x, dl]);
                return m;
            }
            return 0f;
        }
        var solids = new List<Bounds>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (r is ParticleSystemRenderer || r.GetComponentInParent<Terrain>()) continue;
            if (r.transform.root.name == "Player" || r.transform.root.name == "_Island") continue;
            var pr = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
            if (pr && IsVegetation(pr)) continue;
            var b = r.bounds;
            if (Mathf.Max(b.size.x, b.size.z) > 60f || b.size.y < 0.3f) continue;
            if (b.min.y > GroundY(b.center) + 1.5f) continue;
            if (!g.Inside(b.center, -3f)) continue;
            solids.Add(b);
        }
        var grass = AssetDatabase.LoadAssetAtPath<GameObject>(Env + "Vegetation/Prefabs/Grass/Grass.prefab");
        if (!grass) { log.AppendLine("ERROR: Grass prefab missing."); return; }
        Vector3 baseScale = grass.transform.localScale;
        foreach (var tr in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (!tr.IsChildOf(root.transform) && PrefabUtility.IsOutermostPrefabInstanceRoot(tr.gameObject) && PrefabUtility.GetCorrespondingObjectFromSource(tr.gameObject) == grass)
            { baseScale = tr.localScale; break; }
        var deco = root.transform.Find("Decoration"); if (deco == null) deco = root.transform;
        var parent = new GameObject("ShortGrass");
        Undo.RegisterCreatedObjectUndo(parent, "Short grass");
        parent.transform.SetParent(deco, false);
        var rng = new Random(9);
        float Rf(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        float rMax = g.radii.Max() + 1f; int placed = 0;
        for (float x = -rMax; x <= rMax; x += ShortSpacing)
            for (float z = -rMax; z <= rMax; z += ShortSpacing)
            {
                var p = g.C + new Vector3(x + Rf(-0.4f, 0.4f), 0, z + Rf(-0.4f, 0.4f));
                if (!g.Inside(p, 0.6f) || DirtAt(p) > 0.25f) continue;
                bool blocked = false;
                foreach (var b in solids)
                {
                    var bb = b; bb.Expand(new Vector3(0.3f, 100f, 0.3f));
                    if (bb.Contains(new Vector3(p.x, bb.center.y, p.z))) { blocked = true; break; }
                }
                if (blocked) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(grass, parent.transform);
                go.transform.position = OnGround(p);
                go.transform.rotation = Quaternion.Euler(0, Rf(0, 360), 0);
                float s = Rf(0.9f, 1.05f);
                go.transform.localScale = new Vector3(baseScale.x * s, baseScale.y * s * ShortHeight, baseScale.z * s);
                placed++;
            }
        Undo.CollapseUndoOperations(grp);
        Save();
        log.AppendLine($"Short grass: {placed} tufts at {ShortHeight * 100:F0}% height, every {ShortSpacing} m, only on grass (paths stay clean). Run again to redo.");
    }

    // ---------------- 10. soft grass (the far-grass meshes) back on the lawn, not on the paths ----------------
    [MenuItem("Tools/Physics Thief/Start Area/10. Soft Grass Like The Picture", false, 100)]
    public static void SoftGrass() => Run(SoftGrassInner);

    static void SoftGrassInner(StringBuilder log)
    {
        var g = FindRing(log); if (g == null) return;
        var root = GameObject.Find(Root);
        var rec = root.GetComponent<StartAreaRecord>();
        if (!rec) { log.AppendLine("ERROR: no record on _StartArea."); return; }
        Undo.IncrementCurrentGroup(); int grp = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Soft grass");
        var shortG = root.transform.Find("Decoration/ShortGrass");
        if (shortG) { Undo.DestroyObjectImmediate(shortG.gameObject); log.AppendLine("Removed the short tall-grass tufts from step 9."); }

        var terrains = Terrain.activeTerrains.GroupBy(x => x.terrainData).Select(x => x.First()).ToList();
        var cache = new Dictionary<TerrainData, (int dl, int res, float[,,] a)>();
        foreach (var t in terrains)
        {
            var td = t.terrainData; int dl = Array.FindIndex(td.terrainLayers, l => l && l.name.Contains("LightSoil"));
            if (dl >= 0) cache[td] = (dl, td.alphamapResolution, td.GetAlphamaps(0, 0, td.alphamapResolution, td.alphamapResolution));
        }
        float DirtAt(Vector3 p)
        {
            foreach (var t in terrains)
            {
                var td = t.terrainData; var tp = t.transform.position;
                if (!cache.TryGetValue(td, out var c)) continue;
                int cx = Mathf.FloorToInt((p.x - tp.x) / td.size.x * c.res), cz = Mathf.FloorToInt((p.z - tp.z) / td.size.z * c.res);
                float m = 0;
                for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++)
                    {
                        int x = cx + dx, z = cz + dz;
                        if (x >= 0 && z >= 0 && x < c.res && z < c.res) m = Mathf.Max(m, c.a[z, x, c.dl]);
                    }
                return m;
            }
            return 0f;
        }

        const string TrimDir = "Assets/_Project/Art/Environment/StartArea/Trimmed";
        int n = 0;
        for (int i = 0; i < rec.trimmedFilters.Count && i < rec.originalMeshes.Count; i++)
        {
            var mf = rec.trimmedFilters[i]; var src = rec.originalMeshes[i];
            if (!mf || !src || mf.transform.root.name != "Distance") continue;   // clover stays removed
            var m = mf.transform.localToWorldMatrix; var verts = src.vertices;
            var nm = Object.Instantiate(src); nm.name = src.name + "_lawn";
            int removed = 0;
            for (int sm = 0; sm < src.subMeshCount; sm++)
            {
                var tris = src.GetTriangles(sm); var keep = new List<int>(tris.Length);
                for (int k = 0; k < tris.Length; k += 3)
                {
                    var c = (m.MultiplyPoint3x4(verts[tris[k]]) + m.MultiplyPoint3x4(verts[tris[k + 1]]) + m.MultiplyPoint3x4(verts[tris[k + 2]])) / 3f;
                    bool onPath = g.Inside(c, -1f) && DirtAt(c) > 0.2f;
                    bool onFence = g.Inside(c, -1f) && !g.Inside(c, 0.4f);
                    if (onPath || onFence) { removed++; continue; }
                    keep.Add(tris[k]); keep.Add(tris[k + 1]); keep.Add(tris[k + 2]);
                }
                nm.SetTriangles(keep, sm);
            }
            nm.RecalculateBounds();
            AssetDatabase.CreateAsset(nm, AssetDatabase.GenerateUniqueAssetPath($"{TrimDir}/{mf.gameObject.name.Trim()}_lawn.asset"));
            Undo.RecordObject(mf, "Soft grass"); mf.sharedMesh = nm;
            n++;
            log.AppendLine($"  {mf.gameObject.name}: grass back on the lawn, {removed} triangles kept off the paths");
        }
        Undo.CollapseUndoOperations(grp);
        AssetDatabase.SaveAssets();
        Save();
        log.AppendLine($"Soft grass restored on {n} meshes. Saved.");
    }

    static bool IsVegetation(GameObject go)
    {
        var near = PrefabUtility.GetCorrespondingObjectFromSource(go);
        var orig = PrefabUtility.GetCorrespondingObjectFromOriginalSource(go);
        foreach (var o in new Object[] { near, orig })
        {
            if (!o) continue;
            var p = AssetDatabase.GetAssetPath(o);
            if (p.Contains("/Vegetation/") && !p.Contains("/Tree/") && !p.Contains("/Bush/")) return true;
            if (p.Contains("/MeshDistance/") || p.Contains("/MeshGrass/") || p.Contains("/Flowers/")) return true;
        }
        return false;
    }

    static void Save()
    {
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }
}
#endif
