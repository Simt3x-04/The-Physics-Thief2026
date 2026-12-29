using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsThief.Properties;
using PhysicsThief.UI;

namespace PhysicsThief.Player
{
    /// <summary>
    /// X: Gino opens the briefcase and looks into it to throw something away. The properties are inside, each one a ball of
    /// energy in its own color: keys 1-5, or a click on the energy, make it fly out. X again or Esc closes the briefcase.
    /// Meanwhile the mouse moves a cursor instead of the view; walking, sprinting and jumping go on as always.
    /// It decides and moves the view; FirstPersonHandsAction holds the briefcase, BriefcaseDiscardView writes the labels.
    /// PlayerScanner adds it to its own object: nothing to place in the scene.
    /// </summary>
    [DefaultExecutionOrder(110)]    // after the hands (100): the labels follow the energies in the same frame
    public class BriefcaseDiscard : MonoBehaviour
    {
        private const float LookDown = 35f;         // degrees: the horizon stays just inside the top of the screen
        private const float LookTime = 0.32f;       // seconds to look down or back up
        private const float FirstEnergy = 0.34f;    // seconds before the energies appear, one after the other
        private const float NextEnergy = 0.05f;
        private const float GrowTime = 0.18f;
        private const float ShrinkTime = 0.08f;
        private const float ReachOnScreen = 0.065f; // how near the cursor has to be, compared with the height of the screen

        private static BriefcaseDiscard open;

        /// <summary>True while Gino is looking into the briefcase.</summary>
        public static bool IsAnyOpen => open != null;

        private readonly List<StolenLight.StoredEnergy> energies = new List<StolenLight.StoredEnergy>();
        private PlayerScanner scanner;
        private PlayerInputHandler input;
        private PlayerController player;
        private FirstPersonHandsAction hands;
        private BriefcaseDiscardView view;
        private float look;         // 0 = normal view, 1 = looking down
        private float openFor;      // seconds
        private bool turned;        // the view is still ours

        private BriefcaseModel Model => scanner.Inventory.Model;
        private bool IsOpen => open == this;

        // ---------- open / close ----------

        private void OnEnable()
        {
            scanner = GetComponent<PlayerScanner>();
            input = scanner != null ? scanner.Input : null;
            if (input == null) return;
            input.TrashPressed += Toggle;
            input.NumberPressed += HandleNumber;
            input.PastePressed += HandleClick;
        }

        private void OnDisable()
        {
            if (input != null)
            {
                input.TrashPressed -= Toggle;
                input.NumberPressed -= HandleNumber;
                input.PastePressed -= HandleClick;
            }
            Close();
            look = 0f;
            TurnView();
        }

        private void OnDestroy()
        {
            if (view != null) Destroy(view.gameObject);
        }

        /// <summary>Closes the briefcase if it is open. False if it was not (Esc: then it is the pause menu's turn).</summary>
        public static bool CloseOpenBriefcase()
        {
            if (open == null) return false;
            open.Close();
            return true;
        }

        private void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        private void Open()
        {
            if (!PlayerInteractor.IsGameplayActive || scanner.IsAiming || scanner.Inventory == null) return;
            // Looked for now and not in Awake: PlayerController.Start puts the camera under the player.
            if (player == null) player = GetComponentInParent<PlayerController>();
            if (player == null) return;
            if (hands == null) hands = player.GetComponentInChildren<FirstPersonHandsAction>();
            if (view == null) view = BriefcaseDiscardView.Create();

            open = this;
            scanner.BriefcaseOpen = true;
            openFor = 0f;
            energies.Clear();
            UpdateEnergies(0f);
            if (hands != null) hands.OpenBriefcase(energies);
            ShowCursor();
        }

        private void Close()
        {
            if (!IsOpen) return;
            open = null;
            scanner.BriefcaseOpen = false;
            if (hands != null) hands.CloseBriefcase();
            // In a menu or on the death screen the cursor belongs to the GameManager.
            if (!PlayerInteractor.IsGameplayActive) return;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private static void ShowCursor()
        {
            Cursor.lockState = CursorLockMode.Confined;
            Cursor.visible = true;
        }

        // ---------- every frame ----------

        private void Update()
        {
            if (IsOpen && !PlayerInteractor.IsGameplayActive) Close();   // pause, guide, death

            if (IsOpen)
            {
                if (Cursor.lockState != CursorLockMode.Confined) ShowCursor();
                openFor += Time.deltaTime;
            }
            look = Mathf.MoveTowards(look, IsOpen ? 1f : 0f, Time.deltaTime / LookTime);
            TurnView();
            UpdateEnergies(Time.deltaTime);
        }

        private void LateUpdate()
        {
            if (view == null) return;
            int pointed = Pointed();
            view.Show(IsOpen && openFor > FirstEnergy, Model, pointed);
            for (int i = 0; i < energies.Count; i++) view.Place(i, OnScreen(i));
        }

        /// <summary>Only the angle of the camera changes, so Gino still walks where he was going.</summary>
        private void TurnView()
        {
            if (player == null || !turned && look <= 0f) return;
            turned = look > 0f;
            player.pitchOverride = LookDown;
            player.pitchOverrideWeight = Mathf.SmoothStep(0f, 1f, look);
            player.actionForwardShift = player.lookDownForwardShift;    // like looking down with the mouse
            // Free again a moment after closing: the jump of the cursor when it gets locked must not turn the view.
            player.lookLocked = IsOpen || look > 0.6f;
        }

        private void UpdateEnergies(float dt)
        {
            if (!IsOpen && energies.Count == 0) return;
            while (energies.Count < Model.UnlockedSlots) energies.Add(new StolenLight.StoredEnergy());

            int pointed = Pointed();
            for (int i = 0; i < energies.Count; i++)
            {
                StolenLight.StoredEnergy energy = energies[i];
                PropertyValue? content = Model.GetSlot(i);
                bool shown = IsOpen && content.HasValue && openFor >= FirstEnergy + i * NextEnergy;
                if (content.HasValue) energy.color = AttributePalette.Get(content.Value.type);
                energy.size = Mathf.MoveTowards(energy.size, shown ? 1f : 0f, dt / (shown ? GrowTime : ShrinkTime));
                energy.shine = Mathf.MoveTowards(energy.shine, i == pointed ? 1f : 0f, dt / 0.1f);
            }
        }

        // ---------- choosing ----------

        private void HandleNumber(int slot)
        {
            if (IsOpen && openFor >= FirstEnergy) Discard(slot);
        }

        private void HandleClick()
        {
            int pointed = Pointed();
            if (pointed >= 0) Discard(pointed);
        }

        private void Discard(int slot)
        {
            if (scanner.Discard(slot))
            {
                if (hands != null && slot < energies.Count) hands.ThrowEnergy(energies[slot]);
            }
            else if (Model.IsSlotUnlocked(slot)) scanner.ShowMessage("Slot " + (slot + 1) + " is empty");
        }

        /// <summary>The slot of the energy under the cursor, -1 if there is none.</summary>
        private int Pointed()
        {
            Mouse mouse = Mouse.current;
            if (!IsOpen || openFor < FirstEnergy || mouse == null) return -1;

            Vector2 cursor = mouse.position.ReadValue();
            int nearest = -1;
            float distance = ReachOnScreen * Screen.height;
            for (int i = 0; i < energies.Count; i++)
            {
                if (!Model.GetSlot(i).HasValue) continue;
                Vector2 place = OnScreen(i);
                float d = Vector2.Distance(cursor, new Vector2(place.x * Screen.width, place.y * Screen.height));
                if (d >= distance) continue;
                distance = d;
                nearest = i;
            }
            return nearest;
        }

        private Vector2 OnScreen(int slot) => hands != null
            ? hands.EnergyOnScreen(energies[slot])
            : new Vector2(0.5f + (slot - (energies.Count - 1) * 0.5f) * 0.06f, 0.35f);
    }
}
