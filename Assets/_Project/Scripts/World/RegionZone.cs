using UnityEngine;

namespace ZS
{
    /// <summary>Named area of the map. The HUD shows the name when you enter it.</summary>
    public class RegionZone : MonoBehaviour
    {
        public string regionName = "Area";
        public float radius = 50f;
        [Tooltip("Smaller zones win when they overlap")]
        public int priority;
        [TextArea] public string flavor;

        public bool Contains(Vector3 p)
        {
            var d = p - transform.position;
            d.y = 0;
            return d.sqrMagnitude <= radius * radius;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
