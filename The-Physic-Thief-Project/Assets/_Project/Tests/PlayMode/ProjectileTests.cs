using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PhysicsThief.Core;
using PhysicsThief.Enemies;
using PhysicsThief.Player;
using PhysicsThief.Properties;

/// <summary>Fake target: records the hits it receives.</summary>
public class DummyTarget : MonoBehaviour, IDamageable
{
    public int Hits;
    public float TotalDamage;

    public void TakeDamage(float amount)
    {
        Hits++;
        TotalDamage += amount;
    }
}

public class ProjectileTests
{
    private GameObject owner;
    private GameObject target;
    private Projectile projectile;
    private GameObject scannerObject;

    [TearDown]
    public void TearDown()
    {
        if (owner != null) Object.Destroy(owner);
        if (target != null) Object.Destroy(target);
        if (projectile != null) Object.Destroy(projectile.gameObject);
        if (scannerObject != null) Object.Destroy(scannerObject);
    }

    private static GameObject CreateBox(string name, Vector3 position)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); // includes a BoxCollider
        go.name = name;
        go.transform.position = position;
        return go;
    }

    private Projectile CreateProjectile(Vector3 position)
    {
        var go = new GameObject("TestProjectile");
        go.transform.position = position;
        go.AddComponent<SphereCollider>().radius = 0.2f;
        return go.AddComponent<Projectile>(); // RequireComponent adds the Rigidbody
    }

    /// <summary>
    /// A projectile the player can scan and send back, like the exam's grades. Mass 25 and hardness 5 are the reference
    /// values of DamageRules (both factors 1), so a blow at v m/s deals v - 2 to a target without a PhysicalObject.
    /// </summary>
    private Projectile CreateGrade(Vector3 position, float mass = 25f, float hardness = 5f)
    {
        var go = new GameObject("TestGrade");
        go.transform.position = position;
        go.AddComponent<SphereCollider>().radius = 0.2f;
        var physical = go.AddComponent<PhysicalObject>();   // before the Projectile, whose Awake looks for it
        SetPrivate(physical, "baselineProperties", new List<PropertyValue>
        {
            new PropertyValue(AttributeType.Mass, mass),
            new PropertyValue(AttributeType.Hardness, hardness)
        });
        return go.AddComponent<Projectile>();
    }

    /// <summary>Fires a grade away from the owner, sends it back at 'speed' and waits until it breaks.</summary>
    private IEnumerator ReflectAtOwner(float speed)
    {
        projectile = CreateGrade(new Vector3(0f, 0f, 3f));
        projectile.Launch(Vector3.forward, owner, 10f);
        projectile.Reflect(Vector3.back, speed);
        yield return WaitUntilOrTimeout(() => projectile == null, 4f);
    }

    // ---------- sent back by the player: it hits like a thrown object ----------

    [UnityTest]
    public IEnumerator Reflected_HitsItsOwner_LikeAThrownObject()
    {
        owner = CreateBox("Owner", Vector3.zero);
        var ownerDummy = owner.AddComponent<DummyTarget>();

        yield return ReflectAtOwner(12f);

        Assert.AreEqual(1, ownerDummy.Hits, "the reflected projectile hits the one who shot it");
        Assert.AreEqual(10f, ownerDummy.TotalDamage, 0.2f, "DamageRules.ImpactDamage at 12 m/s: 12 - 2");
    }

    [UnityTest]
    public IEnumerator FasterReflection_HurtsMore()
    {
        owner = CreateBox("Owner", Vector3.zero);
        var ownerDummy = owner.AddComponent<DummyTarget>();

        yield return ReflectAtOwner(8f);
        float slow = ownerDummy.TotalDamage;
        yield return ReflectAtOwner(20f);
        float fast = ownerDummy.TotalDamage - slow;

        Assert.AreEqual(6f, slow, 0.2f, "8 m/s");
        Assert.AreEqual(18f, fast, 0.3f, "20 m/s");
    }

    [UnityTest]
    public IEnumerator ReflectedAtAnEnemy_ItsOwnHardnessCounts()
    {
        owner = CreateBox("Owner", Vector3.zero);
        var ownerDummy = owner.AddComponent<DummyTarget>();
        var enemyBody = owner.AddComponent<PhysicalObject>();
        SetPrivate(enemyBody, "baselineProperties", new List<PropertyValue> { new PropertyValue(AttributeType.Hardness, 2f) });

        yield return ReflectAtOwner(12f);

        // ImpactDamageToEnemy: 10 x LivingImpactScale 2 x Vulnerability(hardness 2) 1.5 = 30 (the math exam has hardness 2)
        Assert.AreEqual(30f, ownerDummy.TotalDamage, 0.5f);
    }

    [UnityTest]
    public IEnumerator ReflectedBarelyMoving_DoesNoDamage()
    {
        owner = CreateBox("Owner", Vector3.zero);
        var ownerDummy = owner.AddComponent<DummyTarget>();

        projectile = CreateGrade(new Vector3(0f, 0f, 1.5f));
        projectile.Launch(Vector3.forward, owner, 10f);
        projectile.Reflect(Vector3.back, 1.5f);   // under DamageRules.MinImpactSpeed: just a bump

        yield return WaitUntilOrTimeout(() => projectile == null, 3f);

        Assert.IsTrue(projectile == null, "it still breaks on impact");
        Assert.AreEqual(0, ownerDummy.Hits, "too slow to hurt");
    }

    [UnityTest]
    public IEnumerator Reflected_NeverHurtsThePlayer()
    {
        owner = CreateBox("Owner", new Vector3(0f, 0f, 10f));
        target = CreateBox("Player", Vector3.zero);
        target.tag = "Player";
        var playerDummy = target.AddComponent<DummyTarget>();

        projectile = CreateGrade(new Vector3(0f, 0f, 3f));
        projectile.Launch(Vector3.forward, owner, 10f);
        projectile.Reflect(Vector3.back, 12f);   // straight into the player

        yield return WaitUntilOrTimeout(() => projectile == null, 3f);

        Assert.AreEqual(0, playerDummy.Hits);
    }

    [UnityTest]
    public IEnumerator PastedVelocity_SendsItWhereThePlayerAimed()
    {
        owner = CreateBox("Owner", Vector3.zero);
        var ownerDummy = owner.AddComponent<DummyTarget>();

        projectile = CreateGrade(new Vector3(0f, 0f, 3f));
        projectile.Launch(Vector3.forward, owner, 10f);
        var physical = projectile.GetComponent<PhysicalObject>();
        Assert.AreEqual(12f, physical.GetValue(AttributeType.Velocity), 0.01f, "the scanner reads the real flight speed");

        // What PlayerScanner does when the left click is released, aimed at the owner.
        physical.ApplyProperty(AttributeType.Velocity, 12f, 3f, Vector3.back);
        Assert.IsTrue(projectile.IsReflected);

        yield return WaitUntilOrTimeout(() => ownerDummy.Hits > 0, 3f);

        Assert.AreEqual(10f, ownerDummy.TotalDamage, 0.2f);
    }

    [UnityTest]
    public IEnumerator PastedHardness_MakesTheReflectedGradeHitHarder()
    {
        owner = CreateBox("Owner", Vector3.zero);
        var ownerDummy = owner.AddComponent<DummyTarget>();

        projectile = CreateGrade(new Vector3(0f, 0f, 3f));
        projectile.Launch(Vector3.forward, owner, 10f);
        var physical = projectile.GetComponent<PhysicalObject>();
        physical.ApplyProperty(AttributeType.Hardness, 8f, 3f);                  // e.g. copied from a rock
        physical.ApplyProperty(AttributeType.Velocity, 12f, 3f, Vector3.back);

        yield return WaitUntilOrTimeout(() => ownerDummy.Hits > 0, 3f);

        // 10 x (8 / 5)^1.7 = 22.2, instead of 10
        Assert.AreEqual(22.2f, ownerDummy.TotalDamage, 0.5f);
    }

    [UnityTest]
    public IEnumerator AimingAVelocity_HoldsItInMidAir_UntilReleased()
    {
        owner = CreateBox("Owner", new Vector3(0f, 0f, -10f));
        projectile = CreateGrade(new Vector3(0f, 0f, 2f));
        projectile.Launch(Vector3.forward, owner, 10f);
        var body = projectile.GetComponent<Rigidbody>();

        // A scanner 2 m behind it, with a Velocity in the selected slot. Inactive: it needs no PlayerInputHandler.
        scannerObject = new GameObject("TestScanner");
        scannerObject.SetActive(false);
        var inventory = scannerObject.AddComponent<BriefcaseInventory>();
        var scanner = scannerObject.AddComponent<PlayerScanner>();
        SetPrivate(scanner, "rayOrigin", scannerObject.transform);
        SetPrivate(scanner, "inventory", inventory);
        inventory.Model.TryAdd(new PropertyValue(AttributeType.Velocity, 12f));
        inventory.Model.ToggleSelected(0);
        Physics.SyncTransforms();

        Assert.IsTrue(scanner.PasteProperty(), "left click on the projectile starts aiming");
        Assert.IsTrue(projectile.IsHeld);

        Vector3 heldAt = projectile.transform.position;
        for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
        Assert.Less(Vector3.Distance(heldAt, projectile.transform.position), 0.05f, "it stays in mid-air");

        projectile.OnVelocityAimEnded();   // released without a paste: it goes on as before
        Assert.IsFalse(projectile.IsHeld);
        Assert.AreEqual(12f, body.linearVelocity.z, 0.01f);
    }

    private static void SetPrivate(object owner, string name, object value)
    {
        owner.GetType().GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .SetValue(owner, value);
    }

    [UnityTest]
    public IEnumerator Projectile_DamagesTarget_WithPassedDamage_AndDestroysItself()
    {
        owner = CreateBox("Owner", Vector3.zero);
        target = CreateBox("Target", new Vector3(0f, 0f, 6f));
        var dummy = target.AddComponent<DummyTarget>();

        projectile = CreateProjectile(new Vector3(0f, 0f, 2f));
        projectile.Launch(Vector3.forward, owner, 17f);

        yield return WaitUntilOrTimeout(() => dummy.Hits > 0, 3f);
        yield return null; // give Destroy time to complete

        Assert.AreEqual(1, dummy.Hits, "Il bersaglio doveva essere colpito una volta");
        Assert.AreEqual(17f, dummy.TotalDamage, 0.001f, "Il danno deve essere quello passato a Launch");
        Assert.IsTrue(projectile == null, "Il proiettile deve distruggersi dopo l'impatto");
    }

    [UnityTest]
    public IEnumerator Projectile_DoesNotDamageItsOwner()
    {
        owner = CreateBox("Owner", Vector3.zero);
        var ownerDummy = owner.AddComponent<DummyTarget>();

        // Starts in front of the owner and is fired towards it
        projectile = CreateProjectile(new Vector3(0f, 0f, 3f));
        projectile.Launch(Vector3.back, owner, 10f);

        yield return new WaitForSeconds(1f);

        Assert.AreEqual(0, ownerDummy.Hits, "Il proiettile non deve colpire chi l'ha sparato");
    }

    private static IEnumerator WaitUntilOrTimeout(System.Func<bool> condition, float timeout)
    {
        float end = Time.time + timeout;
        while (!condition() && Time.time < end)
            yield return null;
    }
}