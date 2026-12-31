using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PhysicsThief.Enemies;
using PhysicsThief.Items;
using PhysicsThief.Level;
using PhysicsThief.UI;

/// <summary>
/// The break between two waves of the WaveDirector: grace period (over when the time is up or when every upgrade has
/// been collected), then the countdown, then the wave. Plus a check of the wave assets of the game.
/// </summary>
public class WaveDirectorTests
{
    private static readonly Vector3 Origin = new Vector3(0f, 700f, 0f);   // away from anything else in the test scene

    private readonly List<Object> created = new List<Object>();
    private WaveSpawner spawner;
    private WaveDirector director;
    private WaveWarningUI warning;
    private WaveData first;
    private WaveData second;

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (spawner != null) spawner.StopWave(true);
        foreach (Object o in created)
            if (o != null) Object.Destroy(o);
        created.Clear();
        yield return null;
    }

    [UnityTest]
    public IEnumerator Grace_LastsItsFullTime_ThenWarning_ThenNextWave()
    {
        CreateUpgrades(1);
        CreateLevel(gracePeriod: 0.6f, warningTime: 0.6f);
        yield return ClearFirstWave();

        Assert.Greater(director.GraceTimeLeft, 0f, "the grace period follows the first wave");
        yield return null;
        Assert.AreEqual("UPGRADES 0/1, NEXT WAVE IN 0:02", warning.Text, "grace period and countdown together");

        yield return Until(() => director.WarningTimeLeft > 0f);
        yield return null;
        StringAssert.StartsWith("ANOTHER WAVE IS COMING!", warning.Text);
        Assert.IsFalse(spawner.IsRunning, "the wave waits for the countdown");

        yield return Until(() => spawner.IsRunning);
        yield return null;
        Assert.AreSame(second, spawner.CurrentWave);
        Assert.IsEmpty(warning.Text, "the warning goes away when the wave starts");
    }

    [UnityTest]
    public IEnumerator Grace_EndsOnlyWhenEveryUpgradeIsCollected()
    {
        List<SlotUpgradeItem> items = CreateUpgrades(2);
        var time = Create("Time").AddComponent<DurationUpgradeItem>();   // the upgrades of the time count too
        CreateLevel(gracePeriod: 100f, warningTime: 100f);
        yield return ClearFirstWave();

        Collect(items[0]);
        yield return null;
        yield return null;
        Assert.Greater(director.GraceTimeLeft, 0f, "two upgrades are still missing");
        StringAssert.StartsWith("UPGRADES 1/3, NEXT WAVE IN 3:", warning.Text, "grace period and countdown together");

        Collect(items[1]);
        yield return null;
        yield return null;
        Assert.Greater(director.GraceTimeLeft, 0f, "the one of the time is still missing");

        Collect(time);
        yield return null;
        yield return null;
        Assert.AreEqual(0f, director.GraceTimeLeft);
        Assert.Greater(director.WarningTimeLeft, 0f, "last upgrade taken: the next wave is announced");
    }

    [UnityTest]
    public IEnumerator Grace_IsSkipped_WhenEveryUpgradeWasAlreadyCollected()
    {
        List<SlotUpgradeItem> items = CreateUpgrades(3);
        CreateLevel(gracePeriod: 100f, warningTime: 10f);
        yield return Until(() => spawner.IsRunning && !spawner.IsSpawning);
        foreach (SlotUpgradeItem item in items) Collect(item);   // during the first wave
        yield return ClearFirstWave();
        yield return null;

        Assert.AreEqual(0f, director.GraceTimeLeft);
        Assert.Greater(director.WarningTimeLeft, 9f, "only the countdown is left between the two waves");
        Assert.IsFalse(spawner.IsRunning);
    }

    [UnityTest]
    public IEnumerator BreakOfTheWave_JumpsToTheCountdown_WhenEveryUpgradeIsCollected()
    {
        List<SlotUpgradeItem> items = CreateUpgrades(2);
        CreateLevel(gracePeriod: 0f, warningTime: 10f);
        SetField(second, "breakBefore", 45f);
        yield return Until(() => spawner.IsRunning && !spawner.IsSpawning);
        Collect(items[0]);
        yield return ClearFirstWave();
        yield return null;
        Assert.Greater(director.TimeToNextWave, 43f, "one upgrade is still missing: the whole pause");

        Collect(items[1]);
        yield return null;
        yield return null;
        Assert.AreEqual(0f, director.GraceTimeLeft);
        Assert.That(director.WarningTimeLeft, Is.InRange(9f, 10f), "straight to the countdown");
    }

    [UnityTest]
    public IEnumerator Grace_WithoutItsOwnCountdown_GetsOne_WhenEveryUpgradeIsCollected()
    {
        List<SlotUpgradeItem> items = CreateUpgrades(1);
        CreateLevel(gracePeriod: 0f, warningTime: 0f, firstGracePeriod: 30f);
        yield return Until(() => director.GraceTimeLeft > 0f);
        Collect(items[0]);
        yield return null;
        yield return null;
        Assert.AreEqual(0f, director.GraceTimeLeft);
        Assert.That(director.WarningTimeLeft, Is.InRange(9f, 10f), "the wave does not come without a warning");
        Assert.IsFalse(spawner.IsRunning);
    }

    [UnityTest]
    public IEnumerator Grace_WithoutUpgradesInTheScene_IsNotSkipped()
    {
        CreateLevel(gracePeriod: 100f, warningTime: 1f);
        yield return ClearFirstWave();
        yield return null;

        Assert.Greater(director.GraceTimeLeft, 0f);
        StringAssert.StartsWith("NEXT WAVE IN 1:", warning.Text);
    }

    [UnityTest]
    public IEnumerator FirstWave_WaitsForItsOwnGracePeriod()
    {
        CreateLevel(gracePeriod: 0f, warningTime: 0f, firstGracePeriod: 0.6f);
        yield return Until(() => director.GraceTimeLeft > 0f);
        yield return null;
        Assert.IsFalse(spawner.IsRunning);
        Assert.AreEqual("NEXT WAVE IN 0:01", warning.Text);

        yield return Until(() => spawner.IsRunning);
        Assert.AreSame(first, spawner.CurrentWave);
    }

#if UNITY_EDITOR
    [Test]
    public void GameWaves_HaveTheDesignedEnemies()
    {
        CollectionAssert.AreEquivalent(new[] { typeof(AngryCarrot), typeof(SpearBeetle) }, EnemyTypes("Wave_01", 7));
        CollectionAssert.AreEquivalent(
            new[] { typeof(AngryCarrot), typeof(SpearBeetle), typeof(CornSoldier), typeof(Hornet) }, EnemyTypes("Wave_02", 10));
    }

    private static List<System.Type> EnemyTypes(string asset, int expectedTotal)
    {
        var wave = UnityEditor.AssetDatabase.LoadAssetAtPath<WaveData>($"Assets/_Project/Data/Waves/{asset}.asset");
        Assert.IsNotNull(wave, asset);
        Assert.IsTrue(wave.Groups.All(g => g.enemyPrefab != null), asset + " has a group without prefab");
        Assert.AreEqual(expectedTotal, wave.TotalEnemies, asset);
        return wave.Groups.Select(g => g.enemyPrefab.GetType()).Distinct().ToList();
    }

#endif

    // ---------------------------------------------------------------- helpers

    private IEnumerator ClearFirstWave()
    {
        yield return Until(() => spawner.IsRunning && !spawner.IsSpawning);
        Assert.AreSame(first, spawner.CurrentWave);
        spawner.DebugKillAllAlive();
        yield return null;
    }

    private static IEnumerator Until(System.Func<bool> condition)
    {
        float limit = Time.realtimeSinceStartup + 5f;
        while (!condition())
        {
            Assert.Less(Time.realtimeSinceStartup, limit, "timed out");
            yield return null;
        }
    }

    private static void Collect(BriefcaseUpgradeItem item)
    {
        typeof(PowerUpItem).GetMethod("MarkCollected", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(item, null);
    }

    private List<SlotUpgradeItem> CreateUpgrades(int count)
    {
        var items = new List<SlotUpgradeItem>();
        for (int i = 0; i < count; i++) items.Add(Create("Upgrade").AddComponent<SlotUpgradeItem>());
        return items;
    }

    private void CreateLevel(float gracePeriod, float warningTime, float firstGracePeriod = 0f)
    {
        GameObject enemy = Create("EnemyPrefab");
        enemy.SetActive(false);
        var data = ScriptableObject.CreateInstance<EnemyData>();
        created.Add(data);
        enemy.AddComponent<PhysicsThief.Core.HealthComponent>();
        enemy.AddComponent<PhysicsThief.Properties.PhysicalObject>();
        var prefab = enemy.AddComponent<WaveTestEnemy>();
        SetField(prefab, "data", data);
        enemy.SetActive(true);

        first = CreateWave(prefab);
        second = CreateWave(prefab);

        Transform point = Create("SpawnPoint").transform;
        GameObject spawnerObject = Create("WaveSpawner");
        spawnerObject.SetActive(false);
        spawner = spawnerObject.AddComponent<WaveSpawner>();
        SetField(spawner, "spawnPoints", new[] { point });
        spawnerObject.SetActive(true);

        GameObject root = Create("Waves");
        root.SetActive(false);
        director = root.AddComponent<WaveDirector>();
        warning = root.AddComponent<WaveWarningUI>();
        SetField(director, "firstWaveDelay", 0f);
        SetField(director, "endGameAfterLastWave", false);
        SetField(director, "steps", new[]
        {
            new WaveDirector.Step { spawner = spawner, wave = first, gracePeriod = firstGracePeriod },
            new WaveDirector.Step { spawner = spawner, wave = second, gracePeriod = gracePeriod, warningTime = warningTime }
        });
        root.SetActive(true);
    }

    private WaveData CreateWave(EnemyBase prefab)
    {
        var wave = ScriptableObject.CreateInstance<WaveData>();
        created.Add(wave);
        SetField(wave, "groups", new List<WaveData.SpawnGroup> { new WaveData.SpawnGroup { enemyPrefab = prefab, count = 1 } });
        return wave;
    }

    private GameObject Create(string name)
    {
        var go = new GameObject(name);
        go.transform.position = Origin;
        created.Add(go);
        return go;
    }

    private static void SetField(object obj, string name, object value)
    {
        for (System.Type t = obj.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
            if (f == null) continue;
            f.SetValue(obj, value);
            return;
        }
        Assert.Fail($"{obj.GetType().Name} has no field named '{name}'");
    }
}
