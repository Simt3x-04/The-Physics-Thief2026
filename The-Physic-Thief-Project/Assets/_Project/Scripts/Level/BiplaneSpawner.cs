using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using PhysicsThief.Player;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Every now and then sends the biplane over Gino's head. No scene has to contain it: it creates itself from
    /// Resources/BiplaneSpawner in every scene that has a LevelManager. Times and heights are set on that prefab.
    /// </summary>
    public class BiplaneSpawner : MonoBehaviour
    {
        private const string PrefabPath = "BiplaneSpawner";     // Assets/_Project/Resources/BiplaneSpawner.prefab

        [SerializeField] private BiplaneFlight biplanePrefab;

        [Header("When")]
        [Tooltip("Seconds of play before the first pass.")]
        [SerializeField, Min(0f)] private float firstPassAfter = 25f;
        [Tooltip("Shortest and longest pause between one plane and the next, in seconds.")]
        [SerializeField] private Vector2 pauseBetweenPasses = new Vector2(45f, 90f);

        [Header("Where")]
        [Tooltip("Height above Gino at the lowest point, in meters. The scanner reaches 15 m.")]
        [SerializeField, Min(1f)] private float passHeight = 9f;
        [Tooltip("It passes within this distance from where Gino is when it leaves, in meters.")]
        [SerializeField, Min(0f)] private float passOffset = 4f;
        [Tooltip("Free space beside the course, in meters.")]
        [SerializeField, Min(0f)] private float clearance = 4f;

        private const int CoursesPerHeight = 120;
        private const int HeightSteps = 6;              // no free course (Gino beside a house): it passes higher
        private const float HeightStep = 3.5f;       // the second step already clears the roofs, and is still in reach of the scanner
        private const float CheckEvery = 2f;
        private const float SpaceBelow = 2f;            // between the middle of the plane and what it flies over
        private const float TallFrom = 5f;              // lower things cannot be in its way
        private const float WidestObstacle = 40f;       // wider: grass, sea and backgrounds, made of many far apart pieces

        private readonly List<Bounds> obstacles = new List<Bounds>();
        private PlayerController player;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
            CreateIfNeeded();
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode) => CreateIfNeeded();

        private static void CreateIfNeeded()
        {
            if (FindFirstObjectByType<LevelManager>() == null || FindFirstObjectByType<BiplaneSpawner>() != null) return;
            BiplaneSpawner prefab = Resources.Load<BiplaneSpawner>(PrefabPath);
            if (prefab != null) Instantiate(prefab);
        }

        private IEnumerator Start()
        {
            player = FindFirstObjectByType<PlayerController>();
            if (player == null || biplanePrefab == null) yield break;

            FindObstacles();
            yield return new WaitForSeconds(firstPassAfter);
            while (player != null)
            {
                BiplaneFlight plane = SendPlane();
                while (plane != null) yield return null;    // gone, or destroyed by a pasted temperature
                yield return new WaitForSeconds(Random.Range(pauseBetweenPasses.x, pauseBetweenPasses.y));
            }
        }

        private BiplaneFlight SendPlane()
        {
            ChooseCourse(out Vector3 pass, out Vector3 heading);
            float start = -biplanePrefab.FarDistance;
            BiplaneFlight plane = Instantiate(biplanePrefab, biplanePrefab.CoursePoint(pass, heading, start),
                                              biplanePrefab.CourseRotation(pass, heading, start));
            plane.Launch(pass, heading);
            return plane;
        }

        private void ChooseCourse(out Vector3 pass, out Vector3 heading)
        {
            Vector3 gino = player.transform.position;
            pass = gino;
            heading = Vector3.forward;
            for (int step = 0; step < HeightSteps; step++)
            {
                for (int i = 0; i < CoursesPerHeight; i++)
                {
                    Vector2 offset = Random.insideUnitCircle * passOffset;
                    float angle = Random.Range(0f, Mathf.PI * 2f);
                    pass = gino + new Vector3(offset.x, passHeight + step * HeightStep, offset.y);
                    heading = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    if (IsFree(pass, heading)) return;
                }
            }
        }

        private bool IsFree(Vector3 pass, Vector3 heading)
        {
            for (float along = -biplanePrefab.FarDistance; along <= biplanePrefab.FarDistance; along += CheckEvery)
            {
                Vector3 point = biplanePrefab.CoursePoint(pass, heading, along);
                foreach (Bounds obstacle in obstacles)
                    if (obstacle.Contains(point)) return false;
            }
            return true;
        }

        // By their looks and not by their colliders: some of the big trees have none, and the invisible walls have only that.
        private void FindObstacles()
        {
            foreach (MeshRenderer part in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                Bounds bounds = part.bounds;
                if (bounds.max.y < TallFrom || bounds.size.x > WidestObstacle || bounds.size.z > WidestObstacle) continue;
                if (part.GetComponentInParent<Rigidbody>() != null) continue;   // birds, barrels, the helicopter: they move
                bounds.Expand(new Vector3(clearance, SpaceBelow, clearance) * 2f);
                obstacles.Add(bounds);
            }
        }
    }
}
