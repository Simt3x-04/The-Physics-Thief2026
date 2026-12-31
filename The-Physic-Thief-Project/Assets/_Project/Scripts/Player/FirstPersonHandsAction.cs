using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using PhysicsThief.Abilities;
using PhysicsThief.Properties;
using PhysicsThief.Items;

namespace PhysicsThief.Player
{
    /// <summary>
    /// First-person hand animation for copy / paste, and for eating an apple.
    /// Uses a pair of "first-person arms" attached to the camera (FP_Viewmodel, built by Tools/Hands/Build First-Person Viewmodel),
    /// rendered by a separate overlay camera, so they never clip into the body or the scene and never change the player's view direction.
    /// Copy : the right hand lifts the open bag, the left hand calls the attribute -> a trail of light in its color leaves the object and is sucked into
    ///        the bag (StolenLight), which jolts -> closes and lowers it.
    /// Paste: the same the other way around: one light for each attribute, all together, from the open bag into the object.
    /// Aim  : while a Velocity is being aimed the left hand is open toward the object, holding a ball of energy; on release the ball shoots into the object.
    ///        The attributes act when the light gets there (PlayerScanner.PasteVisual).
    /// Copying or pasting again while the bag is still out adds more lights: the bag stays open for them.
    /// Discard: both hands hold the open briefcase in front of the view, with its energies inside, until it is closed (BriefcaseDiscard).
    /// Eat  : the left hand lifts the apple in front of the view and brings it to the mouth, one bite at a time, until only the core is left.
    /// Plays when the PlayerScanner really copies or pastes, or when PlayerController really eats an apple. It is purely visual: the player keeps moving, jumping and
    /// looking around while the hands work.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class FirstPersonHandsAction : MonoBehaviour
    {
        public enum ActionType { Copy, Paste, Eat, Aim, Discard }

        [Header("References")]
        public PlayerController player;
        [Tooltip("First-person arms attached under the camera (FP_Viewmodel).")]
        public Transform viewmodel;
        [Tooltip("The real bag on the character body, hidden during the action.")]
        public Transform worldBag;

        [Header("Trigger")]
        [Tooltip("The animation follows this scanner. Found under the player if left empty.")]
        public PlayerScanner scanner;

        [Header("Poses (relative to the camera: x right, y up, z forward, meters)")]
        public Vector3 rightHandHold = new Vector3(0.18f, 0.03f, 0.28f);
        public Vector3 leftHandReady = new Vector3(-0.17f, -0.06f, 0.28f);
        public Vector3 leftHandReach = new Vector3(-0.09f, 0.03f, 0.36f);
        [Tooltip("How far the bag opening is below the handle (meters).")]
        public float mouthBelowHand = 0.05f;
        [Tooltip("How far to the left of the bag the left hand goes in (meters), so the left arm does not cross in front of the bag.")]
        public float mouthLeftOffset = 0.0f;
        [Tooltip("How far toward the open side of the bag the left hand goes in (meters).")]
        public float mouthTowardOpening = 0.04f;
        [Tooltip("How much further down the left hand dips into the opening.")]
        public float mouthDip = 0.02f;
        public Vector3 rightElbowHint = new Vector3(1.0f, -0.4f, 0.0f);
        public Vector3 leftElbowHint = new Vector3(-1.0f, -0.9f, 0.0f);

        [Header("Palm direction (camera space)")]
        [Tooltip("Right palm: facing inward (left) and slightly toward the camera.")]
        public Vector3 rightPalmDir = new Vector3(-1f, -0.1f, -0.4f);
        [Tooltip("Left palm: facing inward (right) and slightly toward the camera.")]
        public Vector3 leftPalmDir = new Vector3(1f, -0.2f, -0.4f);

        [Header("Bag")]
        [Tooltip("Tilt of the bag opening toward the camera, so the open bag is easy to see.")]
        public float bagTiltTowardCamera = 15f;
        public float bagOpenAngle = 30f;
        [Tooltip("Rotation of the bag around the vertical axis. 90 = side toward the camera, open side toward the left hand.")]
        public float bagYaw = 90f;
        [Tooltip("How much the bag swings to the left (toward the body), to avoid clipping into the right forearm.")]
        public float bagSwingInward = 18f;
        [Tooltip("Where the handle sits in the palm: meters from the wrist along the fingers.")]
        public float gripAlongFingers = 0.07f;
        [Tooltip("Where the handle sits in the palm: meters toward the palm side.")]
        public float gripTowardPalm = 0.025f;

        [Header("Copy and paste")]
        [Tooltip("Seconds to lift the bag, to open or close it, and to put it away.")]
        public float raiseTime = 0.2f;
        public float openTime = 0.14f;
        public float lowerTime = 0.26f;
        [Tooltip("Copy: seconds before the light leaves the object. The bag is already on its way up.")]
        public float copyLightDelay = 0.06f;
        [Tooltip("Paste: seconds before the light leaves the bag, which has to be open. Shorter if it is open already.")]
        public float pasteLightDelay = 0.16f;
        public float pasteLightDelayIfOpen = 0.03f;
        [Tooltip("Seconds the bag stays open after the last light.")]
        public float holdOpen = 0.04f;
        [Tooltip("How hard the bag jolts when a light goes in or out. 0 = not at all.")]
        [Range(0f, 2f)] public float joltStrength = 1f;
        [Tooltip("Where the left hand goes while the light flies by, relative to the opening of the bag (camera space).")]
        public Vector3 handBesideBag = new Vector3(-0.24f, -0.07f, -0.02f);

        [Header("Aiming a Velocity (left hand)")]
        [Tooltip("Where the open hand is (camera space).")]
        public Vector3 aimHand = new Vector3(-0.17f, -0.075f, 0.32f);
        public Vector3 aimElbowHint = new Vector3(-0.8f, -1.1f, 0.05f);
        [Tooltip("Where the fingers point (camera space). The palm turns toward the object by itself.")]
        public Vector3 aimFingers = new Vector3(-0.28f, 0.9f, 0.3f);
        [Tooltip("Degrees the palm is turned to the right of the object, so that the hand does not hide the ball.")]
        public float aimPalmTurn = 24f;
        [Tooltip("Where the ball of energy is: meters from the wrist along the fingers, and in front of the palm.")]
        public float ballAlongFingers = 0.1f;
        public float ballFromPalm = 0.1f;
        [Tooltip("Moves the ball out from behind the hand, in meters.")]
        public float ballToTheRight = 0.055f;
        [Tooltip("Seconds for the ball to grow.")]
        public float ballGrowTime = 0.22f;
        [Tooltip("Seconds the hand stays up after the shot.")]
        public float aimHold = 0.16f;
        [Tooltip("How far the shot pushes the hand back. 0 = not at all.")]
        [Range(0f, 2f)] public float aimRecoil = 1f;

        [Header("Looking into the briefcase")]
        [Tooltip("Where the briefcase is held (camera space, middle of the half with the energies).")]
        public Vector3 lookBag = new Vector3(0f, -0.075f, 0.35f);
        [Tooltip("How much that half is raised toward the eyes, in degrees. 0 = seen from its side, 90 = seen from above.")]
        public float lookTilt = 46f;
        [Tooltip("How far the other half opens.")]
        public float lookOpenAngle = 98f;
        [Tooltip("Where the wrists are, from the middle of the briefcase (camera space). The right one; the left one is its mirror.")]
        public Vector3 lookWrist = new Vector3(0.161f, -0.092f, -0.07f);
        public Vector3 lookFingers = new Vector3(-0.05f, 0.6f, 0.8f);
        public Vector3 lookPalm = new Vector3(-0.9f, 0.3f, -0.1f);
        public Vector3 lookElbowHint = new Vector3(0.7f, -1.2f, 0.0f);
        [Range(0, 1)] public float lookGrip = 0.45f;
        [Tooltip("Distance between two energies, and how high they float over the briefcase.")]
        public float energySpacing = 0.043f;
        public float energyHeight = 0.05f;

        [Header("Timing")]
        [Range(0.5f, 2f)] public float speed = 1f;

        [Header("Eating an apple (left hand)")]
        [Tooltip("Where the hand shows the apple between two bites (camera space, center of the apple).")]
        public Vector3 appleShow = new Vector3(-0.03f, -0.045f, 0.34f);
        [Tooltip("Where the apple is during a bite: close to the mouth, just below the view.")]
        public Vector3 appleMouth = new Vector3(-0.01f, -0.095f, 0.19f);
        [Tooltip("Size of the apple in the hand. The one on the tree is bigger than Gino's hand.")]
        public float appleScale = 0.5f;
        [Tooltip("Palm direction while holding the apple: toward the face.")]
        public Vector3 applePalmDir = new Vector3(0.75f, 0.25f, -0.6f);
        public Vector3 appleElbowHint = new Vector3(-0.7f, -1.2f, 0.1f);
        [Tooltip("Where the apple sits in the hand: meters from the wrist along the fingers, and toward the palm side.")]
        public float appleAlongFingers = 0.085f;
        public float appleTowardPalm = 0.045f;
        [Range(0, 1)] public float appleGrip = 0.55f;
        [Tooltip("Seconds to lift the apple, for each bite, and to look at the core before the hand goes down.")]
        public float eatRaise = 0.35f;
        public float eatBite = 0.48f;
        public float eatEnd = 0.25f;
        [Tooltip("Seconds of green plus signs for each apple. 0 = none.")]
        public float healEffectTime = 2.2f;

        [Header("Fingers")]
        public float fingerCurlAngle = 45f;
        [Range(0, 1)] public float rightGrip = 0.6f;

        public bool IsPlaying => playing;
        public event System.Action<ActionType, int> OnActionFinished;

        Transform cam;
        Transform rArm, rFore, rHand, lArm, lFore, lHand, bag, bagFront;
        Renderer[] vmRenderers = new Renderer[0];
        Renderer[] worldBagRenderers = new Renderer[0];
        readonly Dictionary<Transform, Quaternion> rest = new Dictionary<Transform, Quaternion>();
        readonly List<(Transform bone, Vector3 axis, float scale)> lCurl = new List<(Transform, Vector3, float)>();
        readonly List<(Transform bone, Vector3 axis, float scale)> rCurl = new List<(Transform, Vector3, float)>();
        Vector3 bagUpInBag, bagFrontInBag, bagHandleInBag, bagMiddleInBag;
        Vector3 bagRestLocalPos; Quaternion bagRestLocalRot;
        Vector3 rPalmInHand, rFingersInHand, lPalmInHand, lFingersInHand;
        Quaternion bagFrontRest;
        Quaternion bagStraight;             // like bagFrontInBag and bagUpInBag, exactly square with the hinge
        float openSign = 1f;
        Renderer bagBackR, bagFrontR;
        bool initialized;

        bool playing, needsRestore;
        float t;
        ActionType type;
        int attribute, lastCopiedAttribute;

        // Middle of each bite, in apple space (-z looks at the camera). After these, the last bite leaves the core.
        static readonly Vector3[] BiteDirections =
        {
            new Vector3(0.35f, 0.25f, -1f), new Vector3(-0.75f, 0.1f, -0.8f), new Vector3(0.15f, -0.5f, -1f)
        };
        BittenApple heldApple;
        HealPlusEffect healEffect;
        Transform appleSource;
        int applesWaiting;   // eaten while the hand was still busy with the previous one

        // Copy, paste and aim. Every value moves toward where it should be, so another action can come at any moment.
        StolenLight stolenLight;
        Vector3 ballPosition;
        float raised, leftRaised;           // 0 = below the screen, 1 = up: the right hand with the bag, the left hand
        float opened;                       // the bag
        float beside;                       // left hand: 0 = out toward the object, 1 = back beside the bag
        float aimPose;                      // left hand: 1 = open, with the palm toward the object
        float ball;                         // size of the ball of energy
        float closeAt, lowerAt;             // seconds of 't': the bag closes, the hands go down
        float handMovesAt, joltAt;          // the left hand goes with the light; the bag jolts because a light has left it
        bool aiming;                        // the button is still held
        bool looking;                       // the briefcase is held open to choose what to discard
        float look;                         // 0 = the bag hangs from the right hand, 1 = it is held open in front of the eyes
        IReadOnlyList<StolenLight.StoredEnergy> energies;
        Transform aimedObject;
        Spring jolt, recoil;

        /// <summary>An offset that comes back to zero in a couple of swings.</summary>
        struct Spring
        {
            public float value, speed;

            public void Step(float dt)
            {
                // In small steps, so that a slow frame cannot blow it up
                for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.005f)
                {
                    float step = Mathf.Min(left, 0.005f);
                    speed += (-600f * value - 22f * speed) * step;
                    value += speed * step;
                }
            }
        }

        PlayerScanner subscribedScanner;
        PlayerController subscribedPlayer;
        bool started;

        // Subscribed from Start, not Awake: PlayerController.Start moves the camera (which holds the scanner) under the player.
        void Start()
        {
            started = true;
            Init();
            Subscribe();

            // Prepared now, so the first apple does not cause a small freeze
            AppleItem anyApple = FindFirstObjectByType<AppleItem>();
            if (initialized && anyApple != null)
            {
                appleSource = anyApple.Visual;
                if (PrepareApple()) heldApple.SetVisible(false);
            }
        }

        void OnEnable()
        {
            if (started) Subscribe();
        }

        void Subscribe()
        {
            if (!subscribedPlayer && player)
            {
                subscribedPlayer = player;
                subscribedPlayer.OnAppleEaten += HandleAppleEaten;
            }
            if (subscribedScanner) return;
            if (!scanner) scanner = GetComponentInChildren<PlayerScanner>(true);
            if (!scanner)
            {
                Debug.LogWarning("[FirstPersonHandsAction] No PlayerScanner found: the hands will not animate.", this);
                return;
            }
            subscribedScanner = scanner;
            subscribedScanner.OnPropertyCopied += HandleCopied;
            subscribedScanner.OnAimUpdated += HandleAimUpdated;
            subscribedScanner.OnAimEnded += HandleAimEnded;
            subscribedScanner.PasteVisual = ShowPaste;
        }

        void Unsubscribe()
        {
            if (subscribedPlayer) subscribedPlayer.OnAppleEaten -= HandleAppleEaten;
            subscribedPlayer = null;
            if (!subscribedScanner) return;
            subscribedScanner.OnPropertyCopied -= HandleCopied;
            subscribedScanner.OnAimUpdated -= HandleAimUpdated;
            subscribedScanner.OnAimEnded -= HandleAimEnded;
            subscribedScanner.PasteVisual = null;
            subscribedScanner = null;
        }

        void HandleCopied(AttributeType attributeType)
        {
            if (!Begin(ActionType.Copy, (int)attributeType)) return;
            stolenLight.Take(scanner.CurrentTarget, ViewRay, UI.AttributePalette.Get(attributeType), copyLightDelay);
            KeepBagOpen(copyLightDelay + StolenLight.Duration);
            handMovesAt = t + copyLightDelay + StolenLight.Travel * 0.55f;
        }

        /// <summary>
        /// A paste starts: one light for each property, all together. Returns the seconds until they reach the object
        /// (0 if there is nothing to show: the properties act at once).
        /// </summary>
        float ShowPaste(PhysicalObject target, IReadOnlyList<PropertyValue> properties, bool launched)
        {
            // The shot of an aimed Velocity leaves from the hand, which is already up
            bool fromHand = launched && playing && type == ActionType.Aim;
            float delay = 0f;
            if (!fromHand)
            {
                bool alreadyOpen = playing && IsBagAction && opened > 0.6f;
                if (!Begin(ActionType.Paste, properties.Count > 0 ? (int)properties[0].type : -1)) return 0f;
                delay = alreadyOpen ? pasteLightDelayIfOpen : pasteLightDelay;
            }

            Combo combo = Combos.Find(properties, target);
            if (combo != Combo.None) return ShowFusion(combo, target, properties, delay, fromHand);

            for (int i = 0; i < properties.Count; i++)
                stolenLight.Give(target, ViewRay, UI.AttributePalette.Get(properties[i].type), delay, fromHand, i, properties.Count);

            if (fromHand)
            {
                aiming = false;
                lowerAt = t + StolenLight.ShotDuration - StolenLight.ShotTravel + aimHold;
                recoil.speed -= 1.5f * aimRecoil;
                return StolenLight.ShotTravel / speed;
            }
            KeepBagOpen(delay + StolenLight.Duration - StolenLight.Travel);
            handMovesAt = joltAt = t + delay;
            return (delay + StolenLight.Travel) / speed;
        }

        // Colors of the rays of the combos: the edge and the heart. A cold temperature is light blue here, not red.
        static readonly Color DarkEdge = new Color(0.55f, 0.2f, 1f);
        static readonly Color ColdLight = new Color(0.25f, 0.72f, 1f);
        static readonly Color IceEdge = new Color(0.3f, 0.78f, 1f);
        static readonly Color IceHeart = new Color(0.94f, 0.99f, 1f);
        static readonly Color CannonEdge = new Color(0.12f, 1f, 0.32f);
        static readonly Color CannonHeart = new Color(0.85f, 1f, 0.87f);
        static readonly Color FireEdge = new Color(1f, 0.36f, 0.06f);
        static readonly Color FireHeart = new Color(1f, 0.88f, 0.45f);

        /// <summary>The two properties of a combo dance in the air and become one ray. The others arrive with it.</summary>
        float ShowFusion(Combo combo, PhysicalObject target, IReadOnlyList<PropertyValue> properties, float delay, bool fromHand)
        {
            if (combo == Combo.Shatter)
                stolenLight.Fuse(target, ViewRay, ColdLight, UI.AttributePalette.Get(AttributeType.Hardness), IceEdge, IceHeart, delay, fromHand);
            else if (combo == Combo.Cannon)
                stolenLight.Fuse(target, ViewRay, ColdLight, UI.AttributePalette.Get(AttributeType.Magnetism), CannonEdge, CannonHeart, delay, fromHand);
            else if (combo == Combo.Balloon)
                stolenLight.Fuse(target, ViewRay, UI.AttributePalette.Get(AttributeType.Temperature), UI.AttributePalette.Get(AttributeType.Mass), FireEdge, FireHeart, delay, fromHand);
            else
                stolenLight.Fuse(target, ViewRay, UI.AttributePalette.Get(AttributeType.Mass), UI.AttributePalette.Get(AttributeType.Magnetism), combo == Combo.BurningHole ? FireEdge : DarkEdge, Color.black, delay, fromHand);
            float wait = StolenLight.FuseTravel - (fromHand ? StolenLight.ShotTravel : StolenLight.Travel);
            int others = properties.Count - 2, index = 0;
            foreach (PropertyValue property in properties)
                if (!Combos.Uses(combo, property.type) || combo == Combo.BurningHole && property.type == AttributeType.Temperature)
                    stolenLight.Give(target, ViewRay, UI.AttributePalette.Get(property.type), delay + wait, fromHand, index++, others);

            float leaves = delay + StolenLight.FuseTravel;
            if (fromHand)
            {
                aiming = false;
                lowerAt = t + leaves;
                recoil.speed -= 1.5f * aimRecoil;
            }
            else
            {
                KeepBagOpen(leaves);
                handMovesAt = joltAt = t + delay;
            }
            return leaves / speed;
        }

        /// <summary>The bag closes when this many seconds have passed, unless it already had to stay open for longer.</summary>
        void KeepBagOpen(float seconds)
        {
            closeAt = Mathf.Max(closeAt, t + seconds + holdOpen);
            lowerAt = closeAt + openTime * 0.7f;
        }

        // Called every frame while a Velocity is being aimed
        void HandleAimUpdated(Vector3 objectPosition, Vector3 aimPoint)
        {
            if (aiming || scanner.AimTarget == null || !Begin(ActionType.Aim)) return;
            aiming = true;
            aimedObject = scanner.AimTarget.transform;

            // The Velocity is the ball; what will be pasted together with it turns around it
            var ballColors = new List<Color> { UI.AttributePalette.Get(AttributeType.Velocity) };
            foreach (AttributeType other in scanner.SelectedAttributes())
                if (other != AttributeType.Velocity) ballColors.Add(UI.AttributePalette.Get(other));
            stolenLight.SetBallColors(ballColors);
        }

        // Also when nothing is launched, e.g. the object is gone: the hand just goes down. A launch calls ShowPaste right after this.
        void HandleAimEnded()
        {
            aiming = false;
            if (type == ActionType.Aim) lowerAt = t;
        }

        Ray ViewRay => new Ray(cam.position, cam.forward);
        bool IsBagAction => type == ActionType.Copy || type == ActionType.Paste || type == ActionType.Discard;

        /// <summary>The hands hold the briefcase open in front of the view until CloseBriefcase. The energies are drawn inside it.</summary>
        public bool OpenBriefcase(IReadOnlyList<StolenLight.StoredEnergy> inside)
        {
            if (!Begin(ActionType.Discard)) return false;
            if (raised <= 0f) look = 1f;
            energies = inside;
            looking = true;
            closeAt = lowerAt = float.MaxValue;
            return true;
        }

        public void CloseBriefcase()
        {
            if (!looking) return;
            looking = false;
            if (type != ActionType.Discard) return;
            closeAt = t;
            lowerAt = t + openTime * 0.6f;
        }

        /// <summary>Where the energy is on the screen, from (0, 0) = bottom left to (1, 1) = top right.</summary>
        public Vector2 EnergyOnScreen(StolenLight.StoredEnergy energy) =>
            stolenLight ? stolenLight.OnScreen(energy.position) : new Vector2(0.5f, 0.35f);

        /// <summary>The energy flies out of the briefcase.</summary>
        public void ThrowEnergy(StolenLight.StoredEnergy energy)
        {
            if (!stolenLight || !playing) return;
            stolenLight.Throw(energy.position, energy.color);
            jolt.speed -= 0.3f * joltStrength;
        }

        void HandleAppleEaten(AppleItem apple)
        {
            if (!initialized) return;
            appleSource = apple.Visual;
            ShowHealing();
            if (playing && type == ActionType.Eat) applesWaiting++;
            else Play(ActionType.Eat);
        }

        void Init()
        {
            if (initialized) return;
            if (!player) player = GetComponent<PlayerController>();
            if (!viewmodel)
            {
                Debug.LogError("[FirstPersonHandsAction] No viewmodel assigned: run Tools/Hands/Build First-Person Viewmodel first.", this);
                enabled = false; return;
            }
            cam = viewmodel.parent;
            var all = viewmodel.GetComponentsInChildren<Transform>(true);
            Transform F(string n) => all.FirstOrDefault(x => x.name == "mixamorig:" + n);
            rArm = F("RightArm"); rFore = F("RightForeArm"); rHand = F("RightHand");
            lArm = F("LeftArm"); lFore = F("LeftForeArm"); lHand = F("LeftHand");
            bag = all.FirstOrDefault(x => x.name == "Bag_Split");
            bagFront = all.FirstOrDefault(x => x.name == "Bag_Front");
            vmRenderers = viewmodel.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
            if (worldBag) worldBagRenderers = worldBag.GetComponentsInChildren<Renderer>(true);

            foreach (var b in new[] { rArm, rFore, rHand, lArm, lFore, lHand }) rest[b] = b.localRotation;
            (lPalmInHand, lFingersInHand) = SetupFingers(all, "Left", lCurl, lHand);
            (rPalmInHand, rFingersInHand) = SetupFingers(all, "Right", rCurl, rHand);
            foreach (var c in lCurl.Concat(rCurl)) rest[c.bone] = c.bone.localRotation;

            if (bag && bagFront)
            {
                bagFrontRest = bagFront.localRotation;
                var backR = bag.GetComponent<Renderer>();
                var frontR = bagFront.GetComponent<Renderer>();
                bagBackR = backR; bagFrontR = frontR;
                Bounds b2 = backR.bounds; b2.Encapsulate(frontR.bounds);
                Vector3 upW = (b2.center - bagFront.position).normalized;
                Vector3 frontW = Vector3.ProjectOnPlane(frontR.bounds.center - backR.bounds.center, upW).normalized;
                bagUpInBag = Quaternion.Inverse(bag.rotation) * upW;
                bagFrontInBag = Quaternion.Inverse(bag.rotation) * frontW;
                Vector3 hinge = Quaternion.Inverse(bag.rotation) * (bagFront.rotation * Vector3.right);
                bagStraight = Quaternion.LookRotation(Vector3.ProjectOnPlane(bagFrontInBag, hinge), Vector3.ProjectOnPlane(bagUpInBag, hinge));
                // Highest point of the handle (along the bag's "up"), used as the point held in the palm
                var mb = bag.GetComponent<MeshFilter>().sharedMesh.bounds;   // the bag's local bounds (no readable mesh needed at runtime)
                Vector3 u = bagUpInBag;
                float ext = Mathf.Abs(u.x) * mb.extents.x + Mathf.Abs(u.y) * mb.extents.y + Mathf.Abs(u.z) * mb.extents.z;
                bagHandleInBag = mb.center + u * (ext * 0.95f);
                bagMiddleInBag = mb.center - u * (ext * 0.2f);     // of the half itself, without the handle
                bagRestLocalPos = bag.localPosition; bagRestLocalRot = bag.localRotation;
                float d0 = Vector3.Distance(frontR.bounds.center, backR.bounds.center);
                bagFront.localRotation = bagFrontRest * Quaternion.Euler(20f, 0, 0);
                float d1 = Vector3.Distance(frontR.bounds.center, backR.bounds.center);
                bagFront.localRotation = bagFrontRest;
                openSign = d1 >= d0 ? 1f : -1f;
            }
            SetViewmodelVisible(false);
            initialized = true;
        }

        (Vector3 palm, Vector3 fingers) SetupFingers(Transform[] all, string side, List<(Transform, Vector3, float)> list, Transform hand)
        {
            Transform F(string n) => all.FirstOrDefault(x => x.name == "mixamorig:" + side + n);
            var i1 = F("HandIndex1"); var i4 = F("HandIndex4"); var r1 = F("HandRing1");
            if (!i1 || !i4 || !r1) return (Vector3.up, Vector3.forward);
            Vector3 across = (r1.position - i1.position).normalized;
            Vector3 fingerDir = (i4.position - i1.position).normalized;
            Vector3 palm = Vector3.Cross(across, fingerDir).normalized;
            // With the arms hanging naturally, the palms face the body's center line
            Vector3 toBody = Vector3.ProjectOnPlane(viewmodel.position - i1.position, viewmodel.up);
            if (Vector3.Dot(palm, toBody) < 0) palm = -palm;
            foreach (var f in new[] { "Index", "Ring" })
                for (int k = 1; k <= 3; k++)
                {
                    var b = F("Hand" + f + k);
                    if (!b) continue;
                    var child = F("Hand" + f + (k + 1));
                    Vector3 dir = child ? (child.position - b.position).normalized : fingerDir;
                    Vector3 axisW = Vector3.Cross(dir, palm).normalized;
                    list.Add((b, Quaternion.Inverse(b.rotation) * axisW, k == 1 ? 0.8f : 1f));
                }
            Vector3 knuckles = ((i1.position + r1.position) * 0.5f - hand.position).normalized;
            return (Quaternion.Inverse(hand.rotation) * palm, Quaternion.Inverse(hand.rotation) * knuckles);
        }

        void SetViewmodelVisible(bool v)
        {
            // While eating or aiming, the bag stays where it is: in the right hand of the body
            bool withBag = v && type != ActionType.Eat && (IsBagAction || raised > 0f);
            foreach (var r in vmRenderers) if (r) r.enabled = r == bagBackR || r == bagFrontR ? withBag : v;
            foreach (var r in worldBagRenderers) if (r) r.enabled = !withBag;
            if (heldApple != null) heldApple.SetVisible(v && type == ActionType.Eat);
        }

        // ------------------------------------------------------------ Trigger
        /// <summary>Eating. Copy, paste and aim start from what the scanner does.</summary>
        public bool Play(ActionType action, int attributeIndex = -1)
        {
            if (action != ActionType.Eat) return Begin(action, attributeIndex);
            if (!initialized) Init();
            if (playing || !enabled || !PrepareApple()) return false;
            applesWaiting = 0;
            type = action;
            t = 0; playing = true; needsRestore = true;
            SetViewmodelVisible(true);
            return true;
        }

        /// <summary>
        /// Copy, paste or aim. They do not wait for the apple nor for each other: if the hands are already busy they go on
        /// from where they are.
        /// </summary>
        bool Begin(ActionType action, int attributeIndex = -1)
        {
            if (!initialized) Init();
            if (!initialized || !enabled) return false;
            if (!stolenLight) stolenLight = StolenLight.Create(cam, HandsLayer);

            if (!playing || type == ActionType.Eat)
            {
                applesWaiting = 0;
                t = raised = leftRaised = opened = ball = look = closeAt = lowerAt = 0f;
                beside = action == ActionType.Paste ? 1f : 0f;
                aimPose = action == ActionType.Aim ? 1f : 0f;
                jolt = recoil = default;
                playing = true; needsRestore = true;
            }
            handMovesAt = joltAt = float.MaxValue;
            if (action != ActionType.Aim) aiming = false;
            if (type == ActionType.Discard && action != type)
            {
                looking = false;
                closeAt = lowerAt = 0f;
            }
            type = action;
            attribute = attributeIndex >= 0 ? attributeIndex : lastCopiedAttribute;
            if (action == ActionType.Copy) lastCopiedAttribute = attribute;
            SetViewmodelVisible(true);
            return true;
        }

        void LateUpdate() => Step(Time.deltaTime);

        void Step(float dt)
        {
            if (!playing && !needsRestore) return;
            foreach (var kv in rest) kv.Key.localRotation = kv.Value;
            if (bag) { bag.localPosition = bagRestLocalPos; bag.localRotation = bagRestLocalRot; }

            if (!playing)
            {
                if (bagFront) bagFront.localRotation = bagFrontRest;
                SetViewmodelVisible(false);
                needsRestore = false;
                return;
            }

            if (type == ActionType.Eat)
            {
                StepEat(dt);
                return;
            }

            StepValues(dt * speed);

            // ---- Right hand: holds the bag ----
            float w = Smooth(raised);
            Vector3 sway = new Vector3(Mathf.Sin(t * 5f) * 0.003f, jolt.value, -0.6f * jolt.value);
            float into = Smooth(look);
            Vector3 lookPlace = lookBag + new Vector3(Mathf.Sin(t * 1.7f) * 0.0015f, Mathf.Sin(t * 2.3f) * 0.002f + 0.5f * jolt.value, 0f);
            Vector3 rTarget = cam.TransformPoint(Vector3.Lerp(rightHandHold + sway, lookPlace + lookWrist, into));
            SolveArm(rArm, rFore, rHand, rTarget, cam.TransformPoint(Vector3.Lerp(rightElbowHint, lookElbowHint, into)), null, w);
            OrientHand(rHand, Vector3.Slerp((rHand.position - rFore.position).normalized, cam.rotation * lookFingers.normalized, into),
                rPalmInHand, rFingersInHand, cam.rotation * Vector3.Slerp(rightPalmDir.normalized, lookPalm.normalized, into), w);
            Curl(rCurl, Mathf.Lerp(rightGrip, lookGrip, into) * w, fingerCurlAngle);

            // Bag: hangs naturally (slightly tilted toward the camera), with the handle kept in the right hand
            // Order: first rotate around the vertical axis by bagYaw, then tilt toward the camera, then swing inward
            Quaternion orient = Quaternion.AngleAxis(-bagSwingInward + jolt.value * 260f, Vector3.forward)
                              * Quaternion.AngleAxis(-bagTiltTowardCamera, Vector3.right)
                              * Quaternion.AngleAxis(-bagYaw, Vector3.up);
            Vector3 upW = cam.rotation * (orient * Vector3.up);
            Vector3 frontW = cam.rotation * (orient * Vector3.forward);
            Quaternion inBag = Quaternion.LookRotation(bagFrontInBag, bagUpInBag);
            if (into > 0f)
            {
                // Lying open in front of the eyes: the handle toward Gino, the inside up
                Quaternion hanging = Quaternion.LookRotation(frontW, upW);
                Quaternion lying = cam.rotation * Quaternion.AngleAxis(-lookTilt, Vector3.right) * Quaternion.LookRotation(Vector3.up, Vector3.back);
                Quaternion held = Quaternion.Slerp(hanging, lying, into);
                frontW = held * Vector3.forward;
                upW = held * Vector3.up;
                inBag = Quaternion.Slerp(inBag, bagStraight, into);
            }
            if (bag)
            {
                Quaternion want = Quaternion.LookRotation(frontW, upW) * Quaternion.Inverse(inBag);
                bag.rotation = Quaternion.Slerp(bag.rotation, want, w);
                Vector3 grip = rHand.position
                    + rHand.rotation * rFingersInHand * gripAlongFingers
                    + rHand.rotation * rPalmInHand * gripTowardPalm;
                Vector3 toHand = Vector3.Lerp(rHand.position, grip, w) - bag.TransformPoint(bagHandleInBag);
                // Held with both hands it does not hang from the handle: it comes up from below by itself
                Vector3 toView = cam.TransformPoint(lookPlace + Vector3.down * (0.4f * (1f - w))) - bag.TransformPoint(bagMiddleInBag);
                bag.position += Vector3.Lerp(toHand, toView, into);
            }

            // ---- Opening and closing the bag ----
            float open = Smooth(opened);
            float openAngle = Mathf.Lerp(bagOpenAngle, lookOpenAngle, into) * open - jolt.value * 300f * open;   // the light pushes it a little wider
            if (bagFront) bagFront.localRotation = bagFrontRest * Quaternion.Euler(openSign * openAngle, 0, 0);

            // ---- Left hand ----
            Vector3 mouth;
            if (bagBackR && bagFrontR)
            {
                Bounds bb = bagBackR.bounds; bb.Encapsulate(bagFrontR.bounds);
                float ext = Mathf.Abs(upW.x) * bb.extents.x + Mathf.Abs(upW.y) * bb.extents.y + Mathf.Abs(upW.z) * bb.extents.z;
                // Bag opening: upper part of the bag, toward the open side (the gap when the bag is open)
                Vector3 top = bb.center + upW * (ext * 0.35f) + frontW * mouthTowardOpening;
                mouth = cam.InverseTransformPoint(top) + Vector3.left * mouthLeftOffset;
            }
            else
                mouth = cam.InverseTransformPoint(rHand.position) + cam.InverseTransformDirection(-upW) * mouthBelowHand;
            Vector3 mouthIn = mouth + cam.InverseTransformDirection(-upW) * mouthDip;
            if (into > 0f) mouthIn = Vector3.Lerp(mouthIn, lookPlace + cam.InverseTransformDirection(frontW) * energyHeight, into);

            // With the bag: open toward the object, or back beside the bag. It goes one way or the other together with the light.
            Vector3 lLocal = Vector3.Lerp(leftHandReady, leftHandReach, Smooth(Ramp(leftRaised, 0.3f, 1f)));
            lLocal = Vector3.Lerp(lLocal, mouth + handBesideBag, Smooth(beside));
            lLocal += new Vector3(0f, Mathf.Sin(beside * Mathf.PI) * 0.03f, 0f);

            // Aiming: palm toward the object, trembling a little with the energy it holds; the shot pushes it back
            float aim = Smooth(aimPose);
            Vector3 tremble = new Vector3(Mathf.Sin(t * 47f), Mathf.Sin(t * 59f), 0f) * (0.0012f * ball);
            Vector3 lAim = aimHand + tremble + new Vector3(-0.2f, -0.35f, 1f) * recoil.value;
            Vector3 aimPalm = Vector3.forward;
            if (aimedObject && stolenLight)
            {
                Vector3 toObject = (stolenLight.InHandsView(aimedObject.position) - lAim).normalized;
                aimPalm = Vector3.Slerp(Vector3.forward, toObject, 0.7f);
            }
            aimPalm = Quaternion.AngleAxis(aimPalmTurn, Vector3.up) * aimPalm;

            float l = Smooth(leftRaised);
            // Looking into the briefcase: the mirror of the right hand, on the other side of it
            Vector3 lTarget = Vector3.Lerp(Vector3.Lerp(lLocal, lAim, aim), lookPlace + Mirror(lookWrist), into);
            Vector3 lElbow = Vector3.Lerp(Vector3.Lerp(leftElbowHint, aimElbowHint, aim), Mirror(lookElbowHint), into);
            SolveArm(lArm, lFore, lHand, cam.TransformPoint(lTarget), cam.TransformPoint(lElbow), null, l);
            Vector3 alongArm = (lHand.position - lFore.position).normalized;
            Vector3 fingers = Vector3.Slerp(alongArm, cam.rotation * aimFingers.normalized, aim);
            Vector3 palm = Vector3.Slerp(cam.rotation * leftPalmDir.normalized, cam.rotation * aimPalm, aim);
            fingers = Vector3.Slerp(fingers, cam.rotation * Mirror(lookFingers).normalized, into);
            palm = Vector3.Slerp(palm, cam.rotation * Mirror(lookPalm).normalized, into);
            OrientHand(lHand, fingers, lPalmInHand, lFingersInHand, palm, l);
            Curl(lCurl, Mathf.Lerp(Mathf.Lerp(0.1f + 0.65f * Smooth(beside), 0.12f, aim), lookGrip, into) * l, fingerCurlAngle);

            // ---- Light ----
            ballPosition = lHand.position + lHand.rotation * lFingersInHand * ballAlongFingers + lHand.rotation * lPalmInHand * ballFromPalm
                         + cam.right * ballToTheRight;
            if (stolenLight)
            {
                stolenLight.SetBallSize(Smooth(ball));
                PlaceEnergies(lookPlace, cam.InverseTransformDirection(frontW), cam.InverseTransformDirection(upW));
                stolenLight.SetStored(type == ActionType.Discard ? energies : null);
                // It goes in and out between the two halves of the bag, just inside the opening
                int arrived = stolenLight.Step(dt * speed, cam.TransformPoint(mouthIn), ballPosition);
                if (arrived > 0) jolt.speed -= 0.55f * joltStrength;
            }

            bool done = !aiming && t >= lowerAt && raised <= 0f && leftRaised <= 0f && (!stolenLight || !stolenLight.IsBusy);
            if (!done) return;
            playing = false;
            if (stolenLight) stolenLight.Clear();
            OnActionFinished?.Invoke(type, attribute);
        }

        /// <summary>The energies float side by side over the briefcase, one place for each slot (camera space).</summary>
        void PlaceEnergies(Vector3 middle, Vector3 above, Vector3 handle)
        {
            if (energies == null) return;
            for (int i = 0; i < energies.Count; i++)
            {
                float side = i - (energies.Count - 1) * 0.5f;
                // High enough for the glow not to sink into the bottom; in a shallow arc, the outer ones a little nearer
                Vector3 place = middle + above * energyHeight + handle * (0.022f + 0.003f * side * side);
                place.x += side * energySpacing;
                energies[i].position = place;
            }
        }

        static Vector3 Mirror(Vector3 v) => new Vector3(-v.x, v.y, v.z);

        /// <summary>Moves every value toward where it should be at this moment.</summary>
        void StepValues(float dt)
        {
            t += dt;
            bool wasOut = raised > 0f;
            bool bagUp = IsBagAction && t < lowerAt;
            bool leftUp = bagUp || type == ActionType.Aim && (aiming || t < lowerAt);
            raised = Move(raised, bagUp, dt, bagUp ? raiseTime : lowerTime);
            leftRaised = Move(leftRaised, leftUp, dt, leftUp ? raiseTime : lowerTime);
            look = Move(look, type == ActionType.Discard, dt, 0.25f);
            opened = Move(opened, bagUp && t < closeAt && raised > (looking ? 0.7f : 0.35f), dt, looking ? openTime * 1.6f : openTime);
            aimPose = Move(aimPose, type == ActionType.Aim, dt, 0.18f);

            // Copy: out, then back with the light. Paste: beside the bag, then out with the light.
            bool withLight = t >= handMovesAt;
            beside = Move(beside, type == ActionType.Copy ? withLight : type == ActionType.Paste && !withLight, dt, 0.24f);

            // The ball grows in the hand; the shot empties it
            ball = Move(ball, aiming && leftRaised > 0.5f, dt, aiming ? ballGrowTime : StolenLight.ShotDuration - StolenLight.ShotTravel);

            if (t >= joltAt)
            {
                jolt.speed += 0.45f * joltStrength;
                joltAt = float.MaxValue;
            }
            jolt.Step(dt);
            recoil.Step(dt);

            // Aiming right after a copy or a paste: the bag is put away first, then it is back in the hand of the body
            if (!IsBagAction && wasOut && raised <= 0f) SetViewmodelVisible(true);
        }

        static float Move(float value, bool up, float dt, float seconds) =>
            Mathf.MoveTowards(value, up ? 1f : 0f, dt / Mathf.Max(0.01f, seconds));

        // ------------------------------------------------------------ Eating
        void ShowHealing()
        {
            if (healEffectTime <= 0f) return;
            if (!healEffect)
            {
                var go = new GameObject("HealPlusEffect") { layer = HandsLayer };
                go.transform.SetParent(cam, false);
                healEffect = go.AddComponent<HealPlusEffect>();
            }
            healEffect.Play(healEffectTime);
        }

        int HandsLayer => vmRenderers.Length > 0 ? vmRenderers[0].gameObject.layer : viewmodel.gameObject.layer;

        bool PrepareApple()
        {
            if (heldApple == null) heldApple = BittenApple.Create(appleSource, cam, HandsLayer);
            if (heldApple == null) return false;
            heldApple.Restore();
            return true;
        }

        void StepEat(float dt)
        {
            t += dt * speed * (applesWaiting > 0 ? 1.6f : 1f);
            int bites = BiteDirections.Length + 1;
            float bitesEnd = eatRaise + bites * eatBite;
            float T = bitesEnd + eatEnd + eatRaise;
            float w = Smooth(Ramp(t, 0f, eatRaise)) * (1f - Smooth(Ramp(t, T - eatRaise, T)));

            // Each bite: to the mouth (fast), a short tug while the piece comes off, back to where it can be seen
            float near = 0f, tug = 0f;
            if (t > eatRaise && t < bitesEnd)
            {
                float u = Mathf.Repeat((t - eatRaise) / eatBite, 1f);
                near = Smooth(Ramp(u, 0f, 0.36f)) * (1f - Smooth(Ramp(u, 0.5f, 0.88f)));
                tug = Mathf.Sin(Ramp(u, 0.36f, 0.62f) * Mathf.PI);
            }
            int done = Mathf.Clamp(Mathf.FloorToInt((t - eatRaise) / eatBite + 1f - 0.42f), 0, bites);
            while (heldApple.BiteCount < done)
            {
                if (heldApple.BiteCount < BiteDirections.Length) heldApple.Bite(BiteDirections[heldApple.BiteCount]);
                else heldApple.BiteToCore();
            }

            Vector3 apple = Vector3.Lerp(appleShow, appleMouth, near) + new Vector3(0f, -0.012f, 0.01f) * tug;
            Vector3 palmDir = cam.rotation * applePalmDir.normalized;
            // The wrist goes where the apple ends up in the right place. The hand turns with the forearm: two passes are enough.
            Vector3 wrist = cam.TransformPoint(apple) - palmDir * appleTowardPalm;
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (var b in new[] { lArm, lFore, lHand }) b.localRotation = rest[b];
                SolveArm(lArm, lFore, lHand, wrist, cam.TransformPoint(appleElbowHint), null, 1f);
                OrientHand(lHand, lFore, lPalmInHand, lFingersInHand, palmDir, 1f);
                wrist += cam.TransformPoint(apple) - AppleInHand();
            }
            foreach (var b in new[] { lArm, lFore, lHand }) b.localRotation = rest[b];
            SolveArm(lArm, lFore, lHand, wrist, cam.TransformPoint(appleElbowHint), null, w);
            OrientHand(lHand, lFore, lPalmInHand, lFingersInHand, palmDir, w);
            Curl(lCurl, appleGrip, fingerCurlAngle);

            Transform a = heldApple.Transform;
            a.position = AppleInHand();
            a.rotation = cam.rotation * Quaternion.Euler(-14f - 10f * near + 8f * tug, 0f, -8f + 6f * tug);
            a.localScale = Vector3.one * appleScale;

            if (t < T) return;
            playing = false;
            OnActionFinished?.Invoke(type, attribute);
            if (applesWaiting <= 0) return;
            int waiting = applesWaiting - 1;
            if (Play(ActionType.Eat)) applesWaiting = waiting;
        }

        Vector3 AppleInHand() => lHand.position
            + lHand.rotation * lFingersInHand * appleAlongFingers
            + lHand.rotation * lPalmInHand * appleTowardPalm;

        void OnDisable()
        {
            Unsubscribe();
            if (initialized) SetViewmodelVisible(false);
            playing = aiming = looking = false;
            applesWaiting = 0;
            if (stolenLight) stolenLight.Clear();
        }

        void OnDestroy()
        {
            if (stolenLight) Destroy(stolenLight.gameObject);
            if (heldApple != null) heldApple.Destroy();
        }

#if UNITY_EDITOR
        /// <summary>Poses the animation at second "time" without entering Play mode (for checking).</summary>
        public void EditorPreview(ActionType action, float time)
        {
            Init();
            foreach (var kv in rest) kv.Key.localRotation = kv.Value;
            // These actions have no fixed poses: this plays them from the start up to that moment (without the lights)
            playing = false;
            Begin(action);
            closeAt = StolenLight.Duration; lowerAt = closeAt + openTime * 0.7f; handMovesAt = 0.2f;
            if (action == ActionType.Discard) { look = 1f; looking = true; closeAt = lowerAt = float.MaxValue; }
            aiming = action == ActionType.Aim;
            if (aiming) stolenLight.SetBallColors(new List<Color> { UI.AttributePalette.Get(AttributeType.Velocity) });
            while (t < time) Step(1f / 60f);
            aiming = looking = false;
            playing = false; needsRestore = false;
        }
#endif

        // ------------------------------------------------------------ Helpers
        static float Ramp(float x, float a, float b) => Mathf.Clamp01((x - a) / (b - a));
        static float Smooth(float x) => x * x * (3f - 2f * x);

        static void Curl(List<(Transform bone, Vector3 axis, float scale)> list, float amount, float maxAngle)
        {
            foreach (var c in list)
                c.bone.localRotation = c.bone.localRotation * Quaternion.AngleAxis(amount * maxAngle * c.scale, c.axis);
        }

        /// <summary>Makes the fingers follow the forearm, with the palm facing palmWorld.</summary>
        static void OrientHand(Transform hand, Transform fore, Vector3 palmLocal, Vector3 fingersLocal, Vector3 palmWorld, float weight) =>
            OrientHand(hand, (hand.position - fore.position).normalized, palmLocal, fingersLocal, palmWorld, weight);

        /// <summary>Points the fingers along fingersWorld, with the palm facing palmWorld.</summary>
        static void OrientHand(Transform hand, Vector3 fingersWorld, Vector3 palmLocal, Vector3 fingersLocal, Vector3 palmWorld, float weight)
        {
            if (weight <= 0.0001f) return;
            Vector3 p = Vector3.ProjectOnPlane(palmWorld, fingersWorld);
            if (p.sqrMagnitude < 1e-6f) return;
            Vector3 pl = Vector3.ProjectOnPlane(palmLocal, fingersLocal);
            Quaternion want = Quaternion.LookRotation(fingersWorld, p.normalized) * Quaternion.Inverse(Quaternion.LookRotation(fingersLocal, pl.normalized));
            hand.rotation = Quaternion.Slerp(hand.rotation, want, weight);
        }

        /// <summary>Two-bone IK: A = upper arm, B = forearm, C = hand.</summary>
        static void SolveArm(Transform A, Transform B, Transform C, Vector3 target, Vector3 hint, Quaternion? handRot, float weight)
        {
            if (weight <= 0.0001f) return;
            Quaternion handRest = C.rotation;
            Vector3 goal = Vector3.Lerp(C.position, target, weight);
            float lab = Vector3.Distance(A.position, B.position);
            float lbc = Vector3.Distance(B.position, C.position);
            float lat = Mathf.Clamp(Vector3.Distance(A.position, goal), Mathf.Abs(lab - lbc) + 0.001f, lab + lbc - 0.001f);

            Vector3 ba = A.position - B.position, bc = C.position - B.position;
            Vector3 n = Vector3.Cross(ba, bc);
            if (n.sqrMagnitude < 1e-8f) n = Vector3.Cross(ba, hint - B.position);
            n.Normalize();
            float cur = Vector3.Angle(ba, bc);
            float want = Mathf.Acos(Mathf.Clamp((lab * lab + lbc * lbc - lat * lat) / (2 * lab * lbc), -1f, 1f)) * Mathf.Rad2Deg;
            B.rotation = Quaternion.AngleAxis(want - cur, n) * B.rotation;

            A.rotation = Quaternion.FromToRotation(C.position - A.position, goal - A.position) * A.rotation;

            Vector3 axis = (goal - A.position).normalized;
            Vector3 e = Vector3.ProjectOnPlane(B.position - A.position, axis);
            Vector3 h = Vector3.ProjectOnPlane(hint - A.position, axis);
            if (e.sqrMagnitude > 1e-6f && h.sqrMagnitude > 1e-6f)
                A.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(e, h, axis), axis) * A.rotation;

            if (handRot.HasValue) C.rotation = Quaternion.Slerp(handRest, handRot.Value, weight);
        }
    }
}
