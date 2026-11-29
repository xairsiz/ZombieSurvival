using UnityEngine;

namespace ZS
{
    /// <summary>Put on a collider that belongs to a zombie. Head zones take headshot damage.</summary>
    public class HitZone : MonoBehaviour
    {
        public Zombie owner;
        public bool isHead;
        public float multiplier = 1f;
    }
}
