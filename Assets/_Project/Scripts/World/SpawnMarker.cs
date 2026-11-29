using UnityEngine;

namespace ZS
{
    /// <summary>Marks a transform inside a prefab that the map builder looks up by name (e.g. where the player starts in the safehouse).</summary>
    public class SpawnMarker : MonoBehaviour
    {
        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 0.9f, 0.5f, 0.8f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.9f, 0.3f);
            Gizmos.DrawRay(transform.position + Vector3.up * 0.9f, transform.forward * 0.8f);
        }
    }
}
