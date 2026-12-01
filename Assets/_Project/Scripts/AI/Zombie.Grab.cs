using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ZS
{
    /// <summary>
    /// The player held by zombies (rework 2; research "Project Zomboid zombie AI, senses and hordes" §5 and spec 10):
    ///  - an ordinary zombie's attack is a lunge and a grab: a scratch on contact, then it holds you (you can barely
    ///    move) and bites when the escape window runs out (1.3 s from the front, 0.75 s from behind);
    ///  - break free with a shove (Space while held, or <see cref="Shove"/> from the melee code), a melee hit on the one
    ///    holding you, or by killing it; a shoved zombie stumbles back or falls;
    ///  - three or more holding you from at least two sides drag you down (heavy damage and bleeding; Project Zomboid's
    ///    drag-down is death, here it is near it).
    /// The HUD can read <see cref="Grabbed"/> and <see cref="EscapeLeft"/> to show the shove prompt.
    /// </summary>
    public static class PlayerGrab
    {
        public static readonly List<Zombie> Holders = new List<Zombie>(4);
        public static bool Grabbed => Holders.Count > 0;
        /// <summary>Space is the shove while held (and in the frame it frees you), not a jump.</summary>
        public static bool BlocksJump => Grabbed || Time.time - LastShove < 0.15f;
        /// <summary>0..1 of the escape window left on the soonest bite (1 = just grabbed, 0 = not held).</summary>
        public static float EscapeLeft
        {
            get
            {
                if (Holders.Count == 0) return 0f;
                float left = 1f;
                foreach (var z in Holders) if (z) left = Mathf.Min(left, z.GrabLeft);
                return left;
            }
        }
        public static int Grabs { get; private set; }
        public static int Escapes { get; private set; }
        public static int Bites { get; private set; }
        public static int DragDowns { get; private set; }
        public static float LastShove { get; private set; } = -10f;

        /// <summary>Shoves have a short recovery (Left 4 Dead's shove fatigue counts shoves only).</summary>
        public static float ShoveCooldown = 0.55f;
        public static bool DragDownEnabled = true;
        public static int DragDownHolders = 3;
        public static float DragDownDamage = 60f;

        public static void ResetCounters() { Grabs = Escapes = Bites = DragDowns = 0; Holders.Clear(); LastShove = -10f; lastDragDown = -100f; }

        internal static void Add(Zombie z) { if (!Holders.Contains(z)) { Holders.Add(z); Grabs++; } }
        internal static void Remove(Zombie z) => Holders.Remove(z);
        internal static void Bit() => Bites++;

        /// <summary>
        /// The player shoves: every zombie holding them, and any other in a 70-degree cone within 1.8 m, is pushed off.
        /// For the melee stream: call this from its shove. False while the shove is recovering.
        /// </summary>
        public static bool Shove()
        {
            var gm = GameManager.I;
            if (!gm || !gm.Player || Time.time - LastShove < ShoveCooldown) return false;
            LastShove = Time.time;
            var pt = gm.Player.transform;
            Vector3 fwd = gm.Player.cam ? gm.Player.cam.transform.forward : pt.forward; fwd.y = 0f; fwd.Normalize();
            int pushed = 0;
            bool wasHeld = Grabbed;
            for (int i = Holders.Count - 1; i >= 0; i--)
            {
                var z = Holders[i];
                if (z) { z.ShovedOff(z.transform.position - pt.position); pushed++; }
            }
            Holders.Clear();
            foreach (var z in Zombie.All)
            {
                if (!z || z.IsDead || z.CurrentState == Zombie.State.Stagger) continue;
                Vector3 to = z.transform.position - pt.position; to.y = 0f;
                if (to.sqrMagnitude > 1.8f * 1.8f || Vector3.Angle(fwd, to) > 35f) continue;
                z.ShovedOff(to);
                pushed++;
            }
            if (wasHeld) Escapes++;
            ZombieSounds.Play2D("player_shove", "punch", 0.9f, 0.85f);
            return pushed > 0 || wasHeld;
        }

        static readonly Unity.Profiling.ProfilerMarker Marker = new Unity.Profiling.ProfilerMarker("ZS.PlayerGrab");

        /// <summary>Once a frame (HordeCrowd): input, the hold on the player, the drag-down.</summary>
        internal static void Tick()
        {
            using (Marker.Auto())
            {
                for (int i = Holders.Count - 1; i >= 0; i--)
                    if (!Holders[i] || Holders[i].IsDead || Holders[i].CurrentState != Zombie.State.Grab) Holders.RemoveAt(i);
                if (!Grabbed) return;
                var gm = GameManager.I;
                if (!gm || !gm.Player) return;
                // held: you can barely move, and Space shoves
                gm.Player.Slow(0.12f, 0.15f);
                var kb = Keyboard.current;
                bool input = gm.GameplayInputEnabled;
                if (input && kb != null && kb.spaceKey.wasPressedThisFrame) { Shove(); return; }
                if (DragDownEnabled && Holders.Count >= DragDownHolders && Time.time - lastDragDown > 6f && Sides(gm.Player.transform) >= 2) DragDown(gm);
            }
        }

        /// <summary>How many of the four sides round the player (front, right, back, left) hold a zombie.</summary>
        static int Sides(Transform pt)
        {
            int mask = 0;
            Vector3 f = pt.forward; f.y = 0f;
            foreach (var z in Holders)
            {
                Vector3 to = z.transform.position - pt.position; to.y = 0f;
                float a = Vector3.SignedAngle(f, to, Vector3.up);
                int q = Mathf.FloorToInt(Mathf.Repeat(a + 45f, 360f) / 90f);
                mask |= 1 << q;
            }
            int n = 0;
            for (int i = 0; i < 4; i++) if ((mask & (1 << i)) != 0) n++;
            return n;
        }

        static float lastDragDown = -100f;

        static void DragDown(GameManager gm)
        {
            DragDowns++;
            lastDragDown = Time.time;
            Vector3 p = gm.Player.transform.position;
            if (gm.Stats) gm.Stats.TakeDamage(DragDownDamage, p, 1f);
            gm.Player.Punch(Random.value < 0.5f ? -14f : 14f);
            ZombieSounds.Play2D("player_dragdown", "hurt", 1f, 0.8f);
            ZombieDirector.I?.OnPlayerHurt(DragDownDamage);
            // they tear at you, then you kick free (they are left sprawled round you)
            for (int i = Holders.Count - 1; i >= 0; i--) if (Holders[i]) Holders[i].ShovedOff(Holders[i].transform.position - p, true);
            Holders.Clear();
        }
    }

    public partial class Zombie
    {
        [Header("Grab (rework 2)")]
        [Tooltip("Its attack is a lunge and a grab, then a bite (ordinary zombies); off: it strikes (brutes, giants, hounds)")]
        public bool grabs = true;
        [Tooltip("Seconds from the grab to the bite when it holds you from the front (from behind it is faster)")]
        public float grabHold = 1.3f;

        float grabStart, grabUntil;
        bool grabFromBehind;
        /// <summary>0..1 of this zombie's escape window left.</summary>
        public float GrabLeft => CurrentState == State.Grab ? Mathf.Clamp01((grabUntil - Time.time) / Mathf.Max(0.01f, grabUntil - grabStart)) : 0f;
        public int GrabsMade { get; private set; }
        public int BitesMade { get; private set; }

        /// <summary>Does this one grab (an ordinary zombie, a crawler at your ankles) or strike (brutes, giants, hounds)?</summary>
        bool WillGrab()
        {
            if (!grabs || isBoss || Vehicle.Driven) return false;
            if (variant == ZombieVariant.Brute || variant == ZombieVariant.Giant || variant == ZombieVariant.Hound) return false;
            if (variant == ZombieVariant.Runner) return Random.value < 0.5f;       // runners claw as often as they grab
            return PlayerGrab.Holders.Count < 4;
        }

        /// <summary>The moment a swing lands: an ordinary zombie on foot grabs. False: the strike (UpdateAttack) follows.</summary>
        bool LandsAsGrab()
        {
            if (!player || !playerStats || playerStats.IsDead || Vehicle.Driven) return false;
            float d = FlatDistance(player.position);
            Vector3 to = player.position - transform.position; to.y = 0f;
            if (d <= attackRange + 0.6f && Vector3.Angle(transform.forward, to) < 80f && HasLineOfSight(1.2f) && WillGrab())
            {
                BeginGrab();
                return true;
            }
            return false;
        }

        void BeginGrab()
        {
            CurrentState = State.Grab;
            AttackAnim = -1f;
            GrabsMade++;
            Vector3 to = transform.position - player.position; to.y = 0f;
            Vector3 pf = player.forward; pf.y = 0f;
            grabFromBehind = Vector3.Angle(pf, to) > 110f;
            grabStart = Time.time;
            grabUntil = Time.time + (grabFromBehind ? grabHold * 0.58f : grabHold);
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            PlayerGrab.Add(this);
            // a scratch as it gets hold of you
            playerStats.TakeDamage(damage * 0.3f, transform.position, bleedChance * 0.5f);
            ZombieSounds.Play("zombie_grab", "hit_flesh", player.position + Vector3.up * 1.1f, 0.8f, 0.8f, 20f);
            ZombieDirector.I?.OnPlayerHurt(damage * 0.3f);
        }

        void UpdateGrab(float dt)
        {
            if (!player || playerStats == null || playerStats.IsDead || Vehicle.Driven) { ReleaseGrab(); StartChase(); return; }
            Vector3 to = player.position - transform.position; to.y = 0f;
            float d = to.magnitude;
            if (d > 2.2f) { ReleaseGrab(); StartChase(); return; }       // you got away (or were thrown clear)
            if (to.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), 1f - Mathf.Exp(-12f * dt));
            // it pulls itself in to arm's length
            if (d > 0.8f && agent.isOnNavMesh)
            {
                Vector3 step = to / d * Mathf.Min(d - 0.8f, 2f * dt);
                if (!CrowdsAnother(step)) agent.Move(step);
            }
            if (Time.time >= grabUntil)
            {
                // the bite
                BitesMade++;
                PlayerGrab.Bit();
                playerStats.TakeDamage(damage * (grabFromBehind ? 1.6f : 1.3f), transform.position, Mathf.Clamp01(bleedChance * 2.5f));
                ZombieSounds.Play("zombie_bite", "hit_flesh", player.position + Vector3.up * 1.4f, 1f, 0.75f, 20f);
                ZombieDirector.I?.OnPlayerHurt(damage * 1.3f);
                ReleaseGrab();
                nextAttackTime = Time.time + attackCooldown + 0.4f;
                StartChase();
            }
        }

        /// <summary>
        /// Would this step (agent.Move, which skips the agents' avoidance: the lunge and the pull-in of a grab) bring it
        /// within 0.6 m of another zombie? Stepping apart is always allowed.
        /// </summary>
        bool CrowdsAnother(Vector3 step)
        {
            Vector3 pos = transform.position, next = pos + step;
            foreach (var o in All)
            {
                if (!o || o == this || o.IsDead) continue;
                Vector3 a = o.transform.position - next; a.y = 0f;
                if (a.sqrMagnitude >= 0.36f) continue;
                Vector3 b = o.transform.position - pos; b.y = 0f;
                if (a.sqrMagnitude < b.sqrMagnitude) return true;
            }
            return false;
        }

        void ReleaseGrab()
        {
            PlayerGrab.Remove(this);
            if (CurrentState == State.Grab) CurrentState = State.Chase;
            if (agent && agent.isOnNavMesh) agent.isStopped = false;
        }

        /// <summary>
        /// Pushed off by the player (a shove while held, or a shove into a crowd): it stumbles back a step, or falls if it
        /// can (a dragged-down crowd always tries to fall back). Brutes and giants only rock back.
        /// </summary>
        public void ShovedOff(Vector3 away, bool hard = false)
        {
            if (IsDead) return;
            if (CurrentState == State.Grab) ReleaseGrab();
            away.y = 0f;
            if (away.sqrMagnitude < 1e-4f) away = -transform.forward;
            if ((hard || Random.value < 0.35f) && Knockdown(away, 1f)) return;
            if (!agent.isOnNavMesh) return;
            ClearIdleAct();
            CurrentState = State.Stagger;
            KnockedDown = false;
            stateTimer = staggerResist >= 1f ? 0.35f : 0.65f;
            StaggerAnim = 1f;
            knockVel = away.normalized * (staggerResist >= 1f ? 1.2f : 3.2f);
            agent.isStopped = true;
            AttackAnim = -1f;
            nextAttackTime = Mathf.Max(nextAttackTime, Time.time + 1.2f);
        }
    }
}
