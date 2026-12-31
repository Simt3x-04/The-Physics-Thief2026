using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PhysicsThief.Core;
using PhysicsThief.Enemies;
using PhysicsThief.Level;
using PhysicsThief.Properties;

/// <summary>Minimal enemy for the wave tests: it never moves or attacks, so it stays exactly on its spawn point.</summary>
public class WaveTestEnemy : EnemyBase
{
    public override void Attack() { }
}

/// <summary>
/// Tests for WaveSpawner. Everything is built in code (spawn points, waves, enemy "prefab"),
/// so the tests do not depend on the scene or on the real enemy prefabs.
/// </summary>
public class WaveSpawnerTests
{
    private const float Far = 20f; // distance of the spawn points from the player

    private readonly List<Object> spawned = new List<Object>();
    private WaveTestEnemy enemyPrefab;
    private GameObject player;

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        foreach (var e in Object.FindObjectsByType<WaveTestEnemy>(FindObjectsSortMode.None))
            Object.Destroy(e.gameObject);
        foreach (var o in spawned)
            if (o != null) Object.Destroy(o);
        spawned.Clear();
        enemyPrefab = null;
        player = null;
        yield return null;
    }

    // ---------------------------------------------------------------- helpers

    private static void SetField(object obj, string name, object value)
    {
        for (var t = obj.GetType(); t != null; t = t.BaseType)
        {
            var f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
            if (f == null) continue;
            f.SetValue(obj, value);
            return;
        }
        Assert.Fail($"{obj.GetType().Name} has no field named '{name}' (renamed? update the test)");
    }

    /// <summary>
    /// Active enemy used as "prefab", far away. It must be active (inactive clones skip Awake),
    /// and its data is assigned before activation so Awake does not log "No EnemyData".
    /// </summary>
    private WaveTestEnemy EnemyPrefab()
    {
        if (enemyPrefab != null) return enemyPrefab;

        var data = ScriptableObject.CreateInstance<EnemyData>();
        spawned.Add(data);

        var go = new GameObject("WaveTestEnemyTemplate");
        go.SetActive(false);
        go.transform.position = new Vector3(0f, -500f, 0f);
        spawned.Add(go);

        go.AddComponent<HealthComponent>();
        go.AddComponent<PhysicalObject>();
        enemyPrefab = go.AddComponent<WaveTestEnemy>();
        SetField(enemyPrefab, "data", data);

        go.SetActive(true);
        return enemyPrefab;
    }

    private static WaveData.SpawnGroup Group(WaveTestEnemy prefab, int count, float interval = 0f, float delay = 0f) =>
        new WaveData.SpawnGroup { enemyPrefab = prefab, count = count, spawnInterval = interval, delayBeforeGroup = delay };

    private WaveData CreateWave(int maxAlive, params WaveData.SpawnGroup[] groups)
    {
        var wave = ScriptableObject.CreateInstance<WaveData>();
        spawned.Add(wave);
        SetField(wave, "displayName", "TestWave");
        SetField(wave, "maxAliveEnemies", maxAlive);
        SetField(wave, "groups", groups.ToList());
        return wave;
    }

    private void CreatePlayer(Vector3 position)
    {
        player = new GameObject("FakePlayer");
        player.tag = "Player";
        player.transform.position = position;
        spawned.Add(player);
    }

    private Transform SpawnPoint(Vector3 position)
    {
        var go = new GameObject("SpawnPoint");
        go.transform.position = position;
        spawned.Add(go);
        return go.transform;
    }

    /// <summary>Points on a circle of radius Far around the origin, far from each other.</summary>
    private Transform[] SpawnPointsAround(int count)
    {
        var points = new Transform[count];
        for (int i = 0; i < count; i++)
        {
            float a = i * Mathf.PI * 2f / count;
            points[i] = SpawnPoint(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Far);
        }
        return points;
    }

    private WaveSpawner CreateSpawner(Transform[] points, float minDistanceFromPlayer = 8f,
        float occupiedRadius = 1.5f, float reuseCooldown = 1f)
    {
        var go = new GameObject("WaveSpawner");
        go.SetActive(false);
        spawned.Add(go);

        var spawner = go.AddComponent<WaveSpawner>();
        SetField(spawner, "spawnPoints", points);
        SetField(spawner, "minDistanceFromPlayer", minDistanceFromPlayer);
        SetField(spawner, "occupiedRadius", occupiedRadius);
        SetField(spawner, "pointReuseCooldown", reuseCooldown);
        go.SetActive(true);
        return spawner;
    }

    /// <summary>Default scene: player at the origin, 8 spawn points far from it.</summary>
    private WaveSpawner DefaultSpawner()
    {
        CreatePlayer(Vector3.zero);
        return CreateSpawner(SpawnPointsAround(8));
    }

    private static void Kill(EnemyBase enemy) => enemy.TakeDamage(100000f);

    private static IEnumerator Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return null;
    }

    // ------------------------------------------------------------------
    // 1. StartWave spawns every enemy and raises WaveStarted / EnemySpawned
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator Wave_SpawnsAllEnemies_AndRaisesEvents()
    {
        var spawner = DefaultSpawner();
        var wave = CreateWave(0, Group(EnemyPrefab(), 3), Group(EnemyPrefab(), 2));

        WaveData started = null;
        var spawnedEnemies = new List<EnemyBase>();
        spawner.WaveStarted += w => started = w;
        spawner.EnemySpawned += spawnedEnemies.Add;

        Assert.IsTrue(spawner.StartWave(wave), "StartWave returned false on a valid setup");
        yield return null;

        Assert.AreEqual(wave, started, "WaveStarted was not raised with the wave");
        Assert.AreEqual(5, spawnedEnemies.Count, "EnemySpawned should fire once per enemy");
        Assert.AreEqual(5, spawner.AliveCount, "All 5 enemies should be alive");
        Assert.AreEqual(0, spawner.RemainingToSpawn, "Nothing should be left to spawn");
        Assert.IsTrue(spawner.IsRunning, "The wave is running until every enemy is dead");
        Assert.IsFalse(spawner.IsSpawning, "Spawning should be over");
        Assert.AreEqual(wave, spawner.CurrentWave);
    }

    // ------------------------------------------------------------------
    // 2. The wave completes only when the LAST enemy dies, and only once
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator Wave_CompletesOnlyWhenEveryEnemyIsDead()
    {
        var spawner = DefaultSpawner();
        var wave = CreateWave(0, Group(EnemyPrefab(), 3));

        var completed = new List<WaveData>();
        var killed = new List<EnemyBase>();
        spawner.WaveCompleted += completed.Add;
        spawner.EnemyKilled += killed.Add;

        spawner.StartWave(wave);
        yield return null;

        var enemies = spawner.AliveEnemies.ToList();
        Kill(enemies[0]);
        Kill(enemies[1]);
        yield return null;

        Assert.AreEqual(1, spawner.AliveCount);
        Assert.IsEmpty(completed, "The wave completed while an enemy was still alive");
        Assert.IsTrue(spawner.IsRunning);

        Kill(enemies[2]);
        yield return null;

        CollectionAssert.AreEqual(new[] { wave }, completed, "WaveCompleted should fire once with the wave");
        Assert.AreEqual(3, killed.Count, "EnemyKilled should fire once per enemy");
        Assert.IsFalse(spawner.IsRunning, "The spawner should be idle after the wave");
        Assert.IsNull(spawner.CurrentWave);

        // Damage on a dead enemy must not raise anything again
        Kill(enemies[2]);
        yield return null;
        Assert.AreEqual(1, completed.Count, "WaveCompleted fired twice");
        Assert.AreEqual(3, killed.Count, "EnemyKilled fired twice for the same enemy");
    }

    // ------------------------------------------------------------------
    // 3. Spawn Interval spaces the enemies of a group in time
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator Wave_SpawnInterval_SpacesTheEnemies()
    {
        const float interval = 0.4f;
        var spawner = DefaultSpawner();
        var wave = CreateWave(0, Group(EnemyPrefab(), 3, interval));

        spawner.StartWave(wave);
        Assert.AreEqual(1, spawner.AliveCount, "The first enemy should spawn immediately");

        yield return new WaitForSeconds(interval * 0.5f);
        Assert.AreEqual(1, spawner.AliveCount, "The second enemy spawned before Spawn Interval");

        yield return new WaitForSeconds(interval * 0.5f + 0.1f);
        Assert.AreEqual(2, spawner.AliveCount, "The second enemy should spawn after Spawn Interval");

        yield return new WaitForSeconds(interval + 0.1f);
        Assert.AreEqual(3, spawner.AliveCount, "The third enemy should spawn after another Spawn Interval");
        Assert.IsFalse(spawner.IsSpawning);
    }

    // ------------------------------------------------------------------
    // 4. Delay Before Group holds back the second group
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator Wave_DelayBeforeGroup_HoldsBackTheGroup()
    {
        const float delay = 0.5f;
        var spawner = DefaultSpawner();
        var wave = CreateWave(0, Group(EnemyPrefab(), 2), Group(EnemyPrefab(), 2, 0f, delay));

        spawner.StartWave(wave);
        Assert.AreEqual(2, spawner.AliveCount, "The first group should spawn immediately");
        Assert.IsTrue(spawner.IsSpawning, "The spawner should still be waiting for the second group");

        yield return new WaitForSeconds(delay * 0.5f);
        Assert.AreEqual(2, spawner.AliveCount, "The second group spawned before its delay");

        yield return new WaitForSeconds(delay * 0.5f + 0.1f);
        Assert.AreEqual(4, spawner.AliveCount, "The second group should spawn after its delay");
    }

    // ------------------------------------------------------------------
    // 5. Max Alive Enemies: never more than the cap; a death frees a slot
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator Wave_MaxAlive_IsNeverExceeded_AndADeathFreesASlot()
    {
        const int cap = 4;
        var spawner = DefaultSpawner();
        var wave = CreateWave(cap, Group(EnemyPrefab(), 6));

        int maxSeen = 0;
        bool completed = false;
        spawner.EnemySpawned += e => maxSeen = Mathf.Max(maxSeen, spawner.AliveCount);
        spawner.WaveCompleted += w => completed = true;

        spawner.StartWave(wave);
        yield return Frames(3);

        Assert.AreEqual(cap, spawner.AliveCount, $"Only {cap} enemies should be alive (the cap)");
        Assert.AreEqual(2, spawner.RemainingToSpawn, "2 enemies should be waiting for a free slot");
        Assert.IsTrue(spawner.IsWaitingForSlot, "The spawner should be waiting for a free slot");

        // One death -> exactly one new enemy
        Kill(spawner.AliveEnemies[0]);
        yield return Frames(2);
        Assert.AreEqual(cap, spawner.AliveCount, "A dead enemy should be replaced, back to the cap");
        Assert.AreEqual(1, spawner.RemainingToSpawn);

        // Kill until the wave is cleared
        float end = Time.time + 3f;
        while (!completed && Time.time < end)
        {
            if (spawner.AliveCount > 0) Kill(spawner.AliveEnemies[0]);
            yield return null;
        }

        Assert.IsTrue(completed, "The wave did not complete after killing every enemy");
        Assert.LessOrEqual(maxSeen, cap, $"At some point {maxSeen} enemies were alive, the cap is {cap}");
    }

    // ------------------------------------------------------------------
    // 6. The maxAlive override of StartWave replaces the wave's cap
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator Wave_MaxAliveOverride_ReplacesTheWaveCap()
    {
        var spawner = DefaultSpawner();
        var wave = CreateWave(4, Group(EnemyPrefab(), 5));

        spawner.StartWave(wave, 2);
        yield return Frames(2);

        Assert.AreEqual(2, spawner.MaxAlive, "MaxAlive should use the override");
        Assert.AreEqual(2, spawner.AliveCount, "The override cap (2) should be used instead of the wave's (4)");
    }

    // ------------------------------------------------------------------
    // 7. An enemy destroyed without dying still counts as gone
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator Wave_EnemyDestroyedWithoutDying_StillCompletesTheWave()
    {
        var spawner = DefaultSpawner();
        var wave = CreateWave(0, Group(EnemyPrefab(), 2));

        bool completed = false;
        spawner.WaveCompleted += w => completed = true;

        spawner.StartWave(wave);
        yield return null;

        var enemies = spawner.AliveEnemies.ToList();
        Kill(enemies[0]);
        Object.Destroy(enemies[1].gameObject); // e.g. fell out of the map
        yield return Frames(3);

        Assert.IsTrue(completed, "A destroyed enemy blocked the wave from completing");
        Assert.AreEqual(0, spawner.AliveCount);
    }

    // ------------------------------------------------------------------
    // 8. A second wave cannot start while one is running; invalid setups are refused
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator Wave_RefusesSecondWave_AndInvalidSetups()
    {
        var spawner = DefaultSpawner();
        var wave = CreateWave(0, Group(EnemyPrefab(), 1));

        Assert.IsTrue(spawner.StartWave(wave));
        Assert.IsFalse(spawner.StartWave(wave), "A second wave started while the first was running");
        Assert.AreEqual(1, spawner.AliveCount, "The refused wave spawned enemies anyway");

        LogAssert.Expect(LogType.Error, "[WaveSpawner] The wave is missing or has no enemies.");
        var other = CreateSpawner(SpawnPointsAround(2));
        Assert.IsFalse(other.StartWave(null), "StartWave(null) should be refused");

        LogAssert.Expect(LogType.Error, "[WaveSpawner] The wave is missing or has no enemies.");
        Assert.IsFalse(other.StartWave(CreateWave(0)), "A wave with no groups should be refused");

        LogAssert.Expect(LogType.Error, "[WaveSpawner] No spawn points assigned.");
        var noPoints = CreateSpawner(new Transform[0]);
        Assert.IsFalse(noPoints.StartWave(wave), "A spawner without spawn points should refuse the wave");

        yield return null;
    }

    // ------------------------------------------------------------------
    // 9. StopWave(true) stops spawning and removes the alive enemies
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator Wave_StopWave_StopsSpawning_AndDestroysEnemies()
    {
        var spawner = DefaultSpawner();
        var wave = CreateWave(0, Group(EnemyPrefab(), 5, 0.2f));

        bool completed = false;
        spawner.WaveCompleted += w => completed = true;

        spawner.StartWave(wave);
        yield return new WaitForSeconds(0.3f);
        Assert.GreaterOrEqual(spawner.AliveCount, 2);

        spawner.StopWave(true);
        yield return new WaitForSeconds(0.6f);

        int clones = Object.FindObjectsByType<WaveTestEnemy>(FindObjectsSortMode.None).Count(e => e != enemyPrefab);
        Assert.AreEqual(0, clones, "StopWave(true) should destroy the alive enemies and stop spawning new ones");
        Assert.IsFalse(spawner.IsRunning);
        Assert.IsFalse(completed, "A stopped wave should not count as completed");

        Assert.IsTrue(spawner.StartWave(wave), "After StopWave a new wave should be able to start");
    }

    // ------------------------------------------------------------------
    // 10. Spawn points too close to the player are skipped
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator SpawnPoints_TooCloseToThePlayer_AreSkipped()
    {
        CreatePlayer(Vector3.zero);
        var near = SpawnPoint(new Vector3(2f, 0f, 0f));
        var far = SpawnPoint(new Vector3(Far, 0f, 0f));
        var spawner = CreateSpawner(new[] { near, far }, minDistanceFromPlayer: 8f);

        // 3 enemies, only one far point: the far point must win even when it is busy
        spawner.StartWave(CreateWave(0, Group(EnemyPrefab(), 3)));
        yield return null;

        foreach (var e in spawner.AliveEnemies)
            Assert.AreEqual(far.position, e.transform.position,
                "An enemy spawned on a point closer than Min Distance From Player");
    }

    // ------------------------------------------------------------------
    // 11. If every point is too close, the wave still spawns (no soft-lock)
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator SpawnPoints_AllTooClose_StillSpawn()
    {
        CreatePlayer(Vector3.zero);
        var spawner = CreateSpawner(new[] { SpawnPoint(new Vector3(1f, 0f, 0f)) }, minDistanceFromPlayer: 8f);

        Assert.IsTrue(spawner.StartWave(CreateWave(0, Group(EnemyPrefab(), 2))));
        yield return null;
        Assert.AreEqual(2, spawner.AliveCount, "With every point too close the spawner should still spawn");
    }

    // ------------------------------------------------------------------
    // 12. Stacking: enemies spawned together go to different free points
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator SpawnPoints_EnemiesSpawnedTogether_DoNotStack()
    {
        const int points = 4;
        CreatePlayer(Vector3.zero);
        var spawner = CreateSpawner(SpawnPointsAround(points));

        // Run it several times: the pick is random, a lucky run must not hide the bug
        for (int run = 0; run < 5; run++)
        {
            spawner.StartWave(CreateWave(0, Group(EnemyPrefab(), points)));
            yield return null;

            int distinct = spawner.AliveEnemies.Select(e => e.transform.position).Distinct().Count();
            Assert.AreEqual(points, distinct,
                $"Run {run}: {points} enemies spawned at once should use {points} different points, used {distinct}");

            spawner.StopWave(true);
            yield return new WaitForSeconds(1.1f); // let the reuse cooldown expire
        }
    }

    // ------------------------------------------------------------------
    // 13. A point with an alive enemy standing on it is busy even after the cooldown
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator SpawnPoints_PointWithAnEnemyOnIt_IsBusy()
    {
        CreatePlayer(Vector3.zero);
        var a = SpawnPoint(new Vector3(Far, 0f, 0f));
        var b = SpawnPoint(new Vector3(-Far, 0f, 0f));
        var spawner = CreateSpawner(new[] { a, b }, reuseCooldown: 0f); // only the "enemy on it" check is left

        // Second enemy 0.3 s later: the first one is still standing on its point
        spawner.StartWave(CreateWave(0, Group(EnemyPrefab(), 2, 0.3f)));
        Vector3 first = spawner.AliveEnemies[0].transform.position;

        yield return new WaitForSeconds(0.4f);
        Assert.AreEqual(2, spawner.AliveCount);
        Assert.AreNotEqual(first, spawner.AliveEnemies[1].transform.position,
            "The second enemy spawned on a point with an alive enemy on it");
    }

    // ------------------------------------------------------------------
    // 14. When every point is busy the spawner reuses one instead of blocking
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator SpawnPoints_AllBusy_StillSpawn()
    {
        CreatePlayer(Vector3.zero);
        var spawner = CreateSpawner(SpawnPointsAround(2));

        spawner.StartWave(CreateWave(0, Group(EnemyPrefab(), 5)));
        yield return null;

        Assert.AreEqual(5, spawner.AliveCount, "With only 2 points, all 5 enemies should still spawn");
    }

    // ------------------------------------------------------------------
    // 15. A wave that spawns together ignores its times and appears within a few seconds around the player, well spaced
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator Wave_SpawnTogether_AppearsAroundThePlayer_WellSpaced()
    {
        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = new Vector3(0f, -0.5f, 0f);
        ground.transform.localScale = new Vector3(120f, 1f, 120f);
        spawned.Add(ground);

        var spawner = DefaultSpawner();
        var wave = CreateWave(0, Group(EnemyPrefab(), 3, 5f), Group(EnemyPrefab(), 3, 0f, 5f));
        SetField(wave, "spawnTogether", true);

        Assert.IsTrue(spawner.StartWave(wave));
        float limit = Time.time + 8f;
        while (spawner.IsSpawning && Time.time < limit) yield return null;

        Assert.AreEqual(6, spawner.AliveCount, "The whole wave should appear, whatever its times");
        foreach (EnemyBase enemy in spawner.AliveEnemies)
        {
            Assert.IsTrue(enemy.IsHunting, "The enemies of a wave always hunt the player");
            Assert.Greater(Vector3.Distance(enemy.transform.position, player.transform.position), 4f, "Too close to the player");
            foreach (EnemyBase other in spawner.AliveEnemies)
                if (other != enemy)
                    Assert.Greater(Vector3.Distance(enemy.transform.position, other.transform.position), 2f, "Too close to each other");
        }
    }

    // ------------------------------------------------------------------
    // 16. The cap also counts for a wave that spawns together: the others wait for a free place
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator Wave_SpawnTogether_KeepsToTheCap()
    {
        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = new Vector3(0f, -0.5f, 0f);
        ground.transform.localScale = new Vector3(120f, 1f, 120f);
        spawned.Add(ground);

        var spawner = DefaultSpawner();
        var wave = CreateWave(2, Group(EnemyPrefab(), 4));
        SetField(wave, "spawnTogether", true);
        SetField(wave, "spawnWindow", 1f);

        Assert.IsTrue(spawner.StartWave(wave));
        float end = Time.time + 4f;
        while (Time.time < end)
        {
            Assert.LessOrEqual(spawner.AliveCount, 2, "More enemies than the cap");
            yield return null;
        }
        Assert.AreEqual(2, spawner.AliveCount, "Two should be out");
        Assert.IsTrue(spawner.IsSpawning, "The other two should still be waiting");
    }
}
