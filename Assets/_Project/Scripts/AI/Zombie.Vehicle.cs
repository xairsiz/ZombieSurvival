using UnityEngine;

namespace ZS
{
    // ---------------------------------------------------------------------------------------------------------------
    // Vehicles stream, pre-merge stub. These are the zombies stream's car-siege declarations, copied as they are on
    // rw2-zombies (3554021) so VehicleZombies can implement ICarSiege on this branch. At the merge take rw2-zombies'
    // Zombie.Vehicle.cs (and its .meta) and its Zombie.cs whole: they hold these same declarations and the ThumpVehicle
    // state that calls them. Nothing on this branch calls the interface; VehicleTests calls it directly.
    // ---------------------------------------------------------------------------------------------------------------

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

    public partial class Zombie
    {
        /// <summary>The vehicles stream's siege (VehicleZombies). Null: the built-in fallback (rw2-zombies).</summary>
        public static ICarSiege CarSiege;
    }
}
