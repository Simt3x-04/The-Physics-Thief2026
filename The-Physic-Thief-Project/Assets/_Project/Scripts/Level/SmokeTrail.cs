using UnityEngine;
using PhysicsThief.Enemies;

namespace PhysicsThief.Level
{
    /// <summary>
    /// White smoke left behind by something that flies: call SmokeTrail.Follow. It is built in code, with the same cartoon
    /// puffs as DeathPuff, and lives on its own object: when the thing it follows is gone the last smoke fades out slowly.
    /// </summary>
    public class SmokeTrail : MonoBehaviour
    {
        private const float Lifetime = 6f;
        private const float PuffsPerMeter = 1.6f;

        private Transform target;
        private Vector3 offset;
        private ParticleSystem smoke;

        public static SmokeTrail Follow(Transform target, Vector3 localOffset)
        {
            var go = new GameObject("SmokeTrail");
            go.transform.position = target.TransformPoint(localOffset);
            SmokeTrail trail = go.AddComponent<SmokeTrail>();
            trail.target = target;
            trail.offset = localOffset;
            trail.smoke = CreateSmoke(go);
            return trail;
        }

        private void LateUpdate()
        {
            if (target != null)
            {
                transform.position = target.TransformPoint(offset);
                return;
            }
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(gameObject, Lifetime + 1f);
            enabled = false;
        }

        private static ParticleSystem CreateSmoke(GameObject go)
        {
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(Lifetime * 0.75f, Lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 1.8f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.95f, 0.95f, 0.97f, 0.8f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;     // the smoke stays where it was left
            main.maxParticles = 500;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = PuffsPerMeter;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;

            // Thin at the plane, wider and wider behind it.
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.25f), new Keyframe(0.3f, 0.65f), new Keyframe(1f, 1.1f)));

            ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.88f, 0.9f, 0.93f), 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            ParticleSystemRenderer look = go.GetComponent<ParticleSystemRenderer>();
            look.renderMode = ParticleSystemRenderMode.Billboard;
            look.sharedMaterial = DeathPuff.GetMaterial();
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            look.receiveShadows = false;

            ps.Play();
            return ps;
        }
    }
}
