using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using PhysicsThief.Core;
using PhysicsThief.Level;

namespace PhysicsThief.Enemies
{
    /// <summary>
    /// How the enemies of a wave find their way to Gino around houses, fences and trees.
    /// The ground is divided into cells, open or closed; from the cell of the player the walking distance spreads to all the
    /// others, and each enemy goes toward the cells that are nearer. One calculation serves every enemy.
    /// The WaveSpawner creates it: nothing to bake or to place in the scene. The cells are checked again all the time, a few
    /// at a time, so a gate that opens or a big object that has been moved is noticed after a couple of seconds.
    /// </summary>
    public class EnemyPathfinder : MonoBehaviour
    {
        private const float Cell = 0.8f;                // meters
        private const float Margin = 30f;               // around the spawn points
        private const float BodyRadius = 0.42f;
        private const float MaxStep = 0.75f;            // difference of height between two cells
        private const float MaxFloorAbove = 1.2f;       // floors (steps, wooden paths) up to this high over the ground count
        private const float WaterDepth = 0.6f;          // ground this far below the arena: the pond
        private const float SolidMass = 30f;            // loose objects lighter than this are simply pushed away
        private const float FirstScanBudget = 3f;       // milliseconds per frame
        private const float RescanBudget = 0.25f;
        private const int CellsPerFrame = 4000;         // of the distance calculation
        private const float RefreshTime = 0.25f;
        private const int LookAhead = 14;               // cells

        private const int Straight = 10, Diagonal = 14, NearWall = 7, Wading = 25;
        private const int Unreached = int.MaxValue;

        private static readonly int[] StepX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] StepZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

        /// <summary>The one of the current level, null if there is none.</summary>
        public static EnemyPathfinder Current { get; private set; }

        /// <summary>True once every cell has been checked.</summary>
        public bool IsReady { get; private set; }

        private readonly Collider[] touched = new Collider[24];
        private readonly RaycastHit[] hits = new RaycastHit[24];
        private readonly Stopwatch watch = new Stopwatch();
        private readonly Dictionary<Collider, bool> scenery = new Dictionary<Collider, bool>();   // what never moves

        private Bounds area;            // of the spawn points
        private Vector3 corner;
        private float level;
        private int width, depth;
        private bool[] open;
        private float[] floor;
        private int scanned;

        private Transform player;
        private int[] distance, spreading;              // the finished distances, and the ones being calculated
        private readonly List<int>[] buckets = new List<int>[32];   // cells by distance, in turn
        private int spreadAt = -1, waiting;
        private float nextSpread;

        // ---------- setup ----------

        /// <summary>
        /// Creates it for the level these points are in. Called by every spawner: if the points of another one were not
        /// all inside, the area grows and the cells are checked from the beginning.
        /// </summary>
        public static EnemyPathfinder Prepare(IReadOnlyList<Transform> points)
        {
            if (points == null) return Current;
            foreach (Transform point in points)
            {
                if (point == null) continue;
                if (Current == null)
                {
                    Current = new GameObject("EnemyPathfinder").AddComponent<EnemyPathfinder>();
                    Current.area = new Bounds(point.position, Vector3.zero);
                }
                else if (Current.open != null && Current.area.Contains(point.position)) continue;
                Current.area.Encapsulate(point.position);
                Current.open = null;
            }
            if (Current != null && Current.open == null) Current.SetArea();
            return Current;
        }

        private void SetArea()
        {
            level = area.min.y;     // the lowest spawn point: the flat part of the arena
            corner = area.min - new Vector3(Margin, 0f, Margin);
            width = Mathf.CeilToInt((area.size.x + Margin * 2f) / Cell);
            depth = Mathf.CeilToInt((area.size.z + Margin * 2f) / Cell);
            open = new bool[width * depth];
            floor = new float[width * depth];
            distance = new int[width * depth];
            spreading = new int[width * depth];
            for (int i = 0; i < distance.Length; i++) distance[i] = Unreached;
            for (int i = 0; i < buckets.Length; i++) buckets[i] = new List<int>();
            IsReady = false;
            scanned = 0;
            spreadAt = -1;
            waiting = 0;
            nextSpread = 0f;
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        private void Update()
        {
            if (open == null) return;
            Scan(IsReady ? RescanBudget : FirstScanBudget);
            if (IsReady) Spread();
        }

        // ---------- the cells ----------

        private void Scan(float milliseconds)
        {
            watch.Restart();
            do
            {
                CheckCell(scanned);
                scanned++;
                if (scanned < open.Length) continue;
                scanned = 0;
                scenery.Clear();
                IsReady = true;
                return;
            } while (watch.Elapsed.TotalMilliseconds < milliseconds);
        }

        private void CheckCell(int cell)
        {
            Vector3 point = Center(cell);
            bool found = SampleTerrain(point, out float ground);
            float top = (found ? Mathf.Max(ground, level) : level) + MaxFloorAbove;

            // A floor over the terrain: steps, a wooden path, the platform of the train
            float reach = found ? top - ground + 0.05f : MaxFloorAbove + 3f;
            int count = Physics.RaycastNonAlloc(new Vector3(point.x, top, point.z), Vector3.down, hits, reach, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (hits[i].normal.y < 0.6f || hits[i].distance <= 0f || !IsSolid(hits[i].collider)) continue;
                ground = found ? Mathf.Max(ground, hits[i].point.y) : hits[i].point.y;
                found = true;
            }

            floor[cell] = ground;
            open[cell] = found && IsFree(new Vector3(point.x, ground, point.z));
        }

        private bool IsFree(Vector3 feet)
        {
            int count = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * 0.55f, feet + Vector3.up * 1.2f, BodyRadius, touched, ~0,
                                                       QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!(touched[i] is TerrainCollider) && IsSolid(touched[i])) return false;
            return true;
        }

        /// <summary>True for what enemies have to walk around: the scenery, and big objects that are standing still.</summary>
        private bool IsSolid(Collider other)
        {
            Rigidbody body = other.attachedRigidbody;
            if (body != null && !body.isKinematic && (body.mass < SolidMass || body.linearVelocity.sqrMagnitude > 0.1f)) return false;
            if (body == null && scenery.TryGetValue(other, out bool known)) return known;

            bool solid = !(other is CharacterController)
                         && other.GetComponentInParent<HealthComponent>() == null     // enemies, Gino
                         && other.GetComponentInParent<MovingProp>() == null;         // toy car, helicopter
            if (body == null) scenery[other] = solid;
            return solid;
        }

        private static bool SampleTerrain(Vector3 point, out float height)
        {
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                Vector3 local = point - terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                if (local.x < 0f || local.z < 0f || local.x > size.x || local.z > size.z) continue;
                height = terrain.transform.position.y + terrain.SampleHeight(point);
                return true;
            }
            height = 0f;
            return false;
        }

        private Vector3 Center(int cell) =>
            new Vector3(corner.x + (cell % width + 0.5f) * Cell, 0f, corner.z + (cell / width + 0.5f) * Cell);

        private int CellAt(Vector3 point)
        {
            int x = Mathf.FloorToInt((point.x - corner.x) / Cell), z = Mathf.FloorToInt((point.z - corner.z) / Cell);
            return x < 0 || z < 0 || x >= width || z >= depth ? -1 : z * width + x;
        }

        /// <summary>The open cell nearest to the point: Gino can stand on a crate, an enemy can be pressed against a wall.</summary>
        private int OpenCellNear(Vector3 point)
        {
            int cell = CellAt(point);
            if (cell < 0 || open[cell]) return cell;

            int best = -1;
            float bestDistance = float.MaxValue;
            int cx = cell % width, cz = cell / width;
            for (int z = Mathf.Max(0, cz - 4); z <= Mathf.Min(depth - 1, cz + 4); z++)
                for (int x = Mathf.Max(0, cx - 4); x <= Mathf.Min(width - 1, cx + 4); x++)
                {
                    int other = z * width + x;
                    if (!open[other]) continue;
                    Vector3 away = Center(other) - point;
                    float d = away.x * away.x + away.z * away.z;
                    if (d >= bestDistance) continue;
                    bestDistance = d;
                    best = other;
                }
            return best;
        }

        /// <summary>The cell next to this one in direction 'side' (0-7), -1 if one cannot walk there from here.</summary>
        private int Neighbour(int cell, int side)
        {
            int x = cell % width + StepX[side], z = cell / width + StepZ[side];
            if (x < 0 || z < 0 || x >= width || z >= depth) return -1;
            int next = z * width + x;
            if (!open[next] || Mathf.Abs(floor[next] - floor[cell]) > MaxStep) return -1;
            // Diagonally only if both corners are free, otherwise the body would scrape against them
            if (side >= 4 && (!open[cell + StepX[side]] || !open[cell + StepZ[side] * width])) return -1;
            return next;
        }

        // ---------- the distance from the player ----------

        /// <summary>A few thousand cells per frame; meanwhile the previous distances stay in use.</summary>
        private void Spread()
        {
            if (spreadAt < 0)
            {
                if (Time.time < nextSpread || !BeginSpread()) return;
                nextSpread = Time.time + RefreshTime;
            }

            int left = CellsPerFrame;
            while (waiting > 0 && left > 0)
            {
                List<int> bucket = buckets[spreadAt % buckets.Length];
                while (bucket.Count > 0 && left > 0)
                {
                    int cell = bucket[bucket.Count - 1];
                    bucket.RemoveAt(bucket.Count - 1);
                    waiting--;
                    if (spreading[cell] != spreadAt) continue;     // a shorter way has been found meanwhile
                    left--;
                    SpreadFrom(cell);
                }
                if (bucket.Count == 0) spreadAt++;
            }
            if (waiting > 0) return;

            (distance, spreading) = (spreading, distance);
            spreadAt = -1;
        }

        private bool BeginSpread()
        {
            if (player == null)
            {
                GameObject found = GameObject.FindGameObjectWithTag("Player");
                if (found == null) return false;
                player = found.transform;
            }
            int start = OpenCellNear(player.position);
            if (start < 0) return false;

            for (int i = 0; i < spreading.Length; i++) spreading[i] = Unreached;
            foreach (List<int> bucket in buckets) bucket.Clear();
            spreading[start] = 0;
            buckets[0].Add(start);
            waiting = 1;
            spreadAt = 0;
            return true;
        }

        private readonly int[] around = new int[8];

        private void SpreadFrom(int cell)
        {
            bool nearWall = false;
            for (int side = 0; side < 8; side++)
            {
                around[side] = Neighbour(cell, side);
                nearWall |= side < 4 && around[side] < 0;
            }
            // Costs that only make other ways preferable: along the walls, through the pond
            int extra = nearWall ? NearWall : 0;
            for (int side = 0; side < 8; side++)
            {
                int next = around[side];
                if (next < 0) continue;
                // Always less than the number of buckets
                int cost = spreadAt + (floor[next] < level - WaterDepth ? Wading : (side < 4 ? Straight : Diagonal) + extra);
                if (cost >= spreading[next]) continue;
                spreading[next] = cost;
                buckets[cost % buckets.Length].Add(next);
                waiting++;
            }
        }

        // ---------- for the enemies ----------

        /// <summary>
        /// Where to walk to get from 'from' to the player: straight at him if nothing is in the way, otherwise the farthest
        /// point of the way that can be reached in a straight line. False if there is no way (or not known yet).
        /// </summary>
        public bool TryGetNextPoint(Vector3 from, Vector3 target, out Vector3 point)
        {
            point = target;
            if (!IsReady) return false;
            if (IsLineFree(from, target)) return true;

            int cell = OpenCellNear(from);
            if (cell < 0 || distance[cell] == Unreached) return false;

            point = Center(cell);
            for (int i = 0; i < LookAhead && distance[cell] > 0; i++)
            {
                int best = -1;
                for (int side = 0; side < 8; side++)
                {
                    int next = Neighbour(cell, side);
                    if (next >= 0 && distance[next] < (best < 0 ? distance[cell] : distance[best])) best = next;
                }
                if (best < 0) break;
                cell = best;
                if (i > 0 && !IsLineFree(from, Center(cell))) break;
                point = Center(cell);
            }
            return true;
        }

        /// <summary>True if one can walk straight from one point to the other. Also false while the cells are not ready.</summary>
        public bool IsLineFree(Vector3 from, Vector3 to)
        {
            if (!IsReady) return false;
            int last = CellAt(from);
            int end = CellAt(to);
            if (last < 0 || end < 0) return false;

            Vector3 way = to - from;
            way.y = 0f;
            int steps = Mathf.CeilToInt(way.magnitude / (Cell * 0.4f));
            for (int i = 1; i <= steps; i++)
            {
                int cell = CellAt(from + way * (i / (float)steps));
                if (cell == last) continue;
                if (cell < 0 || !open[cell] || open[last] && Mathf.Abs(floor[cell] - floor[last]) > MaxStep) return false;
                last = cell;
            }
            return true;
        }

        /// <summary>True for a dry, open place the player can be reached from; gives the height of its ground.</summary>
        public bool IsGoodPlace(Vector3 point, out float ground)
        {
            ground = 0f;
            int cell = IsReady ? CellAt(point) : -1;
            if (cell < 0 || !open[cell] || distance[cell] == Unreached || floor[cell] < level - WaterDepth) return false;
            ground = floor[cell];
            for (int side = 0; side < 4; side++)
                if (Neighbour(cell, side) < 0) return false;    // not right against a wall
            return true;
        }

#if UNITY_EDITOR
        // Select the EnemyPathfinder while playing: green = open (darker = farther from the player), red = closed.
        private void OnDrawGizmosSelected()
        {
            if (open == null) return;
            for (int i = 0; i < open.Length; i++)
            {
                if (open[i] && distance[i] == Unreached) continue;
                Gizmos.color = open[i] ? Color.Lerp(Color.green, Color.black, distance[i] / 1500f) : Color.red;
                Vector3 c = Center(i);
                c.y = floor[i] + 0.1f;
                Gizmos.DrawCube(c, new Vector3(Cell * 0.5f, 0.02f, Cell * 0.5f));
            }
        }
#endif
    }
}
