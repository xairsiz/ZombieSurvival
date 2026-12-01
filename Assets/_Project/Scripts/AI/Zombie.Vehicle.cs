using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ZS
{
    /// <summary>Which place on a car a zombie wants (ZOM4).</summary>
    public enum CarSlotWish { NearestToPlayer, Bonnet }

    /// <summary>One blow on a car, with the numbers for its type (ZOM4); the vehicles stream turns it into glass and body damage.</summary>
    public struct CarBlow
    {
        /// <summary>Damage to the glass of the panel it stands at (walker 6 ± 2, runner 4 ± 2, brute 18 ± 4, giant 60).</summary>
        public float glass;
        /// <summary>Body condition lost, 0..1 (giant 0.08; others leave it to the vehicles stream's rules).</summary>
        public float condition;
        /// <summary>A brute's blows add up to forcing a door (after 200).</summary>
        public float doorForce;
        /// <summary>Degrees the car rocks (brute 2-3).</summary>
        public float rockDegrees;
        /// <summary>The giant's third punch shoves the car (1.5 m, 20 degrees of yaw: scripted by the vehicles stream).</summary>
        public bool shove;
        /// <summary>Where it hit from (the zombie's stand point) and the slot it holds.</summary>
        public Vector3 from;
        public int slot;
        /// <summary>The zombie's own attack damage, for code that only has Vehicle.TakeHit.</summary>
        public float damage;
    }

    /// <summary>
    /// The car side of a siege (hull, slots, push-out, glass, exposure). The vehicles stream owns it and plugs its
    /// VehicleZombies in here (Zombie.CarSiege); until it does, a simple built-in one puts eight places round the
    /// driven car and passes the blows to Vehicle.TakeHit.
    /// </summary>
    public interface ICarSiege
    {
        /// <summary>The car this zombie should besiege for the player now, or null.</summary>
        Vehicle CarFor(Zombie z);
        /// <summary>Claims (or keeps) a place on the car: where to stand and what to face. False: none free (it waits close by).</summary>
        bool Claim(Zombie z, Vehicle car, CarSlotWish wish, out int slot, out Vector3 stand, out Vector3 face);
        void Release(Zombie z, Vehicle car);
        /// <summary>A blow lands.</summary>
        void Strike(Zombie z, Vehicle car, in CarBlow blow);
    }

    /// <summary>
    /// Rework 2, ZOM4: zombies at a car (Project Zomboid: they thump the panel where you are visible instead of clipping
    /// into the body). The `ThumpVehicle` state is entered when the zombie is after the player who sits in a car that is
    /// within 20 m and in sight, or that has stood still within 30 m for 3 s (sound alone sends it to where the noise was
    /// made, not to the car). It walks to a place round the car, faces it and strikes on its type's cadence:
    ///  - walker 6 ± 2 glass every 1.2-1.8 s; runner 4 ± 2; blind as a walker but it wants the bonnet while the engine runs;
    ///  - brute 18 ± 4, its blows force a door after 200, the car rocks 2-3 degrees;
    ///  - giant 60 glass and 8% condition, every third punch shoves the car (scripted by the vehicles stream);
    ///  - crawlers take no place: they lie in wait at the side of a parked car and grab an ankle when you get out there;
    ///  - hounds (dormant, off in Early Access) only bite through open or broken glass (the vehicles stream decides).
    /// A car that drives off is followed, not held; when the player gets out the siege ends and the chase goes on.
    /// </summary>
    public partial class Zombie
    {
        /// <summary>The vehicles stream's siege (VehicleZombies). Null: the built-in fallback.</summary>
        public static ICarSiege CarSiege;
        /// <summary>
        /// Without a CarSiege, use the built-in eight places round the car (true), or leave cars to the chase and strike
        /// hooks the vehicles stream put in the Chase and Attack states (false).
        /// </summary>
        public static bool BuiltInCarSiege = true;
        static SimpleCarSiege fallbackSiege;
        static ICarSiege Siege => CarSiege ?? (fallbackSiege ??= new SimpleCarSiege());

        Vehicle siegeCar;
        int siegeSlot = -1;
        Vector3 siegeStand, siegeFace;
        bool siegeArrived;
        float nextCarBlow, carStillSince = -1f, carBlowSoundAt = -1f;
        public Vehicle SiegeCar => siegeCar;
        public int CarBlows { get; private set; }

        /// <summary>The blow for its type (ZOM4).</summary>
        public CarBlow CarBlowFor()
        {
            var b = new CarBlow { from = transform.position, slot = siegeSlot, damage = damage };
            switch (variant)
            {
                case ZombieVariant.Runner: b.glass = 4f + Random.Range(-2f, 2f); break;
                case ZombieVariant.Brute: b.glass = 18f + Random.Range(-4f, 4f); b.doorForce = b.glass; b.rockDegrees = Random.Range(2f, 3f); break;
                case ZombieVariant.Giant: b.glass = 60f; b.condition = 0.08f; b.shove = (CarBlows + 1) % 3 == 0; b.rockDegrees = 4f; break;
                case ZombieVariant.Hound: b.glass = 2f; break;
                default: b.glass = 6f + Random.Range(-2f, 2f); break;
            }
            if (ArmsLost >= 1) b.glass *= ArmsLost >= 2 ? 0.3f : 0.6f;
            if (isBoss) { b.glass *= 1.5f; b.condition *= 1.5f; }
            return b;
        }

        float CarCadence => variant == ZombieVariant.Giant ? Random.Range(2.0f, 2.6f) : Random.Range(1.2f, 1.8f);

        /// <summary>From Think: the player is in a car; does this zombie go and besiege it?</summary>
        bool ConsiderSiege(bool sees)
        {
            if (CarSiege == null && !BuiltInCarSiege) return false;
            var car = Siege.CarFor(this);
            if (!car || Legless && variant != ZombieVariant.Crawler) { carStillSince = -1f; return false; }
            Vector3 c = car.transform.position;
            float d = FlatDistance(c);
            bool still = car.Velocity.magnitude < 0.5f;
            if (still) { if (carStillSince < 0f) carStillSince = Time.time; }
            else carStillSince = -1f;
            bool go = (d < 20f && (sees || HasLineOfSight(1.2f))) || (still && d < 30f && Time.time - carStillSince >= 3f);
            if (!go) return false;
            StartSiege(car);
            return true;
        }

        void StartSiege(Vehicle car)
        {
            ClearIdleAct();
            ClearSlot();
            if (CurrentState == State.Thump) EndThump(false);
            Searching = false;
            CurrentState = State.ThumpVehicle;
            siegeCar = car;
            siegeSlot = -1;
            siegeArrived = false;
            nextCarBlow = Time.time + Random.Range(0.2f, 0.8f);
            if (agent.isOnNavMesh) { agent.isStopped = false; agent.speed = ChaseSpeedNow * limp; }
        }

        void EndSiege()
        {
            if (siegeCar) Siege.Release(this, siegeCar);
            siegeCar = null;
            siegeSlot = -1;
            Banging = false;
            carBlowSoundAt = -1f;
            Precise(false);
            if (CurrentState == State.ThumpVehicle) CurrentState = State.Chase;
            if (agent && agent.isOnNavMesh) agent.isStopped = false;
        }

        void UpdateSiege(float dt)
        {
            if (!siegeCar || !player) { EndSiege(); StartChase(); return; }
            // you got out: after you
            if (Vehicle.Driven != siegeCar)
            {
                bool crawlerAtTheDoor = (variant == ZombieVariant.Crawler || Legless) && FlatDistance(player.position) < 2.2f;
                EndSiege();
                if (crawlerAtTheDoor && !playerStats.IsDead) { StartAttack(); return; }     // the ankle grab
                StartChase();
                return;
            }
            // it drives off: follow it, no blows
            if (siegeCar.Velocity.magnitude > 2f)
            {
                if (siegeSlot >= 0) { Siege.Release(this, siegeCar); siegeSlot = -1; }
                siegeArrived = false;
                Banging = false;
                if (agent.isOnNavMesh) { agent.isStopped = false; agent.speed = ChaseSpeedNow * limp; agent.SetDestination(siegeCar.transform.position); }
                if (FlatDistance(siegeCar.transform.position) > 40f) { EndSiege(); Investigate(siegeCar.transform.position, true); }
                return;
            }
            // a place round the car (crawlers lie in wait at the side, they take none)
            var wish = variant == ZombieVariant.Blind && siegeCar.Rpm > 100f ? CarSlotWish.Bonnet : CarSlotWish.NearestToPlayer;
            if (siegeSlot < 0)
            {
                if (!Siege.Claim(this, siegeCar, wish, out siegeSlot, out siegeStand, out siegeFace))
                {
                    // no place free: wait a step back from the car, facing it
                    siegeSlot = -1;
                    Vector3 away = transform.position - siegeCar.transform.position; away.y = 0f;
                    Vector3 wait = siegeCar.transform.position + away.normalized * (siegeCar.halfExtents.magnitude + 1.4f);
                    if (agent.isOnNavMesh && NavMesh.SamplePosition(wait, out var wh, 2f, NavMesh.AllAreas)) agent.SetDestination(wh.position);
                    return;
                }
                siegeArrived = false;
                Precise(true);
                if (agent.isOnNavMesh) { agent.isStopped = false; agent.SetDestination(siegeStand); }
            }
            if (!siegeArrived)
            {
                if (agent.pathPending) return;
                float left = FlatDistance(siegeStand);
                // there, or as near as the hull lets it get (stopped within 1.2 m of the place)
                if (left > 0.45f && !(left < 1.2f && (!agent.hasPath || agent.remainingDistance < 0.3f || agent.velocity.sqrMagnitude < 0.0025f))) return;
                siegeArrived = true;
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
            Vector3 f = siegeFace - transform.position; f.y = 0f;
            if (f.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(f), 1f - Mathf.Exp(-8f * dt));
            if (variant == ZombieVariant.Crawler || Legless) return;          // lying in wait at the door
            if (Time.time >= nextCarBlow)
            {
                nextCarBlow = Time.time + CarCadence;
                Banging = true;
                Bangs++;                                  // the Animator plays a blow
                carBlowSoundAt = Time.time + 0.38f;
            }
            if (carBlowSoundAt > 0f && Time.time >= carBlowSoundAt)
            {
                carBlowSoundAt = -1f;
                CarBlows++;
                var blow = CarBlowFor();
                Siege.Strike(this, siegeCar, blow);
                ZombieSounds.Play("zombie_thump_car", "impact_metal", siegeFace, 0.9f, Random.Range(0.85f, 1.05f), Thumpable.ThumpNoise);
                NoiseSystem.Emit(siegeFace, Thumpable.ThumpNoise, NoiseKind.Thump, Thumpable.ThumpNoise, true);
                ZombieDirector.I?.OnPlayerHurt(blow.glass * 0.3f);
            }
        }
    }

    /// <summary>
    /// The built-in siege until the vehicles stream's VehicleZombies replaces it: eight places 0.45 m outside the car's
    /// box (two per side, two at the bonnet, two at the boot); a zombie takes the free one nearest the driver's seat
    /// (or the bonnet if it wants it); blows go to Vehicle.TakeHit.
    /// </summary>
    public class SimpleCarSiege : ICarSiege
    {
        readonly Dictionary<Vehicle, Zombie[]> held = new Dictionary<Vehicle, Zombie[]>();

        public Vehicle CarFor(Zombie z) => Vehicle.Driven;

        static Vector3 Local(Vehicle car, int i)
        {
            Vector3 h = car.halfExtents;
            float sx = h.x + 0.45f, sz = h.z + 0.45f;
            switch (i)
            {
                case 0: return new Vector3(-sx, 0f, 0.45f);
                case 1: return new Vector3(sx, 0f, 0.45f);
                case 2: return new Vector3(-sx, 0f, -0.7f);
                case 3: return new Vector3(sx, 0f, -0.7f);
                case 4: return new Vector3(-0.45f, 0f, sz);
                case 5: return new Vector3(0.45f, 0f, sz);
                case 6: return new Vector3(-0.45f, 0f, -sz);
                default: return new Vector3(0.45f, 0f, -sz);
            }
        }

        public bool Claim(Zombie z, Vehicle car, CarSlotWish wish, out int slot, out Vector3 stand, out Vector3 face)
        {
            slot = -1; stand = face = car.transform.position;
            if (!held.TryGetValue(car, out var owners)) { owners = new Zombie[8]; held[car] = owners; }
            for (int i = 0; i < 8; i++) if (owners[i] && (owners[i].IsDead || owners[i].SiegeCar != car)) owners[i] = null;
            Vector3 seat = car.transform.TransformPoint(new Vector3(0f, 0f, 0.3f));
            float best = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                if (owners[i] && owners[i] != z) continue;
                Vector3 p = car.transform.TransformPoint(Local(car, i));
                float score = Vector3.Distance(p, z.transform.position) + Vector3.Distance(p, seat) * 0.6f;
                if (wish == CarSlotWish.Bonnet && i != 4 && i != 5) score += 8f;
                if (owners[i] == z) score -= 2f;
                if (score < best) { best = score; slot = i; }
            }
            if (slot < 0) return false;
            owners[slot] = z;
            stand = car.transform.TransformPoint(Local(car, slot));
            if (NavMesh.SamplePosition(stand, out var h, 1.2f, NavMesh.AllAreas)) stand = h.position;
            Vector3 l = Local(car, slot);
            face = car.transform.TransformPoint(new Vector3(l.x * 0.5f, car.halfExtents.y, l.z * 0.7f));
            return true;
        }

        public void Release(Zombie z, Vehicle car)
        {
            if (!car || !held.TryGetValue(car, out var owners)) return;
            for (int i = 0; i < 8; i++) if (owners[i] == z) owners[i] = null;
        }

        public void Strike(Zombie z, Vehicle car, in CarBlow blow)
        {
            // Vehicle.TakeHit takes 0.0012 condition per point: the glass number as body damage, plus the giant's 8%
            // (a walker 6 is 0.7% a blow; six walkers need about two minutes to wreck a parked car)
            if (car) car.TakeHit(blow.glass + blow.condition / 0.0012f);
        }
    }
}
