using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Audio;
using PhysicsThief.Properties;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// How an object that the heat destroys goes away. As long as the heat lasts it stays there and does what it did, and one
    /// can see what is happening to it: metal gets red-hot, wood and paper turn black. When the heat is over, metal melts into
    /// a puddle that cools and is gone, wood and paper go to dust. What was in the air falls down first. TemperatureReactor
    /// decides who burns and when; the look is the shader PhysicsThiefVanish and BurnAwayVisual.
    /// </summary>
    public class BurnAway : MonoBehaviour
    {
        // ---------- tune it here (seconds) ----------
        private const float MeltTime = 2.4f;        // metal: to run down...
        private const float CoolTime = 2f;          // ...and to cool and disappear
        private const float DustTime = 1.9f;        // wood and paper

        private const float LongestFall = 5f;
        private const float InTheAir = 0.3f;        // meters from the ground: from here on it falls
        private const string ShaderResource = "PhysicsThiefVanish";

        private static readonly int MapId = Shader.PropertyToID("_VanishMap");
        private static readonly int ColorId = Shader.PropertyToID("_VanishColor");
        private static readonly int CutoffId = Shader.PropertyToID("_VanishCutoff");
        private static readonly int BaseId = Shader.PropertyToID("_VanishBase");
        private static readonly int ShapeId = Shader.PropertyToID("_VanishShape");
        private static readonly int MetalId = Shader.PropertyToID("_VanishMetal");
        private static readonly int GlowId = Shader.PropertyToID("_VanishGlow");
        private static readonly int CharId = Shader.PropertyToID("_VanishChar");
        private static readonly int MeltId = Shader.PropertyToID("_VanishMelt");
        private static readonly int GoneId = Shader.PropertyToID("_VanishGone");
        private static readonly int GrainId = Shader.PropertyToID("_VanishGrain");

        private static readonly string[] MapNames = { "_BaseMap", "_MainTex", "_SurfaceDIFF", "_Texture00" };
        private static readonly string[] ColorNames = { "_BaseColor", "_Color", "_SurfaceColor", "_Base" };
        private static readonly RaycastHit[] below = new RaycastHit[32];

        private enum Phase { Burning, Falling, Vanishing }

        private class Skin
        {
            public Renderer renderer;
            public Material[] own;
            public Material[] burning;
            public bool isGlass;        // see-through: it keeps its look until the end
        }

        private readonly List<Skin> skins = new List<Skin>();
        private readonly List<Material> materials = new List<Material>();
        private BurnAwayVisual visual;
        private Shader shader;
        private PhysicalObject host;
        private bool melts;
        private float seed;

        private Phase phase;
        private float age;              // of the phase
        private float burnt;            // 0 = just lit, 1 = the heat is over
        private Vector3 lastPosition;
        private Vector3 speed;
        private Vector3 floor;          // under the middle of the object
        private Vector2 slope;
        private float height;
        private float radius;

        /// <summary>The object has caught fire (or is about to melt). Null if this look is not available.</summary>
        public static BurnAway Begin(PhysicalObject host, bool melts)
        {
            Shader shader = Resources.Load<Shader>(ShaderResource);
            if (shader == null || !shader.isSupported) return null;
            var burn = new GameObject("BurnAway").AddComponent<BurnAway>();
            burn.shader = shader;
            burn.host = host;
            burn.melts = melts;
            burn.seed = Random.Range(0f, 50f);
            burn.lastPosition = host.transform.position;
            burn.Dress();
            return burn;
        }

        private void OnDestroy()
        {
            foreach (Skin skin in skins)
                if (skin.renderer != null) skin.renderer.sharedMaterials = skin.own;
            foreach (Material material in materials) Destroy(material);
            visual?.Destroy();
        }

        // ---------- the materials ----------

        private void Dress()
        {
            foreach (Renderer renderer in host.GetComponentsInChildren<Renderer>())
            {
                if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer) || !renderer.enabled) continue;
                Material[] own = renderer.sharedMaterials;
                if (own.Length == 0 || own[0] == null || own[0].shader.name.StartsWith("PhysicsThief/")) continue;     // outlines and other effects
                var skin = new Skin { renderer = renderer, own = own, burning = new Material[own.Length] };
                for (int i = 0; i < own.Length; i++)
                {
                    skin.burning[i] = Copy(own[i]);
                    skin.isGlass |= own[i] != null && own[i].renderQueue >= 3000;
                }
                skins.Add(skin);
                if (!skin.isGlass) renderer.sharedMaterials = skin.burning;
            }
            Bounds bounds = Measure();
            SetAll(GrainId, Mathf.Clamp(bounds.size.magnitude * 0.07f, 0.03f, 0.6f));
            SetAll(MetalId, melts ? 1f : 0f);
        }

        /// <summary>The same color and texture on the shader that can melt.</summary>
        private Material Copy(Material own)
        {
            var copy = new Material(shader) { name = "Burning (runtime)" };
            materials.Add(copy);
            if (own == null) return copy;
            foreach (string map in MapNames)
            {
                if (!own.HasProperty(map) || own.GetTexture(map) == null) continue;
                copy.SetTexture(MapId, own.GetTexture(map));
                copy.SetTextureScale(MapId, own.GetTextureScale(map));
                copy.SetTextureOffset(MapId, own.GetTextureOffset(map));
                break;
            }
            foreach (string color in ColorNames)
            {
                if (!own.HasProperty(color)) continue;
                copy.SetColor(ColorId, own.GetColor(color));
                break;
            }
            bool hasHoles = own.renderQueue >= 2450 && own.renderQueue < 3000;     // leaves: only a part of the texture is seen
            copy.SetFloat(CutoffId, hasHoles ? 0.4f : 0f);
            return copy;
        }

        private void SetAll(int id, float value)
        {
            foreach (Material material in materials) material.SetFloat(id, value);
        }

        private Bounds Measure()
        {
            Bounds all = default;
            bool any = false;
            foreach (Skin skin in skins)
            {
                if (skin.renderer == null) continue;
                if (any) all.Encapsulate(skin.renderer.bounds);
                else all = skin.renderer.bounds;
                any = true;
            }
            return any ? all : new Bounds(host.transform.position, Vector3.one * 0.5f);
        }

        // ---------- the heat is over ----------

        public void Finish()
        {
            if (host == null || phase != Phase.Burning) return;
            foreach (Skin skin in skins)
                if (skin.isGlass && skin.renderer != null) skin.renderer.sharedMaterials = skin.burning;
            Retire();

            burnt = 1f;
            FindFloor();
            if (Measure().min.y - floor.y > InTheAir && CanMove()) Enter(Phase.Falling);
            else Land();
        }

        /// <summary>From here on it is only something to look at.</summary>
        private void Retire()
        {
            host.IsScannable = false;
            foreach (Collider part in host.GetComponentsInChildren<Collider>()) part.enabled = false;
            foreach (Rigidbody body in host.GetComponentsInChildren<Rigidbody>())
            {
                if (!body.isKinematic) speed = body.linearVelocity;
                body.interpolation = RigidbodyInterpolation.None;       // the transform is moved directly
                body.isKinematic = true;
            }
            foreach (AudioSource source in host.GetComponentsInChildren<AudioSource>()) source.Stop();
            foreach (MonoBehaviour script in host.GetComponentsInChildren<MonoBehaviour>())
                if (script != null) script.enabled = false;
            foreach (Renderer renderer in host.GetComponentsInChildren<Renderer>())
                if (!skins.Exists(s => s.renderer == renderer)) renderer.enabled = false;    // trails, labels, sparks
        }

        /// <summary>What Unity has joined to the scenery cannot be moved.</summary>
        private bool CanMove() => !skins.Exists(s => s.renderer != null && s.renderer.isPartOfStaticBatch);

        private void FindFloor()
        {
            Bounds bounds = Measure();
            Vector3 middle = bounds.center;
            floor = new Vector3(middle.x, bounds.min.y, middle.z);
            slope = Vector2.zero;
            int count = Physics.RaycastNonAlloc(middle, Vector3.down, below, 200f, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (below[i].distance >= nearest || below[i].collider.attachedRigidbody != null || below[i].collider is CharacterController) continue;
                nearest = below[i].distance;
                floor.y = below[i].point.y;
                Vector3 normal = below[i].normal;
                slope = normal.y > 0.5f ? new Vector2(-normal.x / normal.y, -normal.z / normal.y) : Vector2.zero;
            }
        }

        private void Enter(Phase next)
        {
            phase = next;
            age = 0f;
        }

        private void Land()
        {
            Enter(Phase.Vanishing);
            FindFloor();
            Bounds bounds = Measure();
            if (bounds.min.y - floor.y > InTheAir) floor.y = bounds.min.y;     // on a shelf without a collider
            height = Mathf.Max(0.05f, bounds.max.y - floor.y);
            radius = Mathf.Max(0.1f, Mathf.Max(bounds.extents.x, bounds.extents.z));
            foreach (Material material in materials)
            {
                material.SetVector(BaseId, new Vector4(floor.x, floor.y, floor.z, height));
                material.SetVector(ShapeId, new Vector4(radius, slope.x, slope.y, seed));
            }
            visual = new BurnAwayVisual(floor, slope, bounds.extents, height, melts);
            AudioManager.PlayNear(melts ? SfxKeys.MeltAway : SfxKeys.CrumbleAway, bounds.center, 5f, 30f);
        }

        // ---------- every frame ----------

        private void LateUpdate()
        {
            if (host == null)       // removed by something else
            {
                Destroy(gameObject);
                return;
            }
            float dt = Time.deltaTime;
            age += dt;
            switch (phase)
            {
                case Phase.Burning: Burn(dt); break;
                case Phase.Falling: Fall(dt); break;
                case Phase.Vanishing: Vanish(dt); break;
            }
        }

        private void Burn(float dt)
        {
            float total = host.GetDuration(AttributeType.Temperature);
            if (total > 0f) burnt = Mathf.Max(burnt, 1f - host.GetRemainingTime(AttributeType.Temperature) / total);
            SetAll(GlowId, melts ? 0.85f * Mathf.Sqrt(burnt) : Mathf.Clamp01(burnt * 4f));
            SetAll(CharId, melts ? 0f : burnt);
            Vector3 position = host.transform.position;
            if (dt > 0f) speed = Vector3.Lerp(speed, (position - lastPosition) / dt, Mathf.Clamp01(dt * 10f));
            lastPosition = position;
        }

        /// <summary>The engine has stopped: it comes down with the speed it had, nose first if it was going fast.</summary>
        private void Fall(float dt)
        {
            Vector3 before = speed;
            speed += Physics.gravity * dt;
            Vector3 flat = new Vector3(speed.x, 0f, speed.z);
            Bounds bounds = Measure();
            if (flat.sqrMagnitude > 0.01f && Blast.FreeWay(bounds.center, flat.normalized, flat.magnitude * dt + bounds.extents.x) < flat.magnitude * dt + bounds.extents.x)
                speed = new Vector3(0f, speed.y, 0f);       // a wall
            else if (flat.magnitude > 6f)
            {
                Quaternion turn = Quaternion.FromToRotation(before, speed);
                host.transform.position = bounds.center + turn * (host.transform.position - bounds.center);
                host.transform.rotation = turn * host.transform.rotation;
            }
            host.transform.position += speed * dt;
            SetAll(GlowId, 1f);

            FindFloor();
            float gap = Measure().min.y - floor.y;
            if (gap > 0f && age < LongestFall) return;
            if (gap < 0f) host.transform.position -= Vector3.up * gap;
            Land();
        }

        private void Vanish(float dt)
        {
            if (melts)
            {
                float melt = Mathf.Clamp01(age / MeltTime), cool = Mathf.Clamp01((age - MeltTime * 0.8f) / CoolTime);
                float gone = Mathf.Clamp01((cool - 0.45f) / 0.5f);
                SetAll(MeltId, melt);
                SetAll(GlowId, Mathf.Lerp(0.85f, 1f, melt * 4f) * (1f - 0.9f * cool));
                SetAll(CharId, Mathf.Clamp01(cool * 1.8f));
                SetAll(GoneId, gone);
                visual.DrawMelting(melt, cool, gone, dt);
                if (age >= MeltTime * 0.8f + CoolTime) End();
            }
            else
            {
                float gone = Mathf.Clamp01((age - 0.15f) / DustTime);
                SetAll(CharId, 1f);
                SetAll(GlowId, 1f);
                SetAll(GoneId, gone);
                visual.DrawDust(gone, age, dt);
                if (age >= DustTime + BurnAwayVisual.DustLife) End();
            }
        }

        private void End()
        {
            Destroy(host.gameObject);
            Destroy(gameObject);
        }
    }
}
