using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace ZS
{
    /// <summary>
    /// Owns the game loop: player references, UI state, notifications, death/respawn and debug keys.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class GameManager : MonoBehaviour
    {
        public static GameManager I { get; private set; }

        [Header("Data")]
        public ItemDatabase database;
        public MasteryConfig masteryConfig;
        public LootTable zombieLoot;
        public ZombieLibrary zombieLibrary;

        [Header("Scene")]
        public PlayerController player;
        public Transform firstSpawn;
        public Transform[] spawnPoints;
        public RegionZone[] regions;
        public string wildernessName = "Wilderness";

        public PlayerController Player => player;
        /// <summary>The old outdoor start on Woodfield Street (second spawn point): dev captures and the perf probe use it.</summary>
        public Transform StreetSpawn => spawnPoints != null && spawnPoints.Length > 1 && spawnPoints[1] ? spawnPoints[1] : firstSpawn;
        public PlayerStats Stats { get; private set; }
        public Inventory Inventory { get; private set; }
        public WeaponHandler Weapons { get; private set; }
        public WeaponMastery Mastery { get; private set; }
        public PlayerSkills Skills { get; private set; }
        public PlayerInteractor Interactor { get; private set; }
        /// <summary>The fall, the grade and the hands on dying (rework 3, PLR005).</summary>
        public DeathSequence Death { get; private set; }

        bool inventoryOpen;
        public bool InventoryOpen
        {
            get => inventoryOpen;
            set
            {
                if (!value && OpenedContainer && !(OpenedContainer is CorpseLoot)) AudioFX.Play2D(ContainerSound(OpenedContainer, false), 0.6f);
                inventoryOpen = value;
                if (!value) { OpenedContainer = null; OpenedStation = null; }
            }
        }
        /// <summary>The container whose storage tab is open next to the inventory (null if none).</summary>
        public LootContainer OpenedContainer { get; private set; }
        /// <summary>The crafting station opened with E (null if none). The inventory then shows its crafting tab.</summary>
        public CraftingStation OpenedStation { get; private set; }
        /// <summary>Set by the HUD tab buttons, or when a station is opened.</summary>
        public bool CraftingTab { get; set; }

        public void OpenContainer(LootContainer c)
        {
            InventoryOpen = true;
            OpenedContainer = c;
            AudioFX.Play2D(ContainerSound(c, true), 0.7f);
        }

        /// <summary>Fridge doors, car boots, bin lids and cupboards all sound different.</summary>
        public static string ContainerSound(LootContainer c, bool open)
        {
            string n = c ? c.containerName.ToLowerInvariant() : "";
            if (c is CorpseLoot || n.Contains("body")) return "search";
            if (n.Contains("fridge") || n.Contains("freezer")) return open ? "open_fridge" : "close_fridge";
            if (n.Contains("boot") || n.Contains("trunk") || n.Contains("bin") || n.Contains("locker") || n.Contains("crate") || n.Contains("engine") || n.Contains("van"))
                return open ? "open_metal" : "close_metal";
            return open ? "open_cabinet" : "close_cabinet";
        }

        public void OpenStation(CraftingStation s)
        {
            InventoryOpen = true;
            OpenedStation = s;
            CraftingTab = true;
            AudioFX.Play2D("craft_open", 0.6f);
        }
        public bool Paused { get; set; }
        /// <summary>Title screen is up (the world is frozen behind it). Skipped in tests and dev capture runs.</summary>
        public bool InMenu { get; set; }
        public bool ShowSettings { get; set; }
        public bool ShowHelp { get; set; }
        public bool ShowFps { get; set; }
        public bool GameplayInputEnabled => !InventoryOpen && !Paused && !InMenu && Stats && !Stats.IsDead && Vehicle.Driven == null;

        public string CurrentRegion { get; private set; }
        public float RegionChangedTime { get; private set; } = -10f;
        public int Kills { get; private set; }
        public int Deaths { get; private set; }
        public float AliveTime { get; private set; }
        public float LastLifeTime { get; private set; }
        public int LastLifeKills { get; private set; }

        public class Note
        {
            public string text;
            public Color color;
            public float time;
        }
        public readonly List<Note> notes = new List<Note>();

        int lifeKills;
        float regionTimer;
        readonly Dictionary<string, float> throttle = new Dictionary<string, float>();

        void Awake()
        {
            I = this;
            Effects.Ensure();
            AudioFX.Ensure();
            // world systems live on this object so their settings show up in the inspector
            if (!GetComponent<DayNightCycle>()) gameObject.AddComponent<DayNightCycle>();
            if (!GetComponent<ZombieDirector>()) gameObject.AddComponent<ZombieDirector>();
            if (!GetComponent<CraftingSystem>()) gameObject.AddComponent<CraftingSystem>();
            if (!GetComponent<Ambience>()) gameObject.AddComponent<Ambience>();
            var cam = Camera.main;
            if (cam && !cam.GetComponent<Flashlight>()) cam.gameObject.AddComponent<Flashlight>();
            // dropped loot shouldn't get kicked around by the player or zombies
            Physics.IgnoreLayerCollision(Layers.Player, Layers.Interactable, true);
            Physics.IgnoreLayerCollision(Layers.Zombie, Layers.Interactable, true);
            // ragdolls and gibs land on the world but never trip the player or block zombies
            Physics.IgnoreLayerCollision(Layers.Ragdoll, Layers.Player, true);
            Physics.IgnoreLayerCollision(Layers.Ragdoll, Layers.Zombie, true);
            Physics.IgnoreLayerCollision(Layers.Ragdoll, Layers.Interactable, true);
            // a ragdoll's own overlapping limbs used to shove each other apart and fling the body: no self or pile collisions
            Physics.IgnoreLayerCollision(Layers.Ragdoll, Layers.Ragdoll, true);
            if (player)
            {
                Stats = player.GetComponent<PlayerStats>();
                Inventory = player.GetComponent<Inventory>();
                Weapons = player.GetComponent<WeaponHandler>();
                Mastery = player.GetComponent<WeaponMastery>();
                Skills = player.GetComponent<PlayerSkills>();
                if (!Skills) Skills = player.gameObject.AddComponent<PlayerSkills>();
                Interactor = player.GetComponent<PlayerInteractor>();
                if (Mastery && masteryConfig) Mastery.config = masteryConfig;
                Death = player.GetComponent<DeathSequence>();
                if (!Death) Death = player.gameObject.AddComponent<DeathSequence>();
            }
        }

        void Start()
        {
            if (Stats) Stats.Died += OnPlayerDied;
            if (player && firstSpawn) player.Teleport(firstSpawn.position, firstSpawn.eulerAngles.y);
            Notify("The safehouse won't feed you for long. F1 shows the controls.", UIStyles.Yellow);
            GameSettings.Apply();
            // (Shader.WarmupAllShaders would be the obvious thing here, but in Unity 6.5 with URP it trips an engine
            // assertion about keyword spaces, so shaders are left to compile on first use.)
            InMenu = !Application.isBatchMode && !DevAutoShot.Requested && !DevPerfProbe.Requested && !System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-skipmenu");
            if (!Application.isBatchMode) gameObject.AddComponent<HitchLog>();
            if (DevAutoShot.Requested) gameObject.AddComponent<DevAutoShot>();
            if (DevPerfProbe.Requested) gameObject.AddComponent<DevPerfProbe>();
        }

        void OnDestroy()
        {
            if (I == this) I = null;
        }

        // ------------------------------------------------------------------ notifications
        public static void Notify(string text, Color color)
        {
            if (!I) { Debug.Log(text); return; }
            I.notes.Add(new Note { text = text, color = color, time = Time.time });
            if (I.notes.Count > 7) I.notes.RemoveAt(0);
        }

        /// <summary>Like Notify, but the same message shows at most every 2 seconds.</summary>
        public static void NotifyThrottled(string text, Color color)
        {
            if (!I) return;
            if (I.throttle.TryGetValue(text, out float t) && Time.time - t < 2f) return;
            I.throttle[text] = Time.time;
            Notify(text, color);
        }

        // XP gains and level-ups are deliberately silent: the mastery tag at the bottom right is the only feedback.

        // ------------------------------------------------------------------ loop
        void Update()
        {
            var kb = Keyboard.current;
            if (Stats && !Stats.IsDead) AliveTime += Time.deltaTime;

            if (kb != null)
            {
                if ((kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame) && Stats && !Stats.IsDead && !Paused && !InMenu)
                {
                    InventoryOpen = !InventoryOpen;
                    if (InventoryOpen) CraftingTab = false;
                    AudioFX.Play2D("ui_click", 0.5f);
                }
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    if (ShowSettings) ShowSettings = false;
                    else if (InMenu) { }
                    else if (InventoryOpen) InventoryOpen = false;
                    else if (ShowHelp) ShowHelp = false;
                    else if (PlacementController.Active) PlacementController.I.Cancel();
                    else if (Stats && !Stats.IsDead) Paused = !Paused;
                }
                if (kb.f1Key.wasPressedThisFrame) ShowHelp = !ShowHelp;
                if (kb.f7Key.wasPressedThisFrame) ShowFps = !ShowFps;
                if (GameplayInputEnabled) DebugKeys(kb);
            }

            // walking away (or the container vanishing) closes its tab
            if ((object)OpenedContainer != null && (OpenedContainer == null || Vector3.Distance(OpenedContainer.transform.position, player.transform.position) > 4f))
                InventoryOpen = false;
            if ((object)OpenedStation != null && (OpenedStation == null || Vector3.Distance(OpenedStation.transform.position, player.transform.position) > OpenedStation.Reach + 1f))
                InventoryOpen = false;

            DevOptions.Tick(Weapons);
            // dead: the cursor comes back with the death screen, not while the body falls
            bool cursorFree = InventoryOpen || Paused || InMenu || (Stats && Stats.IsDead && (!Death || Death.Elapsed >= DeathSequence.ScreenDelay));
            Cursor.lockState = cursorFree ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = cursorFree;
            Time.timeScale = Paused || InMenu ? 0f : 1f;
            // freeze every world sound with the game (menu music and UI clicks opt out with ignoreListenerPause)
            AudioListener.pause = Paused || InMenu;

            regionTimer -= Time.unscaledDeltaTime;
            if (regionTimer <= 0f && player)
            {
                regionTimer = 0.5f;
                UpdateRegion();
            }
        }

        void UpdateRegion()
        {
            RegionZone best = null;
            if (regions != null)
                foreach (var r in regions)
                {
                    if (!r || !r.Contains(player.transform.position)) continue;
                    if (best == null || r.priority > best.priority || (r.priority == best.priority && r.radius < best.radius)) best = r;
                }
            string name = best ? best.regionName : wildernessName;
            if (name != CurrentRegion)
            {
                CurrentRegion = name;
                RegionChangedTime = Time.time;
            }
        }

        // ------------------------------------------------------------------ death / respawn
        public void OnZombieKilled(Zombie z, in DamageInfo info)
        {
            Kills++;
            lifeKills++;
            if (Skills) Skills.AddXp(Progression.KillXp(z));
        }

        /// <summary>The bag left where the player last died (rework 2), or null.</summary>
        public DeathStash LastStash { get; private set; }

        void OnPlayerDied()
        {
            Deaths++;
            if (Skills) Skills.OnDied();
            LastLifeTime = AliveTime;
            LastLifeKills = lifeKills;
            InventoryOpen = false;
            if (Vehicle.Driven) Vehicle.Driven.Exit();
            // rework 3 (PLR005): this used to draw the fists into the dead hands ("nothing equipped" is the fists);
            // WeaponHandler.Equip now only empties the hands while dead, and the death sequence hides them and falls
            Weapons.Equip(-1);
            if (Death) Death.Begin();
            // rework 2 corpse run: everything goes into one bag where you fell, instead of rolling over the street.
            // Story keeps the quick slots (master plan SUR8).
            ItemStack[] kept = null;
            if (SurvivalRules.Death == DeathRule.CorpseRunKeepHotbar)
            {
                kept = new ItemStack[Inventory.HotbarSize];
                for (int i = 0; i < kept.Length; i++) { kept[i] = Inventory.Get(i); Inventory.slots[i] = null; }
            }
            LastStash = DeathStash.Create(player.transform.position, Inventory.TakeAll(), Stats.CauseOfDeath, Stats.Turned);
            if (kept != null) { for (int i = 0; i < kept.Length; i++) Inventory.slots[i] = kept[i]; Inventory.NotifyChanged(); }
            // a death never costs weapon mastery any more (WorldRules.masteryLossOnDeath, it lost 10% before); one life starts over
            if (SurvivalRules.Death == DeathRule.OneLife) { Mastery.ResetAll(); Stats.ClearRestPoint(); }
            else if (WorldRules.Active.masteryLossOnDeath) Mastery.ApplyDeathPenalty();
            AudioFX.Play2D("zombie_die", 0.5f, 0.6f);
        }

        public void Respawn()
        {
            Stats.ResetForRespawn();
            if (Death) Death.End();     // the camera back on the body, the grade off, empty hands drawn
            AliveTime = 0f;
            lifeKills = 0;
            // rework 2: you wake where you last slept (a sleeping bag, or beside the car you slept in); the safehouse
            // otherwise (the other spawn points are kept for co-op later)
            var rest = Stats.LastRest;
            if (rest.set && RespawnAt(rest, out Vector3 at, out float yaw))
            {
                player.Teleport(at, yaw);
                Notify(rest.car ? "You come round by the car. Your things are where you fell." : "You come round where you last slept. Your things are where you fell.", UIStyles.Muted);
                return;
            }
            Transform sp = firstSpawn ? firstSpawn : spawnPoints != null && spawnPoints.Length > 0 ? spawnPoints[0] : null;
            if (sp) player.Teleport(sp.position, sp.eulerAngles.y);
            Notify(SurvivalRules.Death == DeathRule.OneLife ? "One life: someone new walks out of the safehouse. The last one's things are where they fell."
                                                             : "You come round in the safehouse. Your things are where you fell.", UIStyles.Muted);
        }

        /// <summary>A free spot to wake at for a rest point: beside its car if it was one, on the navmesh.</summary>
        static bool RespawnAt(RestPoint rest, out Vector3 at, out float yaw)
        {
            at = rest.position; yaw = rest.yaw;
            if (rest.car)
            {
                var t = rest.car.transform;
                at = t.position - t.right * 2.2f;
                yaw = t.eulerAngles.y;
            }
            if (NavMesh.SamplePosition(at, out var hit, 4f, NavMesh.AllAreas)) { at = hit.position + Vector3.up * 0.05f; return true; }
            return !rest.car;
        }

        // ------------------------------------------------------------------ debug
        void DebugKeys(Keyboard kb)
        {
            if (kb.f2Key.wasPressedThisFrame)
            {
                var w = Weapons.Current;
                Mastery.GetProgress(w, out int lvl, out int into, out int need);
                if (lvl < Mastery.config.maxLevel) Mastery.AddXp(w, need - into, "Debug");
            }
            if (kb.f3Key.wasPressedThisFrame) DebugSpawnZombies(4);
            if (kb.f4Key.wasPressedThisFrame) GiveTestKit();
            // F5 god mode; Shift+F5 infinite ammo (rework 3, PLR006). The HUD's top-left corner shows what is on.
            if (kb.f5Key.wasPressedThisFrame && kb.shiftKey.isPressed) DevOptions.ToggleInfiniteAmmo();
            else if (kb.f5Key.wasPressedThisFrame)
            {
                Stats.GodMode = !Stats.GodMode;
                Notify("God mode " + (Stats.GodMode ? "ON" : "OFF"), UIStyles.Orange);
            }
            if (kb.f6Key.wasPressedThisFrame)
            {
                Stats.ResetStats();
                Stats.hunger = Stats.thirst = 100f;
                Notify("Stats refilled", UIStyles.Orange);
            }
            if (kb.f9Key.wasPressedThisFrame)
            {
                Mastery.ResetAll();
                Notify("All weapon mastery reset", UIStyles.Orange);
            }
            if (kb.f8Key.wasPressedThisFrame && DayNightCycle.I)
            {
                DayNightCycle.I.SetHour(DayNightCycle.I.Hour + 2f);
                Notify("Time +2h: " + DayNightCycle.I.ClockText(), UIStyles.Orange);
            }
            if (kb.f11Key.wasPressedThisFrame || kb.vKey.wasPressedThisFrame)   // V like most games; F11 kept
            {
                player.Noclip = !player.Noclip;
                Notify("Noclip " + (player.Noclip ? "ON  (WASD fly, Space up, Ctrl down, Shift fast)" : "OFF"), UIStyles.Orange);
            }
            if (kb.f10Key.wasPressedThisFrame && ZombieDirector.I)
            {
                if (kb.shiftKey.isPressed) { ZombieDirector.I.StartHordeNight(Mathf.Max(1, ZombieDirector.I.HordeNightNumber + 1)); ZombieDirector.I.SpawnWave(player.transform.position); Notify("Horde night started (Shift+F10)", UIStyles.Orange); }
                else Notify(ZombieDirector.I.StartRush(player.transform.position) ? "Rush called (F10)" : "A rush is already coming", UIStyles.Orange);
            }
            if (kb.f12Key.wasPressedThisFrame && DayNightCycle.I)
            {
                DayNightCycle.I.SetDay(DayNightCycle.I.Day + 1);
                Notify($"Day {DayNightCycle.I.Day} (F12)", UIStyles.Orange);
            }
        }

        public void DebugSpawnZombies(int count)
        {
            var t = player.transform;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = t.position + t.forward * Random.Range(14f, 22f) + t.right * Random.Range(-8f, 8f);
                if (NavMesh.SamplePosition(p, out var hit, 6f, NavMesh.AllAreas))
                {
                    // F3 cycles through every type so each one can be looked at
                    var all = (ZombieVariant[])System.Enum.GetValues(typeof(ZombieVariant));
                    var v = Random.value < 0.4f ? ZombieVariant.Walker : all[Random.Range(0, all.Length)];
                    Zombie.Spawn(v, hit.position, Quaternion.LookRotation(-t.forward), null);
                }
            }
            Notify($"Spawned {count} zombies", UIStyles.Orange);
        }

        public void GiveTestKit()
        {
            if (!database) return;
            var pack = database.Get<BackpackDefinition>("rucksack_military");
            if (pack && (!Inventory.backpack || Inventory.backpack.extraSlots < pack.extraSlots)) Inventory.backpack = pack;
            foreach (var w in database.Weapons)
            {
                if (w == database.fists) continue;
                var s = new ItemStack(w) { durability = 1f, ammo = w.IsFirearm ? w.magSize : 0 };
                Inventory.TryAdd(s);
            }
            foreach (var id in new[] { "ammo_9mm", "ammo_357", "ammo_50ae", "ammo_762", "ammo_12g" })
            {
                var a = database.Get(id);
                if (a) Inventory.TryAdd(new ItemStack(a, a.maxStack));
            }
            foreach (var id in new[] { "mod_reddot", "mod_suppressor", "mod_compensator", "mod_extmag", "mod_nails", "mod_grip", "mod_light", "weapon_parts", "duct_tape", "medkit", "bandage", "fuel_can", "engine_parts",
                                       "antiseptic", "splint", "antibiotics", "sleeping_bag", "flashlight" })
            {
                var d = database.Get(id);
                if (d) Inventory.TryAdd(new ItemStack(d, Mathf.Min(3, d.maxStack)));
            }
            Inventory.NotifyChanged();
            Notify("Test kit added (F4)", UIStyles.Orange);
        }
    }
}
