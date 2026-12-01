using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ZS
{
    /// <summary>
    /// Equipping, shooting, reloading, aiming and melee for the player, plus the first-person view model.
    /// Every handling stat is scaled by WeaponMastery, so the character visibly gets better with each weapon.
    /// </summary>
    public class WeaponHandler : MonoBehaviour
    {
        public Camera cam;
        public Transform viewRoot;
        public WeaponDefinition fists;
        public Color sleeveColor = new Color(0.32f, 0.38f, 0.3f);
        public Color skinColor = new Color(0.94f, 0.76f, 0.6f);

        PlayerController pc;
        PlayerStats stats;
        Inventory inv;
        WeaponMastery mastery;

        public int EquippedSlot { get; private set; } = -1;
        /// <summary>Dev captures: aim down sights without the mouse.</summary>
        [System.NonSerialized] public bool DevForceAim;
        /// <summary>Tests: the viewmodel walks (walk clip and bob) as at this share of sprint speed, the player standing still.</summary>
        [System.NonSerialized] public float DevWalk;
        public ItemStack EquippedStack { get; private set; }
        public WeaponDefinition Current => EquippedStack != null && EquippedStack.Weapon ? EquippedStack.Weapon : fists;
        public bool IsReloading => reloading;
        public float ReloadProgress => !reloading ? 0f
            : !clearingJam && plan != null && plan.style == ReloadStyle.Shells
                ? Mathf.Clamp01((shellsDone + Mathf.Clamp01(shellTimer / Mathf.Max(0.01f, shellTime))) / Mathf.Max(1, shellsWanted))
                : Mathf.Clamp01(reloadTimer / Mathf.Max(0.01f, reloadDuration));
        /// <summary>Sounds of the current or last reload, in order (tests check each gun's sequence).</summary>
        public readonly List<string> ReloadLog = new List<string>();
        public bool IsJammed => jammed;
        public float AimT => aimT;
        public float CurrentSpread { get; private set; }
        public float LastHitTime { get; private set; } = -10f;
        public bool LastHitKill { get; private set; }
        public bool LastHitHead { get; private set; }

        // state
        WeaponModel model;
        RiggedViewModel rigged;     // the animated arms and gun, when the weapon has one (ART001, WPN003)
        /// <summary>The animated first-person rig in the hands, or null (procedural arms). Tests read its counters.</summary>
        public RiggedViewModel Rigged => rigged;
        MeleeViewModel meleeVm;
        /// <summary>The melee and fists arms' extras (inspect, hit-stop), when the weapon in hand has them.</summary>
        public MeleeViewModel MeleeArms => meleeVm;
        /// <summary>The rig plays the swing itself (both arms animated), so the whole-rig swing pose is off.</summary>
        bool RigSwings => rigged && rigged.punchRLength > 0f && rigged.punchLLength > 0f;
        Transform weaponPivot;
        ViewmodelLens lens;
        /// <summary>The viewmodel's own field of view (tests read its scale).</summary>
        public ViewmodelLens Lens => lens;
        float nextFireTime, reloadTimer, reloadDuration, aimT, spreadBloom, equipT, sprintT;
        bool reloading, clearingJam, jammed;
        // the reload in progress (ReloadPlans): the gun's steps, from empty or not, shell-by-shell state
        ReloadPlan plan;
        bool reloadEmpty;
        float reloadFull, reloadPrevT, shellTimer, shellTime, shellPose;
        int shellsWanted, shellsDone;
        float swingTimer = -1f, swingDuration;
        bool swingHitDone;
        int punchSide;
        float kickBack, kickPitch, kickVel, slideKick, pumpT = 1f;
        float kickBackVel, kickPitchVel;   // the viewmodel's kick is an under-damped spring (remaster WC2)
        ViewKick viewKick;                  // the camera's cosmetic kick and trauma (bullets fly from the unshaken pivot)
        /// <summary>Where shots and blows come from: the camera's pivot, which the view kick and the shake don't turn.</summary>
        Transform AimFrom => pc && pc.cameraPivot ? pc.cameraPivot : cam.transform;
        float rackAt = -1f;     // when the rig's pump moves after a shot (Time.time), -1: none due
        float cylinderTarget, cylinderAngle; // revolver: the cylinder turns one chamber per shot
        bool emptiesDropped;                 // revolver: this reload's empties have fallen out
        int revolverSpent;                   // revolver: rounds fired since it was loaded (cases to drop)
        float reloadDip;                     // 0..1: the gun lowered into the workspace for a rig's reload clip
        Vector2 sway;
        float wallPush;
        float tiredNotifyTime;

        // arms
        Transform armR, armL, handR, handL;

        void Awake()
        {
            pc = GetComponent<PlayerController>();
            stats = GetComponent<PlayerStats>();
            inv = GetComponent<Inventory>();
            mastery = GetComponent<WeaponMastery>();
            if (!viewRoot && cam) viewRoot = cam.transform;
            // the guns are drawn as if by their own 50-degree camera (rework 2, research VM1): the lens scales the
            // viewmodel across the view, last in the frame
            lens = ModelBuilder.Node(viewRoot, "ViewmodelLens", Vector3.zero).AddComponent<ViewmodelLens>();
            lens.cam = cam;
            weaponPivot = ModelBuilder.Node(lens.transform, "WeaponPivot", Vector3.zero).transform;
            viewKick = ViewKick.On(cam);
            BuildArms();
            if (inv) inv.Changed += OnInventoryChanged;
        }

        void Start() => Equip(-1);

        // ------------------------------------------------------------------ arms
        void BuildArms()
        {
            Transform MakeArm(string n, float side, out Transform hand)
            {
                var arm = ModelBuilder.Part(viewRoot, n, MeshFactory.Capsule, MaterialLibrary.Toon(sleeveColor, 0.6f), Vector3.zero, Vector3.zero, Vector3.one, false).transform;
                hand = BuildHand(n + "Hand", side).transform;
                return arm;
            }
            armR = MakeArm("ArmR", 1f, out handR);
            armL = MakeArm("ArmL", -1f, out handL);
        }

        public Color gloveColor = new Color(0.14f, 0.14f, 0.15f);

        /// <summary>
        /// First-person hand: jacket cuff, bare wrist, fingerless-glove palm, knuckles, two-segment fingers curled
        /// around a grip and a thumb. Local +Z points along the forearm towards the fingers. side = 1 right, -1 left.
        /// </summary>
        GameObject BuildHand(string name, float side)
        {
            var root = new GameObject(name);
            root.transform.SetParent(viewRoot, false);
            var t = root.transform;
            var glove = MaterialLibrary.Toon(gloveColor, 0.5f, 0.15f);
            var skin = MaterialLibrary.Toon(skinColor, 0.5f);
            var cuff = MaterialLibrary.Toon(sleeveColor * 1.12f, 0.5f);
            Mesh box = MeshFactory.RoundedBox(Vector3.one, 0.3f, 2);
            void P(string n, Mesh m, Material mat, Vector3 pos, Vector3 euler, Vector3 scale) => ModelBuilder.Part(t, n, m, mat, pos, euler, scale, false);

            P("Cuff", MeshFactory.Cylinder, cuff, new Vector3(0, 0, -0.105f), new Vector3(90, 0, 0), new Vector3(0.1f, 0.028f, 0.1f));
            P("Wrist", MeshFactory.Capsule, skin, new Vector3(0, 0, -0.07f), new Vector3(90, 0, 0), new Vector3(0.055f, 0.04f, 0.048f));
            P("Palm", box, glove, new Vector3(0, 0, -0.005f), Vector3.zero, new Vector3(0.088f, 0.034f, 0.095f));
            P("Knuckles", box, glove, new Vector3(0, 0.006f, 0.045f), Vector3.zero, new Vector3(0.09f, 0.032f, 0.024f));
            // fingers curl down and back around the grip; bare fingertips poke out of the gloves
            for (int i = 0; i < 4; i++)
            {
                float fx = (-0.031f + i * 0.0205f) * side;
                float len = i == 3 ? 0.032f : i == 0 ? 0.036f : 0.04f;
                Vector3 knuckle = new Vector3(fx, -0.002f, 0.05f);
                Vector3 d1 = new Vector3(0, -0.6f, 0.8f), d2 = new Vector3(0, -0.92f, -0.38f);
                Vector3 c1 = knuckle + d1 * len * 0.5f;
                Vector3 c2 = knuckle + d1 * len + d2 * len * 0.4f;
                P("Finger" + i, MeshFactory.Capsule, glove, c1, Quaternion.FromToRotation(Vector3.up, d1).eulerAngles, new Vector3(0.019f, len * 0.5f, 0.019f));
                P("Tip" + i, MeshFactory.Capsule, skin, c2, Quaternion.FromToRotation(Vector3.up, d2).eulerAngles, new Vector3(0.0175f, len * 0.4f, 0.0175f));
            }
            Vector3 thumbDir = new Vector3(0.45f * side, -0.35f, 0.82f).normalized;
            P("Thumb", MeshFactory.Capsule, glove, new Vector3(-0.044f * side, -0.012f, 0.012f), Quaternion.FromToRotation(Vector3.up, thumbDir).eulerAngles, new Vector3(0.021f, 0.026f, 0.021f));
            P("ThumbTip", MeshFactory.Capsule, skin, new Vector3(-0.034f * side, -0.022f, 0.045f), Quaternion.FromToRotation(Vector3.up, thumbDir).eulerAngles, new Vector3(0.019f, 0.016f, 0.019f));
            if (side < 0f)
            {
                // a cheap digital watch on the left wrist
                P("Watch", box, MaterialLibrary.Toon(new Color(0.1f, 0.1f, 0.1f), 0.4f, 0.4f), new Vector3(0, 0.024f, -0.075f), Vector3.zero, new Vector3(0.036f, 0.014f, 0.032f));
                P("WatchFace", box, MaterialLibrary.Toon(new Color(0.55f, 0.65f, 0.55f), 0f, 0.6f, 0.4f), new Vector3(0, 0.032f, -0.075f), Vector3.zero, new Vector3(0.024f, 0.004f, 0.02f));
            }
            return root;
        }

        void PlaceArm(Transform arm, Transform hand, Vector3 shoulderLocal, Vector3 handWorld, bool visible)
        {
            arm.gameObject.SetActive(visible);
            hand.gameObject.SetActive(visible);
            if (!visible) return;
            Vector3 shoulder = viewRoot.TransformPoint(shoulderLocal);
            Vector3 d = handWorld - shoulder;
            float len = d.magnitude;
            arm.position = shoulder + d * 0.5f;
            arm.rotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
            // sleeve stops at the cuff, just behind the hand
            arm.localScale = new Vector3(0.1f, Mathf.Max(0.05f, len * 0.5f - 0.04f), 0.1f);
            arm.position = shoulder + d * 0.5f - d.normalized * 0.05f;
            hand.position = handWorld;
            // hand points along the forearm, back of the hand up
            hand.rotation = Quaternion.LookRotation(d.normalized, viewRoot.up);
        }

        // ------------------------------------------------------------------ equipping
        public void Equip(int slot)
        {
            // player stream (rework 3, PLR005): the dead hold nothing and nothing is drawn into their hands; dying used
            // to call Equip(-1), which built the fists (DeathSequence hides the view; Respawn equips again)
            if (stats && stats.IsDead) { CancelActions(); EquippedSlot = -1; EquippedStack = null; return; }
            var s = slot >= 0 ? inv.Get(slot) : null;
            if (s != null && !s.IsWeapon) return;
            if (s != null && slot >= Inventory.HotbarSize) slot = BringToQuickSlot(slot);
            CancelActions();
            EquippedSlot = s != null ? slot : -1;
            EquippedStack = s;
            BuildModel();
            equipT = 0f;
            // the rig's draw over the time input stays locked (equipT reaches 0.85 after 0.3 s); a little longer reads better
            if (rigged) rigged.Draw(0.42f);
            if (s != null) AudioFX.Play2D("equip", 0.5f);
        }

        public void ToggleSlot(int slot)
        {
            if (slot == EquippedSlot) Equip(-1);
            else Equip(slot);
        }

        /// <summary>
        /// Weapons are held from the quick slots, as in PUBG: one equipped from the backpack moves to a free quick
        /// slot, or swaps places with the weapon in hand (or with quick slot 1). Keeps the number keys meaningful.
        /// </summary>
        int BringToQuickSlot(int slot)
        {
            int to = -1;
            for (int i = 0; i < Inventory.HotbarSize && i < inv.Capacity; i++) if (inv.Get(i) == null) { to = i; break; }
            if (to < 0) to = EquippedSlot >= 0 && EquippedSlot < Inventory.HotbarSize ? EquippedSlot : 0;
            inv.Swap(slot, to);
            return to;
        }

        void CancelActions()
        {
            reloading = false;
            shellPose = 0f;
            clearingJam = false;
            jammed = false;
            swingTimer = -1f;
            aimT = 0f;
            rackAt = -1f;
        }

        public void RefreshModel() => BuildModel();

        bool viewHidden;
        /// <summary>Hides the first-person arms and weapon (while driving).</summary>
        public void SetViewVisible(bool visible)
        {
            viewHidden = !visible;
            if (weaponPivot) weaponPivot.gameObject.SetActive(visible);
            foreach (var t in new[] { armL, armR, handL, handR }) if (t) t.gameObject.SetActive(visible);
        }

        void BuildModel()
        {
            if (model) Destroy(model.gameObject);
            // the animated arms-and-gun rig when the weapon has one, else the weapon prefab in Prefabs/Weapons
            // (editable in the editor) or the placeholder, held by the procedural arms
            model = WeaponModelFactory.CreateView(Current, EquippedStack);
            rigged = model.GetComponent<RiggedViewModel>();
            meleeVm = model.GetComponent<MeleeViewModel>();   // melee stream: inspect and hit-stop on the melee arms
            model.transform.SetParent(weaponPivot, false);
            ModelBuilder.SetShadows(model.gameObject, false);
            foreach (var r in model.GetComponentsInChildren<Renderer>()) r.receiveShadows = true;
            EnsureViewmodelFill();
        }

        Light viewmodelFill;

        /// <summary>
        /// Rework 2 integration (2026-12-01): a small unshadowed fill light just above and right of the eye. Its 1.1 m
        /// range reaches the hands and the held weapon, hardly the world. In a building's shade the viewmodel received
        /// the world's shadow and 0.33 reflections, so steel, wood and the gloves read near black (melee stream's probe).
        /// The world's shadow still darkens them indoors; the fill keeps their shape and material readable.
        /// </summary>
        void EnsureViewmodelFill()
        {
            if (viewmodelFill || !weaponPivot) return;
            var go = new GameObject("ViewmodelFill");
            go.transform.SetParent(weaponPivot.parent ? weaponPivot.parent : weaponPivot, false);
            go.transform.localPosition = new Vector3(0.18f, 0.22f, -0.05f);
            viewmodelFill = go.AddComponent<Light>();
            viewmodelFill.type = LightType.Point;
            viewmodelFill.range = 1.1f;
            viewmodelFill.intensity = 0.6f;
            viewmodelFill.color = new Color(1f, 0.96f, 0.9f);
            viewmodelFill.shadows = LightShadows.None;
            viewmodelFill.renderMode = LightRenderMode.ForcePixel;
        }

        void OnInventoryChanged()
        {
            if (EquippedStack == null) return;
            if (inv.Get(EquippedSlot) == EquippedStack) return;
            int idx = inv.IndexOf(EquippedStack);
            if (idx < 0) Equip(-1);
            else EquippedSlot = idx;
        }

        bool InputEnabled => (GameManager.I == null || GameManager.I.GameplayInputEnabled) && !PlacementController.Active;

        // ------------------------------------------------------------------ update
        void Update()
        {
            if (viewHidden) return;
            float dt = Time.deltaTime;
            var w = Current;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool input = InputEnabled && kb != null && mouse != null && !stats.IsDead;

            if (input) HandleHotbar(kb, mouse);
            w = Current;

            // aiming
            bool wantAim = (input && mouse.rightButton.isPressed || DevForceAim) && w.IsFirearm && !reloading && !pc.IsSprinting;
            float adsSpeed = 1f / Mathf.Max(0.05f, w.adsTime) * mastery.AdsSpeedMultiplier(w) * ModMult(m => m.adsSpeedMultiplier);
            aimT = Mathf.MoveTowards(aimT, wantAim ? 1f : 0f, adsSpeed * dt);
            float easedAim = Mathf.SmoothStep(0f, 1f, aimT);
            float zoom = 0f;
            if (EquippedStack != null) foreach (var mod in EquippedStack.mods) if (mod) zoom += mod.extraAdsZoom;
            pc.moveMultiplier = Mathf.Lerp(1f, 0.55f, easedAim);
            pc.lookMultiplier = Mathf.Lerp(1f, 0.65f, easedAim);
            pc.targetFov = aimT > 0.001f ? Mathf.Lerp(pc.baseFov, w.adsFov - zoom, easedAim) : 0f;
            pc.recoilRecovery = w.recoilRecovery * mastery.RecoilRecoveryMultiplier(w);

            spreadBloom = Mathf.MoveTowards(spreadBloom, 0f, w.spreadRecovery * dt);
            CurrentSpread = ComputeSpread(w);

            if (reloading)
            {
                reloadTimer += dt;
                if (!clearingJam && plan != null && plan.style == ReloadStyle.Shells) UpdateShells(dt);
                else
                {
                    if (!clearingJam && plan != null) PlayReloadEvents();
                    if (reloadTimer >= reloadDuration) FinishReload();
                }
            }

            if (input && equipT > 0.85f)
            {
                if (w.IsFirearm && EquippedStack != null)
                {
                    bool trigger = w.automatic ? mouse.leftButton.isPressed : mouse.leftButton.wasPressedThisFrame;
                    // pulling the trigger stops a shell-by-shell reload with what is loaded so far
                    if (trigger && reloading && InterruptReload()) nextFireTime = Mathf.Max(nextFireTime, Time.time + 0.15f);
                    if (trigger && !reloading && Time.time >= nextFireTime && !pc.IsSprinting) Fire();
                    if (kb.rKey.wasPressedThisFrame) StartReload();
                }
                if (kb.gKey.wasPressedThisFrame && EquippedSlot >= 0 && !reloading && swingTimer < 0f)
                {
                    int slot = EquippedSlot;
                    Equip(-1);
                    ItemActions.Drop(slot);
                    return;
                }
                else if (w.IsMelee)
                {
                    if (mouse.leftButton.isPressed && swingTimer < 0f) StartSwing();
                    // the heavy punch (melee stream, master plan MEL7): the right hook on the right mouse button
                    else if (heavyPunchOn && mouse.rightButton.wasPressedThisFrame && swingTimer < 0f && meleeVm && meleeVm.HasHook) StartSwing(true);
                    // the inspect (melee stream): R does nothing else with the fists or a melee weapon in hand
                    else if (kb.rKey.wasPressedThisFrame && swingTimer < 0f && meleeVm) meleeVm.Inspect();
                }
            }

            UpdateSwing(dt);
            AnimateViewModel(dt);
        }

        void HandleHotbar(Keyboard kb, Mouse mouse)
        {
            var keys = new[] { kb.digit1Key, kb.digit2Key, kb.digit3Key, kb.digit4Key, kb.digit5Key };
            for (int i = 0; i < keys.Length; i++)
            {
                if (!keys[i].wasPressedThisFrame) continue;
                var s = inv.Get(i);
                if (s == null) { if (EquippedSlot == i) Equip(-1); continue; }
                if (s.IsWeapon) ToggleSlot(i);
                else ItemActions.Use(i);
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.1f)
            {
                int dir = scroll > 0 ? -1 : 1;
                int start = EquippedSlot < 0 ? (dir > 0 ? -1 : Inventory.HotbarSize) : EquippedSlot;
                for (int step = 1; step <= Inventory.HotbarSize + 1; step++)
                {
                    int idx = start + dir * step;
                    if (idx < 0 || idx >= Inventory.HotbarSize) { Equip(-1); break; }
                    var s = inv.Get(idx);
                    if (s != null && s.IsWeapon) { Equip(idx); break; }
                }
            }
            if (kb.qKey.wasPressedThisFrame) Equip(-1);
        }

        float ModMult(System.Func<ModDefinition, float> f) => EquippedStack != null ? EquippedStack.ModMult(f) : 1f;

        float ConditionPenalty => EquippedStack == null ? 1f : Mathf.Lerp(1.4f, 1f, Mathf.Clamp01(EquippedStack.durability / 0.5f));

        float ComputeSpread(WeaponDefinition w)
        {
            if (w.IsMelee) return 0f;
            float aimMult = Mathf.Lerp(ModMult(m => m.hipSpreadMultiplier), w.adsSpreadMultiplier * ModMult(m => m.adsSpreadMultiplier), aimT);
            float baseSpread = w.hipSpread * aimMult * mastery.SpreadMultiplier(w) * (PlayerSkills.Local ? PlayerSkills.Local.SpreadMultiplier : 1f);
            float move = pc.MoveAmount * w.moveSpread * (1f - aimT * 0.6f);
            float air = pc.IsGrounded ? 0f : 3f;
            float crouch = pc.IsCrouching ? 0.8f : 1f;
            return (baseSpread * crouch + move + air + spreadBloom) * ConditionPenalty;
        }

        // ------------------------------------------------------------------ firing
        /// <summary>Fires one shot (input calls this; public so AI/tests/netcode can too).</summary>
        public void Fire()
        {
            var w = Current;
            var s = EquippedStack;
            if (s == null || !w.IsFirearm) return;
            if (s.IsBroken)
            {
                AudioFX.Play2D("dry", 0.6f);
                var mat = ItemActions.RepairMaterialFor(s, out _);
                GameManager.Notify($"{s.DisplayName} is broken. Repair it{(mat ? " with " + mat.displayName : "")}.", UIStyles.Red);
                nextFireTime = Time.time + 0.5f;
                return;
            }
            if (jammed)
            {
                AudioFX.Play2D("dry", 0.6f);
                nextFireTime = Time.time + 0.3f;
                return;
            }
            if (s.ammo <= 0)
            {
                AudioFX.Play2D("dry", 0.6f);
                nextFireTime = Time.time + 0.25f;
                if (w.ammo && inv.Count(w.ammo) > 0) StartReload();
                else GameManager.NotifyThrottled($"No {(w.ammo ? w.ammo.displayName : "ammo")}", UIStyles.Muted);
                return;
            }
            // worn guns jam (revolvers don't)
            if (w.model != WeaponModelKind.Revolver && s.durability < 0.3f && Random.value < (0.3f - s.durability) * 0.35f)
            {
                jammed = true;
                AudioFX.Play2D("jam", 0.7f);
                GameManager.Notify("Jammed! Press R to clear.", UIStyles.Orange);
                nextFireTime = Time.time + 0.3f;
                return;
            }

            if (!DevOptions.InfiniteAmmo) s.ammo--;   // player stream (rework 3, PLR006): the developer's infinite ammo
            nextFireTime = Time.time + w.fireInterval;

            // from the unshaken pivot: the view kick and the shake turn only the camera inside it
            var shotFrom = AimFrom;
            Vector3 origin = shotFrom.position;
            float dmgMult = ModMult(m => m.damageMultiplier);
            var hitThisShot = new Dictionary<Zombie, (bool head, bool killed)>();
            var hitThisPellet = new HashSet<Zombie>();
            int tracers = 0, impacts = 0;
            for (int p = 0; p < Mathf.Max(1, w.pellets); p++)
            {
                Vector3 dir = RandomInCone(shotFrom.forward, CurrentSpread);
                Vector3 end = origin + dir * w.range;
                // Strong rounds carry on through a body into the zombie behind it, losing power each time.
                // Walls and anything else solid always stop the bullet.
                Vector3 from = origin;
                float travelled = 0f, power = 1f;
                int pierceLeft = w.penetration;
                for (int guard = 0; guard < 6; guard++)
                {
                    if (!Physics.Raycast(from, dir, out var hit, w.range - travelled, Layers.BulletMask, QueryTriggerInteraction.Ignore)) { end = origin + dir * w.range; break; }
                    end = hit.point;
                    float dist = travelled + hit.distance;
                    var hz = hit.collider.GetComponent<HitZone>();
                    if (!hz || !hz.owner || hz.owner.IsDead)
                    {
                        // what it struck decides what flies off and the hole it leaves (a shotgun blast: the first few)
                        var surf = Surface.Of(hit.collider, hit.point);
                        if (impacts++ < 4) Effects.I?.Impact(hit.point, hit.normal, surf);
                        else Effects.I?.Impact(hit.point, hit.normal);
                        if (p == 0) AudioFX.Play(Surface.ImpactClip(surf), hit.point, 0.7f, 1f, 0.12f, 30f);
                        break;
                    }
                    if (!hitThisPellet.Contains(hz.owner))
                    {
                        hitThisPellet.Add(hz.owner);
                        float falloff = Mathf.Lerp(1f, 0.6f, Mathf.InverseLerp(w.range * 0.4f, w.range, dist));
                        float mult = hz.isHead ? Mathf.Max(1f, w.headshotMultiplier * hz.multiplier) * mastery.HeadshotMultiplier(w) : hz.multiplier;
                        var info = new DamageInfo
                        {
                            amount = w.damage * dmgMult * mult * falloff * power,
                            point = hit.point,
                            direction = dir,
                            headshot = hz.isHead,
                            knockback = w.pellets > 1 ? 0.15f : 0.05f,
                            weapon = w
                        };
                        bool killed = hz.owner.TakeDamage(info);
                        if (p == 0) AudioFX.Play("bullet_flesh", hit.point, 0.5f, hz.isHead ? 1.2f : 1f, 0.1f, 25f);
                        // every hit moves the zombie where it lands (remaster WC2); a kill holds only that body still
                        // for a moment before it falls (WC4, never Time.timeScale); a head takes a crack of bone
                        if (killed) KillFreeze.Hold(hz.owner, hz.isHead ? 0.06f : 0.045f);
                        else HitFlinch.Hit(hz.owner, hit.point, dir, Mathf.Clamp(info.amount / 110f, 0.08f, 0.4f) * (w.pellets > 1 ? 0.55f : 1f) * power, hz.isHead);
                        if (hz.isHead && (p == 0 || killed)) AudioFX.Play("bone_break", hit.point, killed ? 0.4f : 0.18f, killed ? 1f : 1.35f, 0.08f, 25f);
                        hitThisShot.TryGetValue(hz.owner, out var prev);
                        hitThisShot[hz.owner] = (prev.head || hz.isHead, prev.killed || killed);
                        if (pierceLeft <= 0) break;
                        pierceLeft--;
                        power *= w.penetrationFalloff;
                    }
                    // step through this body and look for the next one
                    from = hit.point + dir * 0.3f;
                    travelled = dist + 0.3f;
                    if (travelled >= w.range) break;
                }
                hitThisPellet.Clear();
                // tracers are a rifle and machine-pistol thing: a handgun or a shotgun firing light streaks read as sci-fi
                bool tracerGun = w.model == WeaponModelKind.AK47 || w.model == WeaponModelKind.Uzi;
                if (tracerGun && tracers < 1 && model && model.muzzle)
                {
                    Effects.I?.BulletTracer(model.muzzle.position, end);
                    tracers++;
                }
            }

            foreach (var kv in hitThisShot)
            {
                var (head, killed) = kv.Value;
                int xp = head ? mastery.config.xpPerHeadshot : mastery.config.xpPerHit;
                string reason = head ? "Headshot" : "Hit";
                if (killed)
                {
                    xp += mastery.config.xpPerKill + (head ? mastery.config.xpHeadshotKillBonus : 0);
                    reason = head ? "Headshot kill" : "Kill";
                }
                mastery.AddXp(w, xp, reason);
                RegisterHit(killed, head);
            }

            // recoil: mastery makes the biggest difference here
            float rm = mastery.RecoilMultiplier(w) * ModMult(m => m.recoilMultiplier) * Mathf.Lerp(1f, 0.8f, aimT) * (pc.IsCrouching ? 0.85f : 1f) * Mathf.Lerp(1f, ConditionPenalty, 0.6f);
            pc.AddRecoil(w.recoilVertical * rm * Random.Range(0.85f, 1.15f), w.recoilHorizontal * rm * Random.Range(-1f, 1f));
            kickBack += Mathf.Clamp(w.recoilVertical * 0.018f, 0.012f, 0.07f) * Mathf.Lerp(1f, 0.6f, mastery.T(w));
            kickPitch += w.recoilVertical * 2.2f * rm;
            // the four layers of a shot (remaster WC2): the aim recoil above moves the bullets; the view kicks up and
            // springs back in about a tenth of a second (cosmetic, 40% of the climb); the gun springs in the hands (the
            // under-damped kick in AnimateViewModel); and a short rotation-only shake sized to the calibre. Aimed, less.
            if (viewKick)
            {
                viewKick.Kick(w.recoilVertical * rm * 0.4f, w.recoilHorizontal * rm * Random.Range(-0.3f, 0.3f));
                viewKick.AddTrauma(ShotTrauma(w) * Mathf.Lerp(1f, 0.55f, aimT));
                if (hitThisShot.Count > 0)
                    foreach (var kv in hitThisShot) if (kv.Value.killed) { viewKick.AddTrauma(0.1f); break; }   // the kill lands
            }
            // the spent case: out of the port at the shot (a pump's hull when the pump racks, a revolver keeps its own)
            if (w.weaponClass != WeaponClass.Shotgun && w.model != WeaponModelKind.Revolver) EjectCase(false);
            spreadBloom = Mathf.Min(spreadBloom + w.spreadPerShot * mastery.SpreadMultiplier(w), w.hipSpread * 2.5f);
            slideKick = 1f;
            cylinderTarget += 60f;
            if (w.weaponClass == WeaponClass.Shotgun) pumpT = 0f;
            if (rigged) rigged.Fire(w.fireInterval, w.automatic);
            rackAt = rigged && rigged.slideStart > 0f && w.weaponClass == WeaponClass.Shotgun ? Time.time + rigged.SlideDelay : -1f;

            bool suppressed = EquippedStack.GetMod(ModSlot.Muzzle) is ModDefinition md && md.noiseMultiplier < 0.7f;
            GunSound.Fire(w, suppressed, transform.position + Vector3.up * 1.6f);
            NoiseSystem.Emit(transform.position, w.noiseRadius * ModMult(m => m.noiseMultiplier));
            // a flash shaped for the gun (rework 2, WPN007); aimed, the star over the front sight is small and faint so
            // the target stays in view (sixth and eighth playtests)
            if (model) Effects.I?.MuzzleFlash(model.muzzle, FlashKindOf(w), Mathf.SmoothStep(0f, 1f, aimT), suppressed, rigged ? rigged.cylinderGap : null);

            float wear = w.durabilityPerUse * mastery.DurabilityLossMultiplier(w) * (PlayerSkills.Local ? PlayerSkills.Local.WearMultiplier : 1f);
            bool wasOk = !s.IsBroken;
            float before = s.durability;
            s.durability = Mathf.Max(0f, s.durability - wear);
            if (wasOk && s.IsBroken) GameManager.Notify($"Your {s.DisplayName} broke! Repair it with Weapon Parts (inventory).", UIStyles.Red);
            else if (before > 0.25f && s.durability <= 0.25f) GameManager.Notify($"Your {s.DisplayName} is badly worn and starting to jam. Repair it soon.", UIStyles.Accent);
        }

        /// <summary>The muzzle flash's shape for a gun (Effects.MuzzleFlash).</summary>
        public static Effects.FlashKind FlashKindOf(WeaponDefinition w)
        {
            switch (w.model)
            {
                case WeaponModelKind.AK47: return Effects.FlashKind.Rifle;
                case WeaponModelKind.Uzi: return Effects.FlashKind.Smg;
                case WeaponModelKind.Deagle: return Effects.FlashKind.Magnum;
                case WeaponModelKind.Revolver: return Effects.FlashKind.Revolver;
                case WeaponModelKind.PumpShotgun: return Effects.FlashKind.Shotgun;
                default: return w.weaponClass == WeaponClass.Shotgun ? Effects.FlashKind.Shotgun : Effects.FlashKind.Pistol;
            }
        }

        /// <summary>The shake one shot adds (0..1; the shake is its square): heavy calibres jolt, a machine pistol buzzes.</summary>
        static float ShotTrauma(WeaponDefinition w)
        {
            switch (w.model)
            {
                case WeaponModelKind.PumpShotgun: return 0.32f;
                case WeaponModelKind.Deagle: return 0.26f;
                case WeaponModelKind.Revolver: return 0.22f;
                case WeaponModelKind.AK47: return 0.13f;
                case WeaponModelKind.Uzi: return 0.07f;
                default: return w.weaponClass == WeaponClass.Shotgun ? 0.3f : 0.1f;
            }
        }

        /// <summary>A spent case out of the ejection port, above the hand on the gun's right, thrown right and up.</summary>
        void EjectCase(bool hull)
        {
            if (!model || !model.muzzle) return;
            var m = model.muzzle;
            Vector3 port = rigged ? model.transform.TransformPoint(rigged.handPivot) + m.up * (hull ? 0.06f : 0.045f) + m.forward * (hull ? 0.12f : 0.03f)
                                  : m.position - m.forward * 0.12f + m.up * 0.02f;
            var body = pc ? pc.GetComponent<CharacterController>() : null;
            Vector3 carried = body ? body.velocity : Vector3.zero;
            var w = Current;
            var kind = hull ? ShellCasing.CaseKind.Hull
                     : w.model == WeaponModelKind.AK47 ? ShellCasing.CaseKind.Rifle
                     : w.model == WeaponModelKind.Deagle ? ShellCasing.CaseKind.Magnum
                     : w.model == WeaponModelKind.Uzi ? ShellCasing.CaseKind.Smg : ShellCasing.CaseKind.Pistol;
            ShellCasing.Eject(port, m.rotation, carried, kind);
        }

        static Vector3 RandomInCone(Vector3 forward, float angleDeg)
        {
            if (angleDeg <= 0.001f) return forward;
            // bias toward the center (more realistic than uniform)
            float r = Mathf.Sqrt(Random.value) * Mathf.Tan(angleDeg * Mathf.Deg2Rad);
            float a = Random.value * Mathf.PI * 2f;
            Vector3 right = Vector3.Cross(forward, Vector3.up);
            if (right.sqrMagnitude < 0.001f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(right, forward);
            return (forward + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * r).normalized;
        }

        float nextHitSound;
        bool lastHitSoundKill;

        /// <summary>Shows the hit marker and plays its tick. A kill or a headshot inside the same shot (shotgun pellets)
        /// upgrades the marker; one sound per shot.</summary>
        void RegisterHit(bool killed, bool head)
        {
            bool sameShot = Time.time - LastHitTime < 0.04f;
            LastHitKill = killed || (sameShot && LastHitKill);
            LastHitHead = head || (sameShot && LastHitHead);
            LastHitTime = Time.time;
            if (Time.time < nextHitSound && !(killed && !lastHitSoundKill)) return;
            nextHitSound = Time.time + 0.05f;
            lastHitSoundKill = killed;
            AudioFX.Play2D(killed ? "hitmarker_kill" : head ? "hitmarker_head" : "hitmarker", killed ? 0.8f : head ? 0.65f : 0.55f, 1f, 0.03f);
        }

        // ------------------------------------------------------------------ reloading
        public void StartReload()
        {
            var w = Current;
            var s = EquippedStack;
            if (s == null || !w.IsFirearm || reloading) return;
            if (jammed)
            {
                reloading = true;
                clearingJam = true;
                reloadTimer = 0f;
                reloadDuration = 0.8f * mastery.ReloadTimeMultiplier(w);
                AudioFX.Play2D("rack", 0.6f);
                return;
            }
            if (s.ammo >= s.MagSize) return;
            if (!w.ammo || inv.Count(w.ammo) <= 0)
            {
                GameManager.NotifyThrottled($"No {(w.ammo ? w.ammo.displayName : "ammo")} to reload", UIStyles.Muted);
                return;
            }
            reloading = true;
            clearingJam = false;
            reloadTimer = 0f;
            reloadPrevT = 0f;
            emptiesDropped = false;
            revolverSpent = s.MagSize - s.ammo;
            ReloadLog.Clear();
            plan = ReloadPlans.For(w.model);
            reloadEmpty = s.ammo <= 0;
            float speed = mastery.ReloadTimeMultiplier(w) * (PlayerSkills.Local ? PlayerSkills.Local.ReloadMultiplier : 1f);
            float fumble = 0f;
            if (Random.value < mastery.FumbleChance(w))
            {
                fumble = 0.8f;
                GameManager.Notify("Fumbled the reload...", UIStyles.Muted);
            }
            if (plan.style == ReloadStyle.Shells)
            {
                // one shell at a time: reloadTime is a full tube from empty
                shellsWanted = Mathf.Min(s.MagSize - s.ammo, inv.Count(w.ammo));
                shellsDone = 0;
                shellTime = w.reloadTime / Mathf.Max(1, s.MagSize) * speed;
                shellTimer = -(plan.lead * speed + fumble);   // turning the gun and reaching for the first shell
                reloadDuration = reloadFull = float.MaxValue;
                // a loading cycle per shell, at the game's pace (UpdateShells starts each next one); a rig without the cut
                // clips stretches its one loading clip over the whole expected loading
                if (rigged && rigged.HasShellReload) rigged.ShellsStart(plan.lead * speed + fumble + shellTime);
                else if (rigged) rigged.Reload(false, plan.lead * speed + fumble + shellsWanted * shellTime + (reloadEmpty ? 0.5f : 0f));
                return;
            }
            // the events are timed for a reload from empty; with rounds still in it skips the slide and ends sooner
            reloadFull = w.reloadTime * speed + fumble;
            reloadDuration = reloadFull * (reloadEmpty ? 1f : plan.tacticalFactor);
            // the clip plays over the reload's real length (mastery, a fumble, tactical or from empty); a revolver's crane
            // swings out procedurally instead (its rig's clips are the pistol's: a magazine out of the grip)
            if (rigged && !RigSwingsCylinder) rigged.Reload(reloadEmpty, reloadDuration);
        }

        /// <summary>The revolver's rig: its reload is the crane swung out by code, not the pistol rig's magazine clip.</summary>
        bool RigSwingsCylinder => rigged && rigged.crane && plan != null && plan.style == ReloadStyle.Revolver;

        /// <summary>Turns the held weapon by d about a point in its own space (the hand), not about the pivot's origin.</summary>
        static void TurnAbout(ref Vector3 pos, ref Quaternion rot, Quaternion d, Vector3 about)
        {
            pos += rot * (about - d * about);
            rot *= d;
        }

        void PlayReloadEvents()
        {
            float rt = reloadTimer / Mathf.Max(0.01f, reloadFull);
            foreach (var e in plan.events)
                if (e.t > reloadPrevT && e.t <= rt && (reloadEmpty || !e.emptyOnly)) ReloadSound(e.sound, e.volume);
            reloadPrevT = rt;
        }

        void ReloadSound(string sound, float volume)
        {
            ReloadLog.Add(sound);
            AudioFX.Play2D(sound, volume, 1f, 0.05f);
        }

        /// <summary>Shotgun: a shell goes in every shellTime until the tube is full or the shells run out.</summary>
        void UpdateShells(float dt)
        {
            var s = EquippedStack;
            var w = Current;
            shellTimer += dt;
            if (shellTimer < shellTime) return;
            if (s == null || shellsDone >= shellsWanted || s.ammo >= s.MagSize || inv.Remove(w.ammo, 1) <= 0) { reloading = false; return; }
            s.ammo++;
            shellsDone++;
            // from empty the first shell goes straight into the chamber through the ejection port
            bool chamber = reloadEmpty && shellsDone == 1;
            ReloadSound(chamber ? "rl_shell_chamber" : "rl_shell", 0.75f);
            shellTimer -= shellTime + (chamber ? 0.5f : 0f);   // closing the action on the chambered shell takes longer
            if (shellsDone >= shellsWanted || s.ammo >= s.MagSize || inv.Count(w.ammo) <= 0) reloading = false;
            else if (rigged && rigged.HasShellReload) rigged.ShellNext(shellTime + (chamber ? 0.5f : 0f));   // the hands go for the next one
        }

        /// <summary>Stops a shell-by-shell reload with what is loaded so far (pulling the trigger does this).</summary>
        public bool InterruptReload()
        {
            if (!reloading || clearingJam || plan == null || plan.style != ReloadStyle.Shells) return false;
            if (EquippedStack == null || EquippedStack.ammo <= 0) return false;
            reloading = false;
            return true;
        }

        void FinishReload()
        {
            reloading = false;
            var w = Current;
            var s = EquippedStack;
            if (s == null) return;
            if (clearingJam)
            {
                clearingJam = false;
                jammed = false;
                AudioFX.Play2D("jam", 0.5f, 1.15f);
                return;
            }
            int need = s.MagSize - s.ammo;
            int got = inv.Remove(w.ammo, need);
            s.ammo += got;
        }

        // ------------------------------------------------------------------ melee
        /// <summary>
        /// Starts a swing. heavy: the fists' right hook (melee stream, master plan MEL7 and RC27): twice the damage and
        /// push, 12/5 of the stamina, timed by its own clip (0.83 s, the blow at 0.30 s), a longer hit-stop.
        /// </summary>
        public void StartSwing(bool heavy = false)
        {
            var w = Current;
            heavy &= heavyPunchOn && meleeVm && meleeVm.HasHook;
            float cost = w.staminaCost * mastery.MeleeStaminaMultiplier(w) * ModMult(m => m.staminaMultiplier) * (heavy ? HeavyStamina : 1f);
            if (!stats.TrySpendStamina(cost))
            {
                if (Time.time > tiredNotifyTime)
                {
                    tiredNotifyTime = Time.time + 2f;
                    GameManager.Notify("Too tired to swing!", UIStyles.Muted);
                }
                return;
            }
            float speed = mastery.SwingSpeedMultiplier(w) * ModMult(m => m.swingSpeedMultiplier);
            heavySwing = heavy;
            if (heavy)
            {
                swingDuration = meleeVm.hookLength / speed;
                swingHitFrac = Mathf.Clamp01(meleeVm.hookHit / meleeVm.hookLength);
                swingTimer = 0f;
                swingHitDone = false;
                lastSwingAt = Time.time;
                punchSide = 0;                            // the right hand: the next light punch is the jab
                meleeVm.Hook(swingDuration, swingHitFrac);
                // the swing lead (MEL9): the view leans 1.5 degrees into the hook's wind-up, the hit swings it back
                if (viewKick) viewKick.Kick(0f, -1.5f);
                AudioFX.Play2D("swing", 0.6f, 1.05f);
                return;
            }
            swingDuration = w.swingTime / speed;
            swingHitFrac = Mathf.Clamp01(w.hitTime / Mathf.Max(0.01f, w.swingTime));
            swingTimer = 0f;
            swingHitDone = false;
            // a pause of 0.6 s starts the combo again: the jab first with the fists, the forehand first with a weapon
            // (melee stream, research: light punches alternate and reset; the machete opens forehand)
            if (comboResetSeconds > 0f && Time.time - lastSwingAt > swingDuration + comboResetSeconds) punchSide = w.weaponClass == WeaponClass.Unarmed ? 0 : 1;
            lastSwingAt = Time.time;
            punchSide = 1 - punchSide;
            // the gloved fists throw a real jab (left) or cross (right), and a melee weapon a forehand (right) or a
            // backhand (left), both arms animated in the rig, timed to land with the hit (melee stream, rework 2)
            if (rigged && (w.weaponClass == WeaponClass.Unarmed || RigSwings))
            {
                if (meleeVm) meleeVm.StopInspect();
                rigged.Punch(punchSide == 1, swingDuration, Mathf.Clamp01(w.hitTime / Mathf.Max(0.01f, w.swingTime)));
            }
            // the swing lead (MEL9): the view leads the swing's way, 0.6 degrees (the cross 1.0); traces use the pivot
            if (viewKick) viewKick.Kick(0f, (punchSide == 1 ? -1f : 1f) * (w.weaponClass == WeaponClass.Unarmed && punchSide == 0 ? 1.0f : 0.6f));
            AudioFX.Play2D("swing", 0.5f, w.weaponClass == WeaponClass.Unarmed ? 1.3f : 0.9f);
        }

        float hitStopUntil, lastSwingAt = -10f, swingHitFrac;
        bool heavySwing;
        // Rework 2 melee rules (rule-change register RC27, master plan MEL7/MEL8), as switches until WorldRules carries them
        [Header("Melee rules (rework 2: RC27, MEL7, MEL8)")]
        [Tooltip("The fists' heavy punch (the right hook) on the right mouse button")]
        public bool heavyPunchOn = true;
        [Tooltip("The heavy punch's damage and push against a light punch (a 1:2 ratio)")]
        public float heavyDamageMultiplier = 2f;
        [Tooltip("The heavy punch's stamina against a light punch (RC27: 12 against 5)")]
        public float heavyStaminaMultiplier = 12f / 5f;
        [Tooltip("Hit-stop by weapon and by kill (MEL8); off: the old 40 ms fists, 70 ms everything else")]
        public bool hitStopByWeapon = true;
        [Tooltip("After this long without a swing the combo starts again (jab first, forehand first); 0: never")]
        public float comboResetSeconds = 0.6f;
        float HeavyDamage => heavyDamageMultiplier;
        float HeavyStamina => heavyStaminaMultiplier;
        /// <summary>True while the swing in progress is the heavy punch.</summary>
        public bool HeavySwing => swingTimer >= 0f && heavySwing;

        /// <summary>
        /// How long a blow that connects freezes the swing and the arms, seconds: heavier weapons longer, a kill longer
        /// still (melee stream; the research's table, Sakurai's hit-stop rule). Was 40 ms for fists and 70 for all else.
        /// </summary>
        float HitStopFor(WeaponDefinition w, bool kill)
        {
            if (!hitStopByWeapon) return w.weaponClass == WeaponClass.Unarmed ? 0.04f : 0.07f;
            switch (w.model)
            {
                case WeaponModelKind.Fists: return kill ? 0.055f : 0.04f;
                case WeaponModelKind.Machete: return kill ? 0.07f : 0.05f;
                case WeaponModelKind.Flashlight: return kill ? 0.065f : 0.05f;
                case WeaponModelKind.Crowbar: return kill ? 0.08f : 0.06f;
                case WeaponModelKind.Wrench: return kill ? 0.09f : 0.07f;
                case WeaponModelKind.BaseballBat: return kill ? 0.09f : 0.07f;
                default: return w.weaponClass == WeaponClass.Unarmed ? 0.04f : 0.07f;
            }
        }

        void UpdateSwing(float dt)
        {
            if (swingTimer < 0f) return;
            // hit-stop: when a swing connects it freezes for a moment, which is what makes a hit feel solid
            if (Time.time < hitStopUntil) return;
            swingTimer += dt;
            var w = Current;
            float hitFrac = swingHitFrac;
            if (!swingHitDone && swingTimer / swingDuration >= hitFrac)
            {
                swingHitDone = true;
                DoMeleeHit(w);
            }
            if (swingTimer >= swingDuration) swingTimer = -1f;
        }

        void DoMeleeHit(WeaponDefinition w)
        {
            var pivotT = AimFrom;                     // the unshaken pivot, as for shots
            Vector3 origin = pivotT.position;
            Vector3 dir = pivotT.forward;
            var targets = MeleeTargets(w, origin, dir);

            bool broken = EquippedStack != null && EquippedStack.IsBroken;
            if (targets.Count > 0)
            {
                float baseDmg = w.damage * mastery.MeleeDamageMultiplier(w) * ModMult(m => m.damageMultiplier) * (broken ? 0.4f : 1f) * (PlayerSkills.Local ? PlayerSkills.Local.MeleeMultiplier : 1f);
                if (heavySwing) baseDmg *= HeavyDamage;
                bool anyKill = false, anyHead = false;
                for (int i = 0; i < targets.Count; i++)
                {
                    var tg = targets[i];
                    // the first body takes the full blow, each one after it a little less (the swing slows)
                    float dmg = baseDmg * (i == 0 ? 1f : i == 1 ? 0.8f : i == 2 ? 0.65f : 0.55f);
                    if (tg.head) dmg *= 1.5f * mastery.HeadshotMultiplier(w);
                    var info = new DamageInfo
                    {
                        amount = dmg,
                        point = tg.point,
                        direction = (tg.point - origin).normalized,
                        headshot = tg.head,
                        melee = true,
                        knockback = w.knockback * mastery.KnockbackMultiplier(w) * (i == 0 ? 1f : 0.75f) * (heavySwing ? HeavyDamage : 1f),
                        weapon = w
                    };
                    bool unaware = tg.zombie.Unaware;
                    bool killed = tg.zombie.TakeDamage(info);
                    if (i == 0) LastMeleeReport = "";
                    LastMeleeReport += $"[{i}] {dmg:0.0} dmg{(unaware ? " x1.25 unaware" : "")}, head {tg.head} ({tg.headAngle:0.0} deg off the aim), {tg.dist:0.00} m, aim pitch {Mathf.Atan2(-dir.y, Vector3.ProjectOnPlane(dir, Vector3.up).magnitude) * Mathf.Rad2Deg:0.0} deg, heavy {heavySwing}; ";
                    anyKill |= killed;
                    anyHead |= tg.head;
                    // the blow moves the body where it lands, the swing's way (remaster WC2); a kill holds that body
                    // still a beat before it drops (WC4)
                    Vector3 swingDir = (info.direction + pivotT.right * (punchSide == 1 ? -0.6f : 0.6f)).normalized;
                    if (killed) KillFreeze.Hold(tg.zombie, w.weaponClass == WeaponClass.Unarmed ? 0.045f : 0.06f);
                    else HitFlinch.Hit(tg.zombie, tg.point, swingDir, (w.weaponClass == WeaponClass.Unarmed ? (heavySwing ? 0.45f : 0.25f) : 0.4f) * (i == 0 ? 1f : 0.7f), tg.head);
                    int xp = mastery.config.xpPerMeleeHit + (killed ? mastery.config.xpPerKill + (tg.head ? mastery.config.xpHeadshotKillBonus : 0) : 0);
                    mastery.AddXp(w, xp, killed ? "Kill" : "Hit");
                }
                // hit-stop by weapon and by kill; the arms freeze with the swing's timer (melee stream)
                hitStopUntil = Time.time + HitStopFor(w, anyKill) + (heavySwing ? 0.02f : 0f);   // heavy +20 ms (MEL8)
                if (meleeVm) meleeVm.HitStop(hitStopUntil - Time.time);
                RegisterHit(anyKill, anyHead);
                AudioFX.Play2D(w.weaponClass == WeaponClass.Unarmed ? "punch" : w.model == WeaponModelKind.Machete ? "slash" : "hit_flesh", 0.85f);
                if (targets.Count > 1) AudioFX.Play2D("hit_flesh", 0.5f, 0.9f, 0.08f);
                // camera roll at most 1 degree on any melee hit (master plan X17, camera comfort; it was 2.5)
                float roll = heavySwing ? 1.0f : 0.8f;
                pc.Punch(punchSide == 0 ? roll : -roll);
                // the contact jolts the view the swing's way, heavier for a kill or a crowd (research: Song's camera
                // shift in the swing's direction, 2 frames; trauma +0.1 a hit)
                if (viewKick)
                {
                    // the hit impulse (MEL9): 0.8 degrees light, 1.5 heavy, a kill 30% more
                    float imp = (heavySwing ? 1.5f : 0.8f) * (anyKill ? 1.3f : 1f);
                    viewKick.Kick(-0.6f * imp / 0.9f, punchSide == 1 ? -imp : imp);
                    viewKick.AddTrauma(Mathf.Min(0.3f, 0.12f + 0.05f * (targets.Count - 1) + (anyKill ? 0.06f : 0f)));
                }
                if (anyKill && anyHead && w.weaponClass != WeaponClass.Unarmed) AudioFX.Play2D("bone_break", 0.45f, 1f, 0.08f);
                NoiseSystem.Emit(transform.position, 6f);
                Wear(w);
            }
            else if (Physics.Raycast(origin, dir, out var hit, w.reach, Layers.WorldMask, QueryTriggerInteraction.Ignore))
            {
                // melee on the world: a wooden thunk or a metal clang depending on what you hit and what you hit it with
                var surf = Surface.Of(hit.collider, hit.point);
                Effects.I?.Impact(hit.point, hit.normal);
                if (viewKick) viewKick.AddTrauma(0.1f);
                string mclip = w.weaponClass == WeaponClass.Unarmed ? "punch" : surf == Surface.Kind.Metal || w.id == "wrench" || w.id == "crowbar" ? "melee_metal" : surf == Surface.Kind.Wood || w.id == "baseball_bat" ? "melee_wood" : Surface.ImpactClip(surf);
                AudioFX.Play(mclip, hit.point, 0.7f);
                NoiseSystem.Emit(hit.point, 5f);
                Wear(w, 0.5f);
            }
        }

        struct MeleeTarget { public Zombie zombie; public Vector3 point; public float dist; public bool head; public float headAngle; }
        /// <summary>The last melee blow as it landed: per target the damage, headshot, the head's angle off the aim and
        /// the distance (tests and debugging; the moment of the hit, not after it).</summary>
        public string LastMeleeReport { get; private set; } = "no melee hit";
        static readonly Collider[] meleeCols = new Collider[96];
        readonly List<MeleeTarget> meleeTargets = new List<MeleeTarget>(8);

        /// <summary>
        /// Everything the swing sweeps through, nearest first (fourth playtest: "swing instead of hitting a single
        /// target"). A wide arc in front of the view for bats, blades and bars; fists hit one. A target
        /// counts as a headshot only when the head is close to where you aimed.
        /// </summary>
        List<MeleeTarget> MeleeTargets(WeaponDefinition w, Vector3 origin, Vector3 dir)
        {
            meleeTargets.Clear();
            bool fists = w.weaponClass == WeaponClass.Unarmed;
            int max = fists ? 1 : w.model == WeaponModelKind.BaseballBat ? 5 : w.model == WeaponModelKind.Wrench ? 2 : 3;
            float arc = fists ? 22f : 62f;                 // half-angle of the swing, sideways
            float reach = w.reach + w.hitRadius;
            Vector3 flatDir = Vector3.ProjectOnPlane(dir, Vector3.up);
            float aimPitch = Mathf.Atan2(dir.y, flatDir.magnitude) * Mathf.Rad2Deg;
            int n = Physics.OverlapSphereNonAlloc(origin, reach + 0.3f, meleeCols, Layers.MeleeMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var hz = meleeCols[i].GetComponent<HitZone>();
                if (!hz || !hz.owner || hz.owner.IsDead) continue;
                Vector3 p = meleeCols[i].ClosestPoint(origin);
                if ((p - origin).sqrMagnitude < 1e-6f) p = meleeCols[i].bounds.center;
                Vector3 to = p - origin;
                float d = to.magnitude;
                if (d > reach) continue;
                Vector3 flatTo = Vector3.ProjectOnPlane(to, Vector3.up);
                float side = Vector3.Angle(flatDir, flatTo);
                float pitch = Mathf.Abs(Mathf.Atan2(to.y, flatTo.magnitude) * Mathf.Rad2Deg - aimPitch);
                if (d > 0.7f && (side > arc || pitch > 55f)) continue;            // point blank always connects
                if (Physics.Linecast(origin, p, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;   // a wall in between
                float headAngle = hz.isHead ? Vector3.Angle(dir, meleeCols[i].bounds.center - origin) : 180f;
                bool head = headAngle < 14f;
                int at = meleeTargets.FindIndex(t => t.zombie == hz.owner);
                if (at >= 0)
                {
                    var t = meleeTargets[at];
                    t.head |= head;
                    t.headAngle = Mathf.Min(t.headAngle, headAngle);
                    if (d < t.dist) { t.dist = d; t.point = p; }
                    meleeTargets[at] = t;
                }
                else meleeTargets.Add(new MeleeTarget { zombie = hz.owner, point = p, dist = d, head = head, headAngle = headAngle });
            }
            meleeTargets.Sort((a, b) => a.dist.CompareTo(b.dist));
            if (meleeTargets.Count > max) meleeTargets.RemoveRange(max, meleeTargets.Count - max);
            return meleeTargets;
        }

        void Wear(WeaponDefinition w, float mult = 1f)
        {
            if (EquippedStack == null) return;
            bool wasOk = !EquippedStack.IsBroken;
            float before = EquippedStack.durability;
            EquippedStack.durability = Mathf.Max(0f, EquippedStack.durability - w.durabilityPerUse * mult * mastery.DurabilityLossMultiplier(w) * (PlayerSkills.Local ? PlayerSkills.Local.WearMultiplier : 1f));
            if (wasOk && EquippedStack.IsBroken) GameManager.Notify($"Your {EquippedStack.DisplayName} broke! It hits much weaker now. Repair it with Duct Tape or Scrap.", UIStyles.Red);
            else if (before > 0.25f && EquippedStack.durability <= 0.25f) GameManager.Notify($"Your {EquippedStack.DisplayName} is badly worn. Repair it soon.", UIStyles.Accent);
        }

        // ------------------------------------------------------------------ view model animation
        static float Ease(float t) => t * t * (3f - 2f * t);

        // ------------------------------------------------------------------ reload poses
        /// <summary>The gun and its moving parts at this moment of a magazine or revolver reload.</summary>
        void ReloadPose(ref Vector3 pos, ref Quaternion rot, out Vector3 magOff, out Quaternion magTurn, out float slideBack, out float swing)
        {
            var p = plan;
            magOff = Vector3.zero;
            magTurn = Quaternion.identity;
            slideBack = 0f;
            swing = 0f;
            float rt = reloadTimer / Mathf.Max(0.01f, reloadFull);
            float end = reloadEmpty ? 1f : p.tacticalFactor;
            float hold = Ease(Mathf.Clamp01(rt / 0.12f)) * (1f - Ease(Mathf.Clamp01((rt - (end - 0.12f)) / 0.12f)));
            pos += p.offset * hold;
            rot *= Quaternion.Euler(p.turn * hold);

            if (p.style == ReloadStyle.Revolver)
            {
                swing = rt < 0.1f ? Ease(rt / 0.1f) : rt < 0.8f ? 1f : 1f - Ease(Mathf.Clamp01((rt - 0.8f) / 0.06f));
                // muzzle up to dump the empties, then down again to load (rework 3b: the dump lifted the gun 5 cm and drew
                // it 3 cm back, and the arms rose over the eye; now it tips 48 degrees and drops 4 cm, so the hands and
                // sleeves stay in the lower half of the view)
                float dump = Ease(Mathf.Clamp01((rt - 0.14f) / 0.08f) * (1f - Mathf.Clamp01((rt - 0.34f) / 0.08f)));
                rot *= Quaternion.Euler(-48f * dump, 0f, 10f * dump);
                pos += new Vector3(0.0f, -0.04f, 0.02f) * dump;
                // the flick of the wrist that closes the cylinder
                float flick = rt > 0.8f ? Mathf.Exp(-(rt - 0.8f) * reloadFull * 12f) : 0f;
                rot *= Quaternion.Euler(0f, 0f, 14f * flick);
                return;
            }
            if (!model.mag) return;

            // the old magazine drops away (the AK's rocks forward out of the well first), the new one comes up
            // from below and is slapped home
            float m = 0f, rock = 0f;
            if (rt >= p.magOut && rt < p.magGone)
            {
                float u = (rt - p.magOut) / (p.magGone - p.magOut);
                if (p.rockMag) { rock = Ease(Mathf.Clamp01(u / 0.35f)); u = Mathf.Clamp01((u - 0.3f) / 0.7f); }
                m = u * u;
            }
            else if (rt >= p.magGone && rt < p.magFetched) { m = 1f; rock = p.rockMag ? 1f : 0f; }
            else if (rt >= p.magFetched && rt < p.magIn)
            {
                float u = (rt - p.magFetched) / (p.magIn - p.magFetched);
                m = 0.4f * (1f - u) * (1f - u);
                rock = p.rockMag ? 0.7f * (1f - Ease(Mathf.Clamp01((u - 0.5f) / 0.5f))) : 0f;
            }
            magOff = model.magRestRot * Vector3.down * (0.45f * m);
            magTurn = Quaternion.Euler(-28f * rock, 0f, 0f);
            if (rt >= p.magIn)
            {
                float j = Mathf.Exp(-(rt - p.magIn) * reloadFull * 22f);
                pos += new Vector3(0f, 0.01f, 0f) * j;
                rot *= Quaternion.Euler(-3f * j, 0f, 0f);
            }

            // from empty: rack the slide or pull the bolt back, then let it fly forward
            if (reloadEmpty && rt > p.actionStart)
            {
                float release = p.ReleaseT;
                slideBack = rt < release
                    ? Ease(Mathf.Clamp01((rt - p.actionStart) / (release - p.actionStart)))
                    : Mathf.Clamp01(1f - (rt - release) * reloadFull / 0.05f);
                float act = Ease(Mathf.Clamp01((rt - p.actionStart) / 0.06f)) * (1f - Ease(Mathf.Clamp01((rt - p.actionEnd) / 0.08f)));
                rot *= Quaternion.Euler(p.actionTurn * act);
                if (rt >= release)
                {
                    float j = Mathf.Exp(-(rt - release) * reloadFull * 25f);
                    pos += new Vector3(0f, 0.008f, -0.006f) * j;
                }
            }
        }

        /// <summary>Where the left hand is during a reload, and how far it has left its grip (0..1).</summary>
        bool ReloadHand(out Vector3 target, out float k)
        {
            var p = plan;
            var gt = model.transform;
            target = model.leftHand.position;
            k = 0f;
            Vector3 down = -viewRoot.up;
            float rt = reloadTimer / Mathf.Max(0.01f, reloadFull);

            if (p.style == ReloadStyle.Shells)
            {
                // under the receiver at the loading port: down to the shells, back up with one, push it in
                Vector3 port = gt.position + gt.forward * 0.12f - gt.up * 0.05f;
                float away, push = 0f;
                if (!reloading || shellTimer < 0f) away = reloading ? 1f : 0f;
                else
                {
                    float u = Mathf.Clamp01(shellTimer / Mathf.Max(0.01f, shellTime));
                    away = u < 0.35f ? (shellsDone == 0 ? 1f : Ease(u / 0.35f)) : u < 0.8f ? 1f - Ease((u - 0.35f) / 0.45f) : 0f;
                    push = u >= 0.8f ? Ease((u - 0.8f) / 0.2f) : 0f;
                }
                target = port + down * 0.14f * away - gt.right * 0.04f * away + (gt.up * 0.02f + gt.forward * 0.02f) * push;
                k = Ease(shellPose);
                return true;
            }

            if (p.style == ReloadStyle.Revolver)
            {
                if (!model.cylinder) return false;
                Vector3 side = model.cylinder.position - model.cylinder.forward * 0.05f - model.cylinder.right * 0.02f;
                Vector3 rod = model.cylinder.position + gt.forward * 0.03f - gt.right * 0.02f;   // thumb on the ejector rod
                Vector3 loader = model.cylinder.position - gt.forward * 0.04f;       // the speedloader going in
                if (rt < 0.14f) target = side;
                else if (rt < 0.36f) target = rod;
                else if (rt < 0.48f) target = Vector3.Lerp(rod, loader + down * 0.4f, Ease((rt - 0.36f) / 0.12f));
                else if (rt < 0.6f) target = Vector3.Lerp(loader + down * 0.4f, loader, Ease((rt - 0.48f) / 0.12f));
                else target = Vector3.Lerp(loader, side, Ease(Mathf.Clamp01((rt - 0.6f) / 0.15f)));
                k = Ease(Mathf.Clamp01(rt / 0.1f)) * (1f - Ease(Mathf.Clamp01((rt - 0.82f) / 0.12f)));
                return true;
            }

            if (!model.mag) return false;
            // the bottom of the magazine, wherever the magazine is right now
            Vector3 bottom = model.mag.position + model.mag.rotation * Vector3.down * 0.06f;
            Vector3 well = gt.TransformPoint(model.magRest + model.magRestRot * Vector3.down * 0.06f);
            Vector3 action = Current.model == WeaponModelKind.AK47 && model.slide ? model.slide.position + gt.right * 0.045f
                : model.slide ? model.slide.position + gt.up * 0.025f - gt.forward * 0.02f
                : gt.position + gt.up * 0.07f + gt.forward * 0.08f;
            float end = reloadEmpty ? 1f : p.tacticalFactor;
            if (rt < p.magGone) target = bottom;
            else if (rt < p.magFetched) target = well + down * 0.42f;
            else if (rt < p.magIn + 0.03f) target = bottom;
            else if (reloadEmpty && rt < p.actionEnd) target = Vector3.Lerp(well, action, Ease(Mathf.Clamp01((rt - p.magIn - 0.03f) / Mathf.Max(0.01f, p.actionStart - p.magIn - 0.03f))));
            else target = reloadEmpty ? action : well;
            float back = reloadEmpty ? p.actionEnd : p.magIn + 0.03f;
            k = Ease(Mathf.Clamp01(rt / Mathf.Max(0.01f, p.magOut))) * (1f - Ease(Mathf.Clamp01((rt - back) / Mathf.Max(0.01f, Mathf.Min(0.12f, end - back)))));
            return true;
        }

        /// <summary>
        /// The weapon's offset and turn at time st (0..1) of a swing. Each kind of weapon swings its own way, and the
        /// bat and machete alternate sides (mirror = the backhand): wind up (anticipation), a fast strike that reaches
        /// the target at the hit time, a follow-through past it, then a slower recovery.
        /// </summary>
        static void SwingPose(WeaponDefinition w, float st, bool mirror, out Vector3 offs, out Quaternion rot)
        {
            Vector3 wp, sp, fp; Vector3 we, se, fe;
            switch (w.model)
            {
                case WeaponModelKind.BaseballBat:
                    // two-handed power swing: the machete's diagonal (which reads well on screen), bigger and heavier.
                    // (Yaw alone only spins an upright bat about its own length; the visible motion comes from pitch + roll.)
                    wp = new Vector3(0.22f, 0.15f, -0.12f); we = new Vector3(-42f, 32f, 62f);
                    sp = new Vector3(-0.14f, -0.04f, 0.26f); se = new Vector3(30f, -38f, -40f);
                    fp = new Vector3(-0.36f, -0.15f, 0.12f); fe = new Vector3(58f, -58f, -68f);
                    break;
                case WeaponModelKind.Machete:
                    // quick diagonal slash, high right to low left (and back the other way)
                    wp = new Vector3(0.16f, 0.16f, -0.06f); we = new Vector3(-45f, 30f, 50f);
                    sp = new Vector3(-0.12f, -0.06f, 0.24f); se = new Vector3(35f, -35f, -25f);
                    fp = new Vector3(-0.30f, -0.18f, 0.14f); fe = new Vector3(65f, -55f, -45f);
                    break;
                case WeaponModelKind.Crowbar:
                case WeaponModelKind.Wrench:
                    // overhead chop
                    wp = new Vector3(0.06f, 0.24f, -0.10f); we = new Vector3(-75f, 10f, 10f);
                    sp = new Vector3(0.00f, -0.08f, 0.28f); se = new Vector3(40f, 0f, -5f);
                    fp = new Vector3(-0.02f, -0.22f, 0.20f); fe = new Vector3(70f, -5f, -10f);
                    mirror = false;
                    break;
                default:
                    // short club (flashlight and anything else)
                    wp = new Vector3(0.10f, 0.12f, -0.06f); we = new Vector3(-35f, 25f, 40f);
                    sp = new Vector3(-0.10f, -0.04f, 0.22f); se = new Vector3(40f, -30f, -25f);
                    fp = new Vector3(-0.22f, -0.12f, 0.14f); fe = new Vector3(60f, -40f, -35f);
                    break;
            }
            if (mirror)
            {
                wp.x = -wp.x; sp.x = -sp.x; fp.x = -fp.x;
                we.y = -we.y; we.z = -we.z; se.y = -se.y; se.z = -se.z; fe.y = -fe.y; fe.z = -fe.z;
            }
            float hit = Mathf.Clamp01(w.hitTime / Mathf.Max(0.01f, w.swingTime));
            float windEnd = hit * 0.7f, followEnd = Mathf.Min(0.85f, hit + 0.2f);
            if (st < windEnd)
            {
                float k = Ease(st / windEnd);
                offs = Vector3.Lerp(Vector3.zero, wp, k); rot = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(we), k);
            }
            else if (st < hit)
            {
                float k = (st - windEnd) / Mathf.Max(0.001f, hit - windEnd);
                k = k * k;                                                           // accelerates into the target
                offs = Vector3.Lerp(wp, sp, k); rot = Quaternion.Slerp(Quaternion.Euler(we), Quaternion.Euler(se), k);
            }
            else if (st < followEnd)
            {
                float k = 1f - (1f - (st - hit) / Mathf.Max(0.001f, followEnd - hit)) * (1f - (st - hit) / Mathf.Max(0.001f, followEnd - hit));   // decelerates
                offs = Vector3.Lerp(sp, fp, k); rot = Quaternion.Slerp(Quaternion.Euler(se), Quaternion.Euler(fe), k);
            }
            else
            {
                float k = Ease((st - followEnd) / Mathf.Max(0.001f, 1f - followEnd));
                offs = Vector3.Lerp(fp, Vector3.zero, k); rot = Quaternion.Slerp(Quaternion.Euler(fe), Quaternion.identity, k);
            }
        }

        void AnimateViewModel(float dt)
        {
            var w = Current;
            equipT = Mathf.MoveTowards(equipT, 1f, dt / 0.35f);
            sprintT = Mathf.MoveTowards(sprintT, pc.IsSprinting && pc.IsMoving ? 1f : 0f, dt * 6f);
            // the gun in the hands: an under-damped spring, so a shot snaps back past rest and settles (remaster WC2);
            // the exponential return it replaces had no overshoot and read as a slide
            float sdt = Mathf.Min(dt, 0.05f);
            kickBackVel += (-260f * kickBack - 2f * 0.42f * Mathf.Sqrt(260f) * kickBackVel) * sdt;
            kickBack += kickBackVel * sdt;
            kickPitchVel += (-200f * kickPitch - 2f * 0.45f * Mathf.Sqrt(200f) * kickPitchVel) * sdt;
            kickPitch += kickPitchVel * sdt;
            slideKick = Mathf.MoveTowards(slideKick, 0f, dt * 14f);
            float pumpBefore = pumpT;
            pumpT = Mathf.MoveTowards(pumpT, 1f, dt * 2.2f);
            // the pump goes back and forward after every shot: you hear it (fourth playtest: no pump sound)
            // a rig's pump moves at its own moment in the shot clip (measured on import), the procedural pump at a quarter
            if (w.weaponClass == WeaponClass.Shotgun)
            {
                bool rigPump = rigged && rigged.slideStart > 0f;
                bool rackNow = rigPump ? rackAt > 0f && Time.time >= rackAt : pumpBefore < 0.25f && pumpT >= 0.25f;
                if (rackNow) { AudioFX.Play2D("rack", 0.8f, 1f, 0.04f); rackAt = -1f; EjectCase(true); }
            }
            cylinderAngle = Mathf.MoveTowards(cylinderAngle, cylinderTarget, dt * 900f);
            if (cylinderAngle >= 360f && cylinderTarget >= 360f) { cylinderAngle -= 360f; cylinderTarget -= 360f; }
            if (!model) return;

            float aim = Mathf.SmoothStep(0f, 1f, aimT);
            float swayM = w.IsFirearm ? mastery.SwayMultiplier(w) : 0.8f;
            if (lens) { lens.active = w.IsFirearm && rigged; lens.aim = aim; }

            Vector3 hipPos = model.hipOffset;
            Quaternion hipRot = Quaternion.Euler(model.hipEuler);
            Vector3 pos = hipPos;
            Quaternion rot = hipRot;
            if (w.IsFirearm && model.sight)
            {
                // the sight on the view axis; adsEuler lines the bore up with the view (zero for the old models)
                Quaternion adsRot = Quaternion.Euler(model.adsEuler);
                Vector3 sightLocal = model.transform.InverseTransformPoint(model.sight.position);
                Vector3 adsPos = new Vector3(0f, 0f, model.adsDistance) - adsRot * sightLocal;
                pos = Vector3.Lerp(hipPos, adsPos, aim);
                rot = Quaternion.Slerp(hipRot, adsRot, aim);
            }

            // the animated rig: idle, walk and run clips by speed (held still while aiming), and the end of a reload
            if (rigged)
            {
                float move = aim > 0.5f ? 0f : sprintT > 0.5f && rigged.hasRun ? 2f : Mathf.Max(pc.MoveAmount, DevWalk) > 0.08f ? 1f : 0f;
                rigged.SetMove(move, dt);
                rigged.aimWeight = w.IsFirearm && !reloading ? aim : 0f;     // the sights locked on the view axis
                if (!reloading) rigged.EndReload();
            }

            // sprint pose (a rig with a run clip already lowers the gun itself)
            float sprintPose = rigged ? (rigged.hasRun ? 0f : 0.6f) : 1f;
            if (w.IsFirearm) { pos += new Vector3(-0.03f, -0.04f, -0.05f) * sprintT * sprintPose; rot *= Quaternion.Euler(14f * sprintT * sprintPose, -30f * sprintT * sprintPose, 12f * sprintT * sprintPose); }
            else { pos += new Vector3(0f, -0.03f, -0.02f) * sprintT; rot *= Quaternion.Euler(-12f * sprintT, 0f, 8f * sprintT); }

            // walk bob (the rig's walk clip carries most of it)
            float t = Time.time;
            float bobAmt = Mathf.Max(pc.MoveAmount, DevWalk) * (1f - aim * 0.85f) * (pc.IsGrounded ? 1f : 0.3f) * (rigged && rigged.hasWalk ? 0.3f : 1f);
            pos += new Vector3(Mathf.Sin(t * 9f) * 0.012f, Mathf.Abs(Mathf.Cos(t * 9f)) * 0.012f, 0f) * bobAmt * 1.4f;

            // mouse sway (lower with mastery)
            sway = Vector2.Lerp(sway, Vector2.ClampMagnitude(pc.LookDelta, 6f), 1f - Mathf.Exp(-10f * dt));
            float swayScale = swayM * (1f - aim * 0.6f);
            rot *= Quaternion.Euler(sway.y * 1.2f * swayScale, -sway.x * 1.2f * swayScale, -sway.x * 0.8f * swayScale);
            pos += new Vector3(-sway.x, -sway.y, 0f) * 0.0025f * swayScale;

            // breathing; untrained hands shake more while aiming
            float breath = (0.3f + 1.4f * aim) * swayM;
            rot *= Quaternion.Euler(Mathf.Sin(t * 1.3f) * 0.35f * breath, Mathf.Cos(t * 1.05f) * 0.45f * breath, 0f);
            if (aim > 0.5f && w.IsFirearm)
            {
                float shake = (1f - mastery.T(w)) * 0.06f;
                rot *= Quaternion.Euler(Mathf.PerlinNoise(t * 7f, 0f) * shake * 10f - shake * 5f, Mathf.PerlinNoise(0f, t * 7f) * shake * 10f - shake * 5f, 0f);
            }

            // recoil kick; aimed, a third of it: the gun jumping up over the sights hid the target on every gun
            // (sixth playtest: "zooming in, the recoil shows so much you can't see ahead"). The view still climbs.
            // A rig's muzzle flips about the hand: turned about the eye, the whole gun rose across the view.
            float kickShow = Mathf.Lerp(1f, 0.35f, aim);
            Vector3 hand = rigged ? rigged.handPivot : Vector3.zero;
            pos += new Vector3(0f, 0.15f * kickBack, -kickBack) * kickShow;
            TurnAbout(ref pos, ref rot, Quaternion.Euler(-kickPitch * kickShow, 0f, 0f), hand);

            // a rig's reload clip brings the support hand up over the gun (the machine pistol's top charging handle, the
            // AK's bolt): the gun comes down and tips forward a little through the reload, as a shooter brings it into
            // the workspace below the eyes, so the hands stay in the lower part of the view (rework 2: the arms-and-lens
            // test puts no arm joint above 65% of the screen's height outside its right quarter)
            reloadDip = Mathf.MoveTowards(reloadDip, rigged && reloading && !clearingJam && !RigSwingsCylinder ? 1f : 0f, dt * 4f);
            if (reloadDip > 0f)
            {
                float k = Ease(reloadDip);
                // (11 cm: at 9 the machine pistol's support hand on the charging handle reached 64-66% of the screen's
                // height from run to run, against the test's 65%; rework 2 integration)
                pos += new Vector3(0.01f, -0.11f, 0f) * k;
                TurnAbout(ref pos, ref rot, Quaternion.Euler(12f * k, 0f, 0f), hand);
            }

            // reload: each gun goes through its own steps (ReloadPlans)
            Vector3 magOff = Vector3.zero;
            Quaternion magTurn = Quaternion.identity;
            float slideBack = 0f, swing = 0f;
            bool shellReload = reloading && !clearingJam && plan != null && plan.style == ReloadStyle.Shells;
            shellPose = Mathf.MoveTowards(shellPose, shellReload ? 1f : 0f, dt * 4f);
            if (reloading && clearingJam)
            {
                // clearing a jam: tip the gun and yank the slide, bolt or pump
                float rt = reloadTimer / Mathf.Max(0.01f, reloadDuration);
                float tilt = Mathf.Sin(rt * Mathf.PI);
                pos += new Vector3(-0.02f, -0.05f, 0.02f) * tilt;
                rot *= Quaternion.Euler(-12f * tilt, 8f * tilt, 30f * tilt);
                slideBack = tilt;
                if (model.pump) model.pump.localPosition = model.pumpRest + new Vector3(0, 0, -0.07f * tilt);
            }
            else if (reloading && plan != null && plan.style != ReloadStyle.Shells && !rigged)    // a rig's reload clip does all of it
                ReloadPose(ref pos, ref rot, out magOff, out magTurn, out slideBack, out swing);
            else if (reloading && RigSwingsCylinder)
            {
                // the revolver rig: the same steps (swing out, muzzle up to dump the empties, load, flick shut), the gun
                // turned about the hand, the crane carrying the cylinder out to the left (sixth playtest: "it reloads
                // like the pistol, a magazine out of the grip, not swinging the cylinder out")
                Vector3 dp = Vector3.zero;
                Quaternion dr = Quaternion.identity;
                ReloadPose(ref dp, ref dr, out magOff, out magTurn, out slideBack, out swing);
                pos += dp;
                TurnAbout(ref pos, ref rot, dr, hand);
                // the empties fall out of the upturned cylinder, the new rounds go in with the loader (rework 2: the
                // chambers are loaded now; they were empty bores the street showed through, eighth playtest)
                float rtv = reloadTimer / Mathf.Max(0.01f, reloadFull);
                rigged.ShowRounds(rtv < 0.24f || rtv > 0.54f);
                if (!emptiesDropped && rtv >= 0.24f && rigged.cylinder)
                {
                    // as many cases as were fired (the live rounds go back in; research P1-3)
                    emptiesDropped = true;
                    var body = pc ? pc.GetComponent<CharacterController>() : null;
                    for (int i = 0; i < Mathf.Min(6, revolverSpent); i++)
                        ShellCasing.Drop(rigged.cylinder.position + Random.insideUnitSphere * 0.01f, rigged.cylinder.rotation, body ? body.velocity : Vector3.zero);
                }
            }
            else if (rigged && rigged.rounds) rigged.ShowRounds(true);
            if (rigged && rigged.crane) rigged.PoseCylinder(swing, cylinderAngle);
            if (shellPose > 0f && plan != null && plan.style == ReloadStyle.Shells && !rigged)
            {
                // the gun rolls to show its loading port; each shell pushed home nudges it
                float k = Ease(shellPose);
                pos += plan.offset * k;
                rot *= Quaternion.Euler(plan.turn * k);
                if (shellsDone > 0)
                {
                    float j = Mathf.Exp(-Mathf.Max(0f, shellTimer) * 18f) * k;
                    pos += new Vector3(0f, 0.006f, 0.004f) * j;
                    rot *= Quaternion.Euler(-2f * j, 0f, 0f);
                }
            }
            if (model.mag)
            {
                model.mag.localPosition = model.magRest + magOff;
                model.mag.localRotation = magTurn * model.magRestRot;
            }
            if (model.slide) model.slide.localPosition = model.slideRest + new Vector3(0f, 0f, -0.028f * slideKick - (plan != null ? plan.slideTravel : 0.03f) * slideBack);
            if (model.cylinder)
            {
                // swings out to the left for the reload, spins one chamber per shot
                model.cylinder.localPosition = model.cylinderRest + new Vector3(-0.034f, -0.012f, 0f) * swing;
                model.cylinder.localRotation = Quaternion.Euler(0f, 0f, cylinderAngle - 25f * swing);
            }
            if (model.pump && !reloading)
            {
                float pt = pumpT < 1f ? Mathf.Sin(Mathf.Clamp01((pumpT - 0.25f) / 0.75f) * Mathf.PI) : 0f;
                model.pump.localPosition = model.pumpRest + new Vector3(0f, 0f, -0.08f * pt);
            }

            // melee swing
            float punchExt = 0f;
            if (swingTimer >= 0f && w.IsMelee)
            {
                float st = swingTimer / Mathf.Max(0.01f, swingDuration);
                if (w.weaponClass == WeaponClass.Unarmed)
                {
                    punchExt = st < 0.35f ? Ease(st / 0.35f) : 1f - Ease((st - 0.35f) / 0.65f);
                }
                else if (!RigSwings)                     // a rig with swing clips swings its own arms
                {
                    SwingPose(w, st, punchSide == 1, out var offs, out var r);
                    pos += offs;
                    rot = r * rot;
                }
            }

            // equip raise
            float e = Ease(equipT);
            pos += new Vector3(0f, -0.3f * (1f - e), 0f);
            rot *= Quaternion.Euler(35f * (1f - e), 0f, 0f);

            // pull back from walls so the barrel doesn't clip
            float reachLen = w.IsFirearm ? 0.95f : 0.6f;
            float target = 0f;
            if (Physics.Raycast(cam.transform.position, cam.transform.forward, out var wh, reachLen, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                target = reachLen - wh.distance;
            wallPush = Mathf.Lerp(wallPush, target, 1f - Mathf.Exp(-12f * dt));
            pos += new Vector3(0f, -wallPush * 0.3f, -wallPush * 0.6f);
            rot *= Quaternion.Euler(wallPush * 40f, 0f, 0f);

            weaponPivot.localPosition = pos;
            weaponPivot.localRotation = rot;

            // arms: the rig has its own; the procedural ones hide
            bool procArms = !rigged;
            foreach (var a in new[] { armR, armL, handR, handL })
                if (a && a.gameObject.activeSelf != procArms) a.gameObject.SetActive(procArms);
            if (!procArms) return;
            Vector3 shoulderR = new Vector3(0.24f, -0.42f, -0.02f), shoulderL = new Vector3(-0.24f, -0.42f, -0.02f);
            if (w.weaponClass == WeaponClass.Unarmed)
            {
                Vector3 baseR = new Vector3(0.2f, -0.19f, 0.46f), baseL = new Vector3(-0.2f, -0.19f, 0.46f);
                Vector3 punchTarget = new Vector3(0.02f, -0.08f, 0.72f);
                Vector3 r = punchSide == 0 ? Vector3.Lerp(baseR, punchTarget, punchExt) : baseR;
                Vector3 l = punchSide == 1 ? Vector3.Lerp(baseL, punchTarget, punchExt) : baseL;
                Vector3 bob = new Vector3(0f, Mathf.Abs(Mathf.Cos(t * 9f)) * 0.012f * bobAmt + Mathf.Sin(t * 1.3f) * 0.004f, 0f);
                r += bob + new Vector3(0, -0.2f, 0) * sprintT + new Vector3(0, -0.25f, 0) * (1f - e);
                l += bob + new Vector3(0, -0.2f, 0) * sprintT + new Vector3(0, -0.25f, 0) * (1f - e);
                PlaceArm(armR, handR, shoulderR, viewRoot.TransformPoint(r), true);
                PlaceArm(armL, handL, shoulderL, viewRoot.TransformPoint(l), true);
                handR.localScale = handL.localScale = Vector3.one * 1.05f;
            }
            else
            {
                handR.localScale = handL.localScale = Vector3.one;
                PlaceArm(armR, handR, shoulderR, model.transform.position, true);
                bool leftVisible = model.leftHand && !model.oneHanded;
                PlaceArm(armL, handL, shoulderL, leftVisible ? model.leftHand.position : Vector3.zero, leftVisible);
                if (leftVisible && !clearingJam && plan != null && (reloading || shellPose > 0f) && ReloadHand(out var handTarget, out float hk))
                    PlaceArm(armL, handL, shoulderL, Vector3.Lerp(model.leftHand.position, handTarget, hk), true);
            }
        }
    }
}
