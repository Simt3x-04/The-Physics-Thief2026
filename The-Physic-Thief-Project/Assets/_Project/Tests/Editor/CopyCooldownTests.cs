using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using PhysicsThief.Player;
using PhysicsThief.Properties;

namespace PhysicsThief.Tests
{
    /// <summary>
    /// Copy cooldown: after an attribute is copied from an object, that attribute of that object cannot be copied
    /// again for a few seconds, while the object's other attributes and other objects stay copyable.
    /// </summary>
    public class CopyCooldownTests
    {
        private readonly List<GameObject> created = new List<GameObject>();
        private BriefcaseInventory inventory;
        private PlayerScanner scanner;
        private string lastMessage;

        [SetUp]
        public void SetUp()
        {
            // Edit mode: Awake and OnEnable do not run, so the scanner needs no PlayerInputHandler.
            var scannerGO = new GameObject("TestScanner");
            created.Add(scannerGO);
            inventory = scannerGO.AddComponent<BriefcaseInventory>();
            scanner = scannerGO.AddComponent<PlayerScanner>();
            SetPrivate(scanner, "inventory", inventory);
            inventory.Model.UnlockSlots(BriefcaseModel.MaxSlotCount);
            lastMessage = null;
            scanner.OnMessage += m => lastMessage = m;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in created)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            created.Clear();
        }

        [Test]
        public void SameAttribute_CannotFillSeveralSlotsInOneScan()
        {
            PhysicalObject campfire = CreateObject("Campfire");
            Aim(campfire);

            Assert.IsTrue(scanner.CopyProperty(AttributeType.Temperature), "first copy");
            Assert.IsFalse(scanner.CopyProperty(AttributeType.Temperature), "second copy in the same scan");
            Assert.IsFalse(scanner.CopyProperty(AttributeType.Temperature), "third copy in the same scan");

            Assert.IsTrue(inventory.Model.GetSlot(0).HasValue);
            Assert.IsFalse(inventory.Model.GetSlot(1).HasValue, "no second slot filled");
            Assert.IsFalse(inventory.Model.GetSlot(2).HasValue, "no third slot filled");
            Assert.AreEqual(5f, campfire.GetCopyCooldown(AttributeType.Temperature), 0.1f);
            StringAssert.Contains("recharging", lastMessage);
        }

        [Test]
        public void OtherAttributesOfTheSameObject_StayCopyable()
        {
            Aim(CreateObject("Campfire"));

            Assert.IsTrue(scanner.CopyProperty(AttributeType.Temperature));
            Assert.IsTrue(scanner.CopyProperty(AttributeType.Mass), "Mass is not on cooldown");
            Assert.IsTrue(scanner.CopyProperty(AttributeType.Hardness), "Hardness is not on cooldown");
        }

        [Test]
        public void SameAttributeOfAnotherObject_StaysCopyable()
        {
            Aim(CreateObject("Campfire A"));
            Assert.IsTrue(scanner.CopyProperty(AttributeType.Temperature));

            Aim(CreateObject("Campfire B"));
            Assert.IsTrue(scanner.CopyProperty(AttributeType.Temperature), "the cooldown belongs to the first campfire only");
        }

        [Test]
        public void FailedCopy_StartsNoCooldown()
        {
            for (int i = 0; i < BriefcaseModel.MaxSlotCount; i++)
            {
                inventory.Model.TryAdd(new PropertyValue(AttributeType.Mass, 1f));
            }
            PhysicalObject campfire = CreateObject("Campfire");
            Aim(campfire);

            Assert.IsFalse(scanner.CopyProperty(AttributeType.Temperature), "briefcase full");
            Assert.AreEqual(0f, campfire.GetCopyCooldown(AttributeType.Temperature), "nothing was taken");
        }

        [Test]
        public void ZeroCooldown_TurnsTheRuleOff()
        {
            SetPrivate(scanner, "copyCooldown", 0f);
            Aim(CreateObject("Campfire"));

            Assert.IsTrue(scanner.CopyProperty(AttributeType.Temperature));
            Assert.IsTrue(scanner.CopyProperty(AttributeType.Temperature));
        }

        [Test]
        public void ResetState_ClearsTheCooldown()
        {
            PhysicalObject campfire = CreateObject("Campfire");
            Aim(campfire);
            Assert.IsTrue(scanner.CopyProperty(AttributeType.Temperature));

            campfire.ResetState();

            Assert.AreEqual(0f, campfire.GetCopyCooldown(AttributeType.Temperature));
            Assert.IsTrue(scanner.CopyProperty(AttributeType.Temperature));
        }

        // ---------- helpers ----------

        private PhysicalObject CreateObject(string name)
        {
            var go = new GameObject(name);
            created.Add(go);
            return go.AddComponent<PhysicalObject>();
        }

        /// <summary>Stands in for holding right click on the object (CurrentTarget is set by Update in play mode).</summary>
        private void Aim(PhysicalObject target)
        {
            typeof(PlayerScanner).GetProperty(nameof(PlayerScanner.CurrentTarget)).SetValue(scanner, target);
        }

        private static void SetPrivate(object owner, string name, object value)
        {
            owner.GetType().GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(owner, value);
        }
    }
}
