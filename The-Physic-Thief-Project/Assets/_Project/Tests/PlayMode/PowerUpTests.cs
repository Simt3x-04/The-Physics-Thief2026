using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PhysicsThief.Core;
using PhysicsThief.Items;
using PhysicsThief.Player;
using PhysicsThief.Properties;

namespace PhysicsThief.Tests
{
    /// <summary>
    /// Briefcase power-ups (GDD 3.5): SlotUpgradeItem (+1 slot, max 5) and DurationUpgradeItem (+1 s on pasted
    /// properties, 3 s up to 7 s). Walk-in pickup, maxed upgrades keep the item, one bonus per item, HUD message.
    /// The player here is a real Player setup (CharacterController, HealthComponent, BriefcaseInventory and a
    /// disabled PlayerController, so its camera code does not run).
    /// </summary>
    public class PowerUpTests
    {
        private static readonly Vector3 Origin = new Vector3(0f, 500f, 0f);   // away from anything else in the test scene

        private readonly List<GameObject> created = new List<GameObject>();
        private readonly List<string> messages = new List<string>();

        [SetUp]
        public void SetUp()
        {
            messages.Clear();
            PowerUpItem.PickupMessage += messages.Add;
        }

        [TearDown]
        public void TearDown()
        {
            PowerUpItem.PickupMessage -= messages.Add;
            foreach (GameObject go in created)
            {
                if (go != null) Object.DestroyImmediate(go);   // at once: [Test]s can run in the same frame
            }
            created.Clear();
        }

        // ---------- more slots ----------

        [Test]
        public void SlotItem_AddsOneSlot_AndDisappears()
        {
            PlayerController player = CreatePlayer(Origin, out BriefcaseModel model, out _);
            SlotUpgradeItem item = CreateItem<SlotUpgradeItem>(Origin + Vector3.forward * 10f);

            item.OnCollect(player);

            Assert.AreEqual(3, model.UnlockedSlots, "2 starting slots + 1");
            Assert.IsTrue(item.IsCollected);
            Assert.IsFalse(item.gameObject.activeSelf, "the item disappears");
            CollectionAssert.AreEqual(new[] { "Briefcase slot unlocked: 3/5 slots" }, messages);
        }

        [Test]
        public void SlotItem_AtFiveSlots_StaysAndSaysWhy()
        {
            PlayerController player = CreatePlayer(Origin, out BriefcaseModel model, out _);
            model.UnlockSlots(BriefcaseModel.MaxSlotCount);
            SlotUpgradeItem item = CreateItem<SlotUpgradeItem>(Origin + Vector3.forward * 10f);

            item.OnCollect(player);

            Assert.AreEqual(5, model.UnlockedSlots);
            Assert.IsFalse(item.IsCollected);
            Assert.IsTrue(item.gameObject.activeSelf, "a maxed upgrade leaves the item in place");
            CollectionAssert.AreEqual(new[] { "All 5 briefcase slots are already unlocked" }, messages);
        }

        [Test]
        public void SlotItem_GivesItsBonusOnlyOnce()
        {
            PlayerController player = CreatePlayer(Origin, out BriefcaseModel model, out _);
            SlotUpgradeItem item = CreateItem<SlotUpgradeItem>(Origin + Vector3.forward * 10f);

            item.OnCollect(player);
            item.OnCollect(player);

            Assert.AreEqual(3, model.UnlockedSlots);
            Assert.AreEqual(1, messages.Count);
        }

        [Test]
        public void ThreeSlotItems_FillTheBriefcase_TheFourthStays()
        {
            PlayerController player = CreatePlayer(Origin, out BriefcaseModel model, out _);

            for (int i = 0; i < 3; i++) CreateItem<SlotUpgradeItem>(Origin + Vector3.forward * (10f + i)).OnCollect(player);
            SlotUpgradeItem fourth = CreateItem<SlotUpgradeItem>(Origin + Vector3.forward * 20f);
            fourth.OnCollect(player);

            Assert.AreEqual(5, model.UnlockedSlots);
            Assert.IsFalse(fourth.IsCollected);
        }

        // ---------- more time ----------

        [Test]
        public void DurationItem_AddsOneSecond_AndDisappears()
        {
            PlayerController player = CreatePlayer(Origin, out BriefcaseModel model, out _);
            DurationUpgradeItem item = CreateItem<DurationUpgradeItem>(Origin + Vector3.forward * 10f);

            item.OnCollect(player);

            Assert.AreEqual(4f, model.PropertyDuration, 0.0001f, "3 s + 1 s");
            Assert.IsTrue(item.IsCollected);
            Assert.IsFalse(item.gameObject.activeSelf);
            CollectionAssert.AreEqual(new[] { "Overclock: pasted properties last 4 s" }, messages);
        }

        [Test]
        public void DurationItem_NeverGoesAboveSevenSeconds()
        {
            PlayerController player = CreatePlayer(Origin, out BriefcaseModel model, out _);
            model.UpgradeDuration(3.5f);   // 6.5 s
            DurationUpgradeItem item = CreateItem<DurationUpgradeItem>(Origin + Vector3.forward * 10f);

            item.OnCollect(player);

            Assert.AreEqual(7f, model.PropertyDuration, 0.0001f, "6.5 + 1 is capped at 7");
            Assert.IsTrue(item.IsCollected);
        }

        [Test]
        public void DurationItem_AtSevenSeconds_StaysAndSaysWhy()
        {
            PlayerController player = CreatePlayer(Origin, out BriefcaseModel model, out _);
            model.UpgradeDuration(4f);   // 7 s
            DurationUpgradeItem item = CreateItem<DurationUpgradeItem>(Origin + Vector3.forward * 10f);

            item.OnCollect(player);

            Assert.AreEqual(7f, model.PropertyDuration, 0.0001f);
            Assert.IsFalse(item.IsCollected);
            Assert.IsTrue(item.gameObject.activeSelf);
            CollectionAssert.AreEqual(new[] { "Pasted properties already last the maximum 7 s" }, messages);
        }

        [Test]
        public void DurationItem_MakesTheNextPasteLastLonger()
        {
            PlayerController player = CreatePlayer(Origin, out BriefcaseModel model, out BriefcaseInventory inventory);
            CreateItem<DurationUpgradeItem>(Origin + Vector3.forward * 10f).OnCollect(player);

            // A scanner aimed at a physical object 2 m ahead, with a Mass in the selected slot. Built inactive so
            // PlayerScanner does not subscribe to a PlayerInputHandler that this test has no use for.
            var scannerGO = new GameObject("TestScanner");
            created.Add(scannerGO);
            scannerGO.SetActive(false);
            scannerGO.transform.position = Origin + new Vector3(20f, 0f, 0f);
            var scanner = scannerGO.AddComponent<PlayerScanner>();
            SetPrivate(scanner, "rayOrigin", scannerGO.transform);
            SetPrivate(scanner, "inventory", inventory);

            GameObject target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(target);
            target.transform.position = scannerGO.transform.position + Vector3.forward * 2f;
            var physical = target.AddComponent<PhysicalObject>();
            Physics.SyncTransforms();

            Assert.AreEqual(CopyResult.Success, model.TryAdd(new PropertyValue(AttributeType.Mass, 600f)));
            Assert.IsTrue(model.ToggleSelected(0));
            Assert.IsTrue(scanner.PasteProperty(), "paste on the cube");

            Assert.AreEqual(4f, physical.GetDuration(AttributeType.Mass), 0.0001f, "the pasted Mass lasts 4 s, not 3 s");
        }

        // ---------- who can pick it up ----------

        [Test]
        public void DeadPlayer_CannotTakeAnUpgrade()
        {
            PlayerController player = CreatePlayer(Origin, out BriefcaseModel model, out _);
            player.GetComponent<HealthComponent>().Die();
            SlotUpgradeItem item = CreateItem<SlotUpgradeItem>(Origin + Vector3.forward * 10f);

            item.OnCollect(player);

            Assert.AreEqual(2, model.UnlockedSlots);
            Assert.IsFalse(item.IsCollected);
        }

        [Test]
        public void TriggerFromSomethingElse_IsIgnored()
        {
            CreatePlayer(Origin, out BriefcaseModel model, out _);
            SlotUpgradeItem item = CreateItem<SlotUpgradeItem>(Origin + Vector3.forward * 10f);
            GameObject prop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            created.Add(prop);

            item.SendMessage("OnTriggerEnter", prop.GetComponent<Collider>());

            Assert.AreEqual(2, model.UnlockedSlots);
            Assert.IsFalse(item.IsCollected);
        }

        [Test]
        public void TriggerFromThePlayer_TakesTheItem()
        {
            PlayerController player = CreatePlayer(Origin, out BriefcaseModel model, out _);
            SlotUpgradeItem item = CreateItem<SlotUpgradeItem>(Origin + Vector3.forward * 10f);

            item.SendMessage("OnTriggerEnter", player.GetComponent<CharacterController>());

            Assert.AreEqual(3, model.UnlockedSlots);
            Assert.IsTrue(item.IsCollected);
        }

        [Test]
        public void Apples_AreNotTakenByWalkingIntoThem()
        {
            PlayerController player = CreatePlayer(Origin, out _, out _);
            player.GetComponent<HealthComponent>().TakeDamage(50f);
            var appleGO = new GameObject("TestApple");
            created.Add(appleGO);
            appleGO.AddComponent<SphereCollider>().isTrigger = true;
            var apple = appleGO.AddComponent<AppleItem>();

            appleGO.SendMessage("OnTriggerEnter", player.GetComponent<CharacterController>());

            Assert.IsTrue(apple.IsAvailable, "apples are eaten with E only");
            Assert.AreEqual(50f, player.GetComponent<HealthComponent>().CurrentHP);
        }

        [Test]
        public void Item_IsMadeATriggerWithAKinematicBody()
        {
            SlotUpgradeItem item = CreateItem<SlotUpgradeItem>(Origin + Vector3.forward * 10f);

            Assert.IsTrue(item.GetComponent<Collider>().isTrigger);
            Assert.IsTrue(item.GetComponent<Rigidbody>().isKinematic);
            Assert.IsFalse(item.GetComponent<Rigidbody>().useGravity);
        }

        /// <summary>The real path: the player's CharacterController walks into the item's trigger.</summary>
        [UnityTest]
        public IEnumerator WalkingIntoTheItem_PicksItUp()
        {
            PlayerController player = CreatePlayer(Origin, out BriefcaseModel model, out _);
            DurationUpgradeItem item = CreateItem<DurationUpgradeItem>(Origin + Vector3.forward * 3f);
            CharacterController controller = player.GetComponent<CharacterController>();
            yield return new WaitForFixedUpdate();

            for (int i = 0; i < 60 && !item.IsCollected; i++)
            {
                controller.Move(Vector3.forward * 0.1f);
                yield return new WaitForFixedUpdate();
            }

            Assert.IsTrue(item.IsCollected, "walking through the trigger picks the item up");
            Assert.AreEqual(4f, model.PropertyDuration, 0.0001f);
        }

        // ---------- helpers ----------

        private PlayerController CreatePlayer(Vector3 position, out BriefcaseModel model, out BriefcaseInventory inventory)
        {
            var go = new GameObject("TestPlayer");
            created.Add(go);
            go.SetActive(false);
            go.transform.position = position;
            go.AddComponent<HealthComponent>();
            inventory = go.AddComponent<BriefcaseInventory>();
            var player = go.AddComponent<PlayerController>();   // also adds the CharacterController
            player.enabled = false;                              // no Start/Update: they need the game camera
            go.SetActive(true);
            model = inventory.Model;
            return player;
        }

        private T CreateItem<T>(Vector3 position) where T : BriefcaseUpgradeItem
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);   // BoxCollider, made a trigger by the item
            created.Add(go);
            go.name = typeof(T).Name;
            go.transform.position = position;
            T item = go.AddComponent<T>();
            Physics.SyncTransforms();
            return item;
        }

        private static void SetPrivate(object owner, string name, object value)
        {
            FieldInfo field = owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, owner.GetType().Name + "." + name);
            field.SetValue(owner, value);
        }
    }
}
