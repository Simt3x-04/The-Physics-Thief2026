using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PhysicsThief.Core;
using PhysicsThief.Enemies;
using PhysicsThief.Properties;

/// <summary>
/// Tests for MathExamMiniBoss. The boss is built in code (there is no test prefab) with a MathExamData
/// created at runtime, so the tests do not depend on the values in Assets/Data/Enemy/MathExamData.asset.
/// </summary>
public class MathExamTest
{
    private const float MaxHP = 100f;
    private const float AttackInterval = 0.3f;
    private const float AttackRange = 50f;
    private const float FirePointHeight = 1f; // same as the default eyeHeight: shots travel flat
    private const int SpreadPhaseOne = 3;
    private const int SpreadPhaseTwo = 5;
    private const float SpreadAngle = 15f;
    private const int RadialCount = 12;
    private const float RadialRadius = 1f;
    private const float Grade5Damage = 15f;   // phase one
    private const float Grade4Damage = 25f;   // phase two
    private const float PhaseTwoPercentage = 0.5f;
    private const float PhaseTwoSpeedMult = 1.5f;

    private const string Grade5Name = "Grade5Template";
    private const string Grade4Name = "Grade4Template";

    private readonly List<Object> spawned = new List<Object>();
    private GameObject bossGo;
    private GameObject player;

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        foreach (var p in Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None))
            Object.Destroy(p.gameObject);
        foreach (var o in spawned)
            if (o != null) Object.Destroy(o);
        spawned.Clear();
        bossGo = null;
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

    /// <summary>Active projectile used as "prefab". It must be active, otherwise the clones skip Awake and Launch fails.</summary>
    private Projectile CreateProjectileTemplate(string name)
    {
        var go = new GameObject(name);
        // Far away and far from each other: overlapping templates collide and Projectile destroys them both
        go.transform.position = new Vector3(100f * spawned.Count, -500f, 0f);
        go.AddComponent<SphereCollider>().radius = 0.2f;
        spawned.Add(go);
        return go.AddComponent<Projectile>();
    }

    private MathExamData CreateData(params BossAttackPattern[] cycle)
    {
        var data = ScriptableObject.CreateInstance<MathExamData>();
        spawned.Add(data);

        SetField(data, "maxHP", MaxHP);
        SetField(data, "attackRange", AttackRange);
        SetField(data, "detectionRange", 100f);
        SetField(data, "turnSpeed", 360f);
        SetField(data, "damageReduction", 0f);

        SetField(data, "gradeFivePrefab", CreateProjectileTemplate(Grade5Name));
        SetField(data, "gradeFourPrefab", CreateProjectileTemplate(Grade4Name));
        SetField(data, "gradeFiveDamage", Grade5Damage);
        SetField(data, "gradeFourDamage", Grade4Damage);
        SetField(data, "phaseTwoHPPercentage", PhaseTwoPercentage);
        SetField(data, "phaseTwoSpeedMult", PhaseTwoSpeedMult);
        SetField(data, "attackInterval", AttackInterval);
        SetField(data, "patternCycle", cycle.Length > 0 ? cycle : new[] { BossAttackPattern.Single });
        SetField(data, "spreadCountPhaseOne", SpreadPhaseOne);
        SetField(data, "spreadCountPhaseTwo", SpreadPhaseTwo);
        SetField(data, "spreadAngle", SpreadAngle);
        SetField(data, "radialCount", RadialCount);
        SetField(data, "radialSpawnRadius", RadialRadius);
        return data;
    }

    private DummyTarget CreatePlayer(Vector3 position)
    {
        player = new GameObject("FakePlayer");
        player.tag = "Player";
        player.transform.position = position;
        spawned.Add(player);

        var torso = GameObject.CreatePrimitive(PrimitiveType.Cube);
        torso.name = "FakePlayerBody";
        torso.transform.SetParent(player.transform, false);
        torso.transform.localPosition = new Vector3(0f, 1f, 0f);
        torso.transform.localScale = new Vector3(1f, 2f, 1f);

        return player.AddComponent<DummyTarget>();
    }

    /// <summary>Builds the boss inactive, injects data and fire point, then activates it (Awake runs here).</summary>
    private MathExamMiniBoss CreateBoss(EnemyData data)
    {
        bossGo = new GameObject("MathExamBoss");
        bossGo.SetActive(false);
        spawned.Add(bossGo);

        bossGo.AddComponent<HealthComponent>();
        bossGo.AddComponent<PhysicalObject>();
        var boss = bossGo.AddComponent<MathExamMiniBoss>();

        var firePoint = new GameObject("FirePoint").transform;
        firePoint.SetParent(bossGo.transform, false);
        firePoint.localPosition = new Vector3(0f, FirePointHeight, 0f);

        SetField(boss, "data", data);
        SetField(boss, "firePoint", firePoint);

        bossGo.SetActive(true);
        return boss;
    }

    /// <summary>Player + boss, then one frame so Start runs and the boss locks on the player.</summary>
    private IEnumerator BuildScene(Vector3 playerPosition, BossAttackPattern[] cycle,
        System.Action<MathExamMiniBoss, MathExamData, DummyTarget> result)
    {
        var target = CreatePlayer(playerPosition);
        var data = CreateData(cycle);
        var boss = CreateBoss(data);
        yield return null;
        Assert.IsNotNull(boss.Target, "The boss did not lock on the player in Start");
        result(boss, data, target);
    }

    private List<Projectile> BossProjectiles() =>
        Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None)
            .Where(p => p != null && p.Owner == bossGo).ToList();

    /// <summary>Calls Attack() and returns only the projectiles that call created.</summary>
    private List<Projectile> AttackAndCollect(MathExamMiniBoss boss)
    {
        var before = new HashSet<Projectile>(BossProjectiles());
        boss.Attack();
        return BossProjectiles().Where(p => !before.Contains(p)).ToList();
    }

    private static Vector3 Dir(Projectile p) => p.GetComponent<Rigidbody>().linearVelocity.normalized;

    // ------------------------------------------------------------------
    // 1. Awake with the wrong data type disables the boss
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator MathExam_WithoutMathExamData_DisablesItself()
    {
        var plainData = ScriptableObject.CreateInstance<EnemyData>();
        spawned.Add(plainData);

        LogAssert.Expect(LogType.Error, "No MathExamData!");
        var boss = CreateBoss(plainData);
        yield return null;

        Assert.IsFalse(boss.enabled, "With a plain EnemyData the boss should disable itself");
    }

    // ------------------------------------------------------------------
    // 2. Starts in phase one: grade 5, normal speed
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator MathExam_StartsInPhaseOne()
    {
        MathExamMiniBoss boss = null;
        yield return BuildScene(new Vector3(0f, 0f, 8f), new BossAttackPattern[0], (b, d, t) => boss = b);

        Assert.IsFalse(boss.IsPhaseTwo, "The boss should start in phase one");
        Assert.AreEqual(5, boss.CurrentGrade, "In phase one the boss throws '5'");
        Assert.AreEqual(1f, boss.SpeedMult, 0.0001f, "In phase one the speed multiplier is 1");
    }

    // ------------------------------------------------------------------
    // 3. Phase two starts exactly at the HP threshold, and only once
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator MathExam_EntersPhaseTwo_AtHealthThreshold_OnlyOnce()
    {
        MathExamMiniBoss boss = null;
        yield return BuildScene(new Vector3(0f, 0f, 8f), new BossAttackPattern[0], (b, d, t) => boss = b);

        var events = new List<int>();
        boss.PhaseChanged += events.Add;

        float threshold = MaxHP * PhaseTwoPercentage;

        // Just above the threshold: still phase one
        boss.TakeDamage(MaxHP - threshold - 1f);
        yield return null;
        Assert.IsFalse(boss.IsPhaseTwo, $"Phase two started above {PhaseTwoPercentage:P0} HP");
        Assert.IsEmpty(events, "PhaseChanged fired too early");

        // Exactly on the threshold: phase two
        boss.TakeDamage(1f);
        yield return null;
        Assert.IsTrue(boss.IsPhaseTwo, $"Phase two did not start at {PhaseTwoPercentage:P0} HP");
        Assert.AreEqual(4, boss.CurrentGrade, "In phase two the boss throws '4'");
        Assert.AreEqual(PhaseTwoSpeedMult, boss.SpeedMult, 0.0001f, "Wrong phase-two speed multiplier");
        CollectionAssert.AreEqual(new[] { 2 }, events, "PhaseChanged should fire once with 2");

        // More damage: no second event
        boss.TakeDamage(10f);
        yield return null;
        yield return null;
        CollectionAssert.AreEqual(new[] { 2 }, events, "PhaseChanged fired more than once");
    }

    // ------------------------------------------------------------------
    // 4. A single '5' is aimed at the player, owned by the boss, and deals grade-5 damage
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator MathExam_SingleShot_AimsAtPlayer_AndDealsGradeFiveDamage()
    {
        MathExamMiniBoss boss = null;
        DummyTarget target = null;
        var playerPos = new Vector3(3f, 0f, 8f); // off-axis, so the aim really matters
        yield return BuildScene(playerPos, new[] { BossAttackPattern.Single }, (b, d, t) => { boss = b; target = t; });

        var shots = AttackAndCollect(boss);
        Assert.AreEqual(1, shots.Count, "A Single attack should fire exactly one projectile");

        var shot = shots[0];
        StringAssert.StartsWith(Grade5Name, shot.name, "Phase one should use the grade-5 prefab");
        Assert.AreEqual(Grade5Damage, shot.Damage, 0.001f, "The '5' should carry Grade Five Damage");

        Vector3 firePos = bossGo.transform.position + Vector3.up * FirePointHeight;
        Vector3 expected = (playerPos + Vector3.up * 1f - firePos).normalized; // eyeHeight = 1
        Assert.Less(Vector3.Angle(expected, Dir(shot)), 1f, "The '5' is not aimed at the player");

        float end = Time.time + 3f;
        while (target.Hits == 0 && Time.time < end) yield return null;

        Assert.AreEqual(1, target.Hits, "The '5' did not hit the player");
        Assert.AreEqual(Grade5Damage, target.TotalDamage, 0.001f, "The player took the wrong damage");
    }

    // ------------------------------------------------------------------
    // 5. Attack cycles through the pattern list and respects the attack interval
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator MathExam_Attack_FollowsPatternCycle_AndWaitsAttackInterval()
    {
        MathExamMiniBoss boss = null;
        var cycle = new[] { BossAttackPattern.Single, BossAttackPattern.Spread, BossAttackPattern.Radial, BossAttackPattern.Single };
        yield return BuildScene(new Vector3(0f, 0f, 8f), cycle, (b, d, t) => boss = b);

        Assert.AreEqual(1, AttackAndCollect(boss).Count, "1st attack should be Single (1 projectile)");

        // Interval still running: nothing
        Assert.AreEqual(0, AttackAndCollect(boss).Count, "The boss attacked again before Attack Interval passed");

        yield return new WaitForSeconds(AttackInterval + 0.05f);
        Assert.AreEqual(SpreadPhaseOne, AttackAndCollect(boss).Count, "2nd attack should be Spread (phase-one count)");

        yield return new WaitForSeconds(AttackInterval + 0.05f);
        Assert.AreEqual(RadialCount, AttackAndCollect(boss).Count, "3rd attack should be Radial");

        yield return new WaitForSeconds(AttackInterval + 0.05f);
        Assert.AreEqual(1, AttackAndCollect(boss).Count, "4th attack should be Single");

        // Cycle wraps around
        yield return new WaitForSeconds(AttackInterval + 0.05f);
        Assert.AreEqual(1, AttackAndCollect(boss).Count, "After the last pattern the cycle should restart from the first");
    }

    // ------------------------------------------------------------------
    // 6. Out of Attack Range the boss does not shoot
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator MathExam_DoesNotAttack_OutOfAttackRange()
    {
        MathExamMiniBoss boss = null;
        yield return BuildScene(new Vector3(0f, 0f, AttackRange + 5f), new[] { BossAttackPattern.Single }, (b, d, t) => boss = b);

        Assert.AreEqual(0, AttackAndCollect(boss).Count, "The boss fired at a player outside Attack Range");

        player.transform.position = new Vector3(0f, 0f, AttackRange - 5f);
        Assert.AreEqual(1, AttackAndCollect(boss).Count, "The boss did not fire once the player came in range");
    }

    // ------------------------------------------------------------------
    // 7. Spread: projectiles fan out SpreadAngle apart, symmetric around the aim
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator MathExam_Spread_FansOutAroundTheAim()
    {
        MathExamMiniBoss boss = null;
        yield return BuildScene(new Vector3(0f, 0f, 8f), new[] { BossAttackPattern.Spread }, (b, d, t) => boss = b);

        var shots = AttackAndCollect(boss);
        Assert.AreEqual(SpreadPhaseOne, shots.Count, "Wrong number of projectiles in the spread");

        Vector3 aim = boss.AimDirection();
        var angles = shots.Select(p => Vector3.SignedAngle(aim, Dir(p), Vector3.up)).OrderBy(a => a).ToList();

        for (int i = 0; i < angles.Count; i++)
        {
            float expected = (i - (SpreadPhaseOne - 1) * 0.5f) * SpreadAngle;
            Assert.AreEqual(expected, angles[i], 0.5f, $"Spread projectile {i} has the wrong angle");
        }
    }

    // ------------------------------------------------------------------
    // 8. Phase two: grade-4 prefab and damage, bigger spread
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator MathExam_PhaseTwo_ThrowsFours_WithBiggerSpread()
    {
        MathExamMiniBoss boss = null;
        yield return BuildScene(new Vector3(0f, 0f, 8f), new[] { BossAttackPattern.Spread }, (b, d, t) => boss = b);

        boss.TakeDamage(MaxHP * (1f - PhaseTwoPercentage) + 1f);
        yield return null;
        Assert.IsTrue(boss.IsPhaseTwo, "The boss did not enter phase two");

        var shots = AttackAndCollect(boss);
        Assert.AreEqual(SpreadPhaseTwo, shots.Count, "In phase two the spread should use Spread Count Phase Two");
        foreach (var p in shots)
        {
            StringAssert.StartsWith(Grade4Name, p.name, "Phase two should use the grade-4 prefab");
            Assert.AreEqual(Grade4Damage, p.Damage, 0.001f, "The '4' should carry Grade Four Damage");
        }
    }

    // ------------------------------------------------------------------
    // 9. Radial: RadialCount projectiles on a ring, evenly spaced, all pointing outwards
    // ------------------------------------------------------------------
    [UnityTest]
    public IEnumerator MathExam_Radial_FiresEvenRingAroundTheBoss()
    {
        MathExamMiniBoss boss = null;
        yield return BuildScene(new Vector3(0f, 0f, 8f), new[] { BossAttackPattern.Radial }, (b, d, t) => boss = b);

        var shots = AttackAndCollect(boss);
        Assert.AreEqual(RadialCount, shots.Count, "Wrong number of radial projectiles");

        Vector3 center = bossGo.transform.position + Vector3.up * FirePointHeight;
        foreach (var p in shots)
        {
            Vector3 offset = p.transform.position - center;
            Assert.AreEqual(0f, offset.y, 0.01f, "Radial projectiles should spawn at the Fire Point height");
            Assert.AreEqual(RadialRadius, offset.magnitude, 0.01f, "Radial projectiles should spawn at Radial Spawn Radius");
            Assert.Less(Vector3.Angle(offset, Dir(p)), 1f, "Radial projectiles should fly outwards from the boss");
        }

        var angles = shots
            .Select(p => (Vector3.SignedAngle(Vector3.forward, Dir(p), Vector3.up) + 360f) % 360f)
            .OrderBy(a => a).ToList();

        float step = 360f / RadialCount;
        for (int i = 0; i < angles.Count; i++)
        {
            float next = i + 1 < angles.Count ? angles[i + 1] : angles[0] + 360f;
            Assert.AreEqual(step, next - angles[i], 0.5f,
                $"Radial projectiles are not evenly spaced (angles: {string.Join(", ", angles.Select(a => a.ToString("F0")))}). " +
                "Check the loop in FireRadial: it should rotate by i * step");
        }
    }
}
