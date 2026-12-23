using UnityEngine;

namespace PhysicsThief.UI
{
    /// <summary>
    /// The picture under the minimap markers, drawn once when the level starts (no camera, nothing per frame):
    /// sea, island (terrain above the sea surface) with a lighter coastline, the fence line that closes the playable
    /// area, and the footprints of the buildings seen from above.
    /// </summary>
    internal static class MinimapBackground
    {
        private const int Resolution = 256;              // texels per side
        private const float LandStep = 2f;               // metres between terrain samples when looking for the island
        private const float IslandSearch = 30f;          // metres around the boundary walls where land is looked for
        private const float IslandPadding = 4f;          // metres of sea around the island
        private const float LowParts = 3f;               // parts of a building starting higher than this (windmill blades) are left out

        private static readonly Color SeaColor = new Color(0.10f, 0.13f, 0.27f, 1f);   // the night blue of the menus
        private static readonly Color LandColor = new Color(0.26f, 0.34f, 0.29f, 1f);   // muted, so the markers stand out
        private static readonly Color CoastColor = new Color(0.72f, 0.68f, 0.58f, 1f);
        private static readonly Color FenceColor = new Color(0.96f, 0.93f, 0.84f, 0.45f);
        internal static readonly Color BuildingColor = new Color(0.96f, 0.93f, 0.84f, 1f);   // cream, like the menu texts

        /// <summary>The sea, by its name in the scene: its height is the water level.</summary>
        private const string SeaName = "Sea";

        /// <summary>Parents of the buildings drawn on the map.</summary>
        private static readonly string[] BuildingNames = { "Houses", "Mill" };

        /// <summary>
        /// The x/z square around the island: the land above the sea near the boundary walls ('near'), plus a margin.
        /// False if the level has no sea or no terrain.
        /// </summary>
        public static bool TryGetIslandArea(Rect near, out Rect area)
        {
            area = default;
            if (!TryGetSeaLevel(out float sea) || Terrain.activeTerrains.Length == 0) return false;

            bool any = false;
            float minX = 0f, minZ = 0f, maxX = 0f, maxZ = 0f;
            for (float x = near.xMin - IslandSearch; x <= near.xMax + IslandSearch; x += LandStep)
            {
                for (float z = near.yMin - IslandSearch; z <= near.yMax + IslandSearch; z += LandStep)
                {
                    if (!IsLand(x, z, sea)) continue;
                    if (!any) { minX = maxX = x; minZ = maxZ = z; any = true; continue; }
                    minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                    minZ = Mathf.Min(minZ, z); maxZ = Mathf.Max(maxZ, z);
                }
            }
            if (!any) return false;

            area = Minimap.Square(minX - IslandPadding, minZ - IslandPadding, maxX + IslandPadding, maxZ + IslandPadding);
            return true;
        }

        /// <summary>Draws the picture of the 'world' square. 'fence' is the parent of the walls of the playable area (may be null).</summary>
        public static Texture2D Draw(Rect world, GameObject fence)
        {
            var pixels = new Color32[Resolution * Resolution];
            float texel = world.width / Resolution;

            // Sea, land, coast.
            bool hasSea = TryGetSeaLevel(out float sea) && Terrain.activeTerrains.Length > 0;
            var land = new bool[Resolution * Resolution];
            for (int y = 0; y < Resolution; y++)
                for (int x = 0; x < Resolution; x++)
                    land[y * Resolution + x] = !hasSea || IsLand(world.xMin + (x + 0.5f) * texel, world.yMin + (y + 0.5f) * texel, sea);

            for (int y = 0; y < Resolution; y++)
            {
                for (int x = 0; x < Resolution; x++)
                {
                    int i = y * Resolution + x;
                    if (!land[i]) { pixels[i] = SeaColor; continue; }
                    bool coast = hasSea && (IsSea(land, x - 1, y) || IsSea(land, x + 1, y) || IsSea(land, x, y - 1) || IsSea(land, x, y + 1));
                    pixels[i] = coast ? CoastColor : LandColor;
                }
            }

            // Fence line: the boxes of the invisible walls.
            if (fence != null)
                foreach (BoxCollider wall in fence.GetComponentsInChildren<BoxCollider>())
                    Fill(pixels, world, wall.transform.localToWorldMatrix, new Bounds(wall.center, wall.size), FenceColor);

            // Buildings: the box of each low part (walls, roofs), seen from above.
            foreach (string name in BuildingNames)
            {
                GameObject buildings = GameObject.Find(name);
                if (buildings == null) continue;
                foreach (MeshFilter part in buildings.GetComponentsInChildren<MeshFilter>())
                {
                    Renderer renderer = part.GetComponent<Renderer>();
                    if (part.sharedMesh == null || renderer == null || !renderer.enabled) continue;
                    if (renderer.bounds.min.y > GroundHeight(renderer.bounds.center) + LowParts) continue;
                    // A static part (windmill, some houses) is merged at load into one mesh shared with the rest of the
                    // scenery: its own mesh is gone, so its box in the world is used instead.
                    if (renderer.isPartOfStaticBatch)
                        Fill(pixels, world, Matrix4x4.identity, renderer.bounds, BuildingColor);
                    else
                        Fill(pixels, world, part.transform.localToWorldMatrix, part.sharedMesh.bounds, BuildingColor);
                }
            }

            var texture = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false)
            {
                name = "MinimapBackground",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);   // no longer readable: frees the CPU copy
            return texture;
        }

        private static bool IsSea(bool[] land, int x, int y) =>
            x >= 0 && y >= 0 && x < Resolution && y < Resolution && !land[y * Resolution + x];

        /// <summary>
        /// Paints the texels whose centre falls inside the box ('local' in the space of 'toWorld'), seen from above. The box
        /// is grown by half a texel so thin walls still leave a line.
        /// </summary>
        private static void Fill(Color32[] pixels, Rect world, Matrix4x4 toWorld, Bounds local, Color color)
        {
            Matrix4x4 toLocal = toWorld.inverse;
            Vector3 centre = toWorld.MultiplyPoint3x4(local.center);

            // Area of the texture to test: the world box of the eight corners.
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            for (int c = 0; c < 8; c++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f));
                Vector3 p = toWorld.MultiplyPoint3x4(corner);
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
            }

            float texel = world.width / Resolution;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((minX - world.xMin) / texel) - 1);
            int x1 = Mathf.Min(Resolution - 1, Mathf.CeilToInt((maxX - world.xMin) / texel) + 1);
            int y0 = Mathf.Max(0, Mathf.FloorToInt((minZ - world.yMin) / texel) - 1);
            int y1 = Mathf.Min(Resolution - 1, Mathf.CeilToInt((maxZ - world.yMin) / texel) + 1);
            if (x0 > x1 || y0 > y1) return;

            // Half a texel in local units, for each horizontal axis of the box.
            Vector3 grow = new Vector3(texel * 0.5f / Mathf.Max(0.0001f, toWorld.GetColumn(0).magnitude), 0f,
                                       texel * 0.5f / Mathf.Max(0.0001f, toWorld.GetColumn(2).magnitude));
            Vector3 half = local.extents + grow;

            Color32 paint = color;
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    var point = new Vector3(world.xMin + (x + 0.5f) * texel, centre.y, world.yMin + (y + 0.5f) * texel);
                    Vector3 d = toLocal.MultiplyPoint3x4(point) - local.center;
                    if (Mathf.Abs(d.x) <= half.x && Mathf.Abs(d.z) <= half.z) pixels[y * Resolution + x] = paint;
                }
            }
        }

        private static bool TryGetSeaLevel(out float level)
        {
            GameObject sea = GameObject.Find(SeaName);
            level = sea != null ? sea.transform.position.y : 0f;
            return sea != null;
        }

        private static bool IsLand(float x, float z, float sea) => GroundHeight(new Vector3(x, 0f, z)) > sea + 0.05f;

        /// <summary>The highest terrain at this x/z (negative infinity off every terrain).</summary>
        private static float GroundHeight(Vector3 point)
        {
            float best = float.NegativeInfinity;
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                Vector3 local = point - terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                if (local.x < 0f || local.z < 0f || local.x > size.x || local.z > size.z) continue;
                best = Mathf.Max(best, terrain.transform.position.y + terrain.SampleHeight(point));
            }
            return best;
        }
    }
}
