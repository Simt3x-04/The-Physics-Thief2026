using NUnit.Framework;
using PhysicsThief.Properties;

namespace PhysicsThief.Tests
{
    public class DamageRulesTests
    {
        [Test]
        public void Heat_GrowsWithTemperature_AndNeverKillsTheWeakestEnemyAtOnce()
        {
            Assert.AreEqual(0f, DamageRules.HeatDamagePerPaste(99f));
            Assert.AreEqual(5f, DamageRules.HeatDamagePerPaste(100f), 0.01f);
            Assert.AreEqual(11f, DamageRules.HeatDamagePerPaste(300f), 0.01f);
            Assert.AreEqual(17f, DamageRules.HeatDamagePerPaste(500f), 0.01f);
            Assert.Less(DamageRules.HeatDamagePerPaste(10000f), 20f);   // hornet: 20 HP
        }

        [Test]
        public void Crash_ASofterEnemyTakesMoreDamage_AndNeverTooMuch()
        {
            Assert.AreEqual(12f, DamageRules.CrashDamage(6f, 2f), 0.01f);
            Assert.AreEqual(8f, DamageRules.CrashDamage(6f, 3f), 0.01f);
            Assert.AreEqual(3f, DamageRules.CrashDamage(6f, 8f), 0.01f);
            Assert.AreEqual(0f, DamageRules.CrashDamage(2f, 1f));
            Assert.AreEqual(DamageRules.MaxDamageToOthers, DamageRules.CrashDamage(50f, 1f));
        }

        [Test]
        public void ObjectHittingAnEnemy_IsWeighedByTheEnemysHardness()
        {
            float normal = DamageRules.ImpactDamageToEnemy(6f, 50f, 3f, 3f);
            Assert.Greater(normal, 3f);   // the campfire at carrot speed must be noticeable
            Assert.Greater(DamageRules.ImpactDamageToEnemy(6f, 50f, 3f, 2f), normal);
            Assert.Less(DamageRules.ImpactDamageToEnemy(6f, 50f, 3f, 8f), normal);
        }

        [Test]
        public void Impact_SlowBumpsDoNothing()
        {
            Assert.AreEqual(0f, DamageRules.ImpactDamage(2f, 1000f, 10f));
        }

        [Test]
        public void Impact_GrowsWithSpeedMassAndHardness()
        {
            float barrel = DamageRules.ImpactDamage(10f, 25f, 3f);
            Assert.Greater(DamageRules.ImpactDamage(20f, 25f, 3f), barrel);
            Assert.Greater(DamageRules.ImpactDamage(10f, 200f, 3f), barrel);
            Assert.Greater(DamageRules.ImpactDamage(10f, 25f, 8f), barrel);
        }

        [Test]
        public void Impact_HardnessWeighsTheMost()
        {
            float start = DamageRules.ImpactDamage(10f, 25f, 4f);
            float twiceAsHard = DamageRules.ImpactDamage(10f, 25f, 8f) / start;
            float twiceAsHeavy = DamageRules.ImpactDamage(10f, 50f, 4f) / start;
            float twiceAsFast = DamageRules.ImpactDamage(18f, 25f, 4f) / start;   // twice the speed above the threshold
            Assert.Greater(twiceAsHard, twiceAsFast);
            Assert.Greater(twiceAsHard, twiceAsHeavy);
        }
    }
}
