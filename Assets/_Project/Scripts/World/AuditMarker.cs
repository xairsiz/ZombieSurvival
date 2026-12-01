using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Keeps a building-audit marker ("AuditDoor ..." / "AuditBuilding ...", see <see cref="BuildingAudit"/>) alive
    /// through the builders' merges and prefab bakes, which delete empty leaf objects (the riverside's door markers all
    /// vanished that way). It does nothing at run time.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AuditMarker : MonoBehaviour { }
}
