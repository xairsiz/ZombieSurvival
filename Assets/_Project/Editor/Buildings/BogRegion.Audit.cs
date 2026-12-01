using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Building audit markers for the bog's own buildings (MAP010): the reserve centre and the hides record their
    /// shells and their walk-through openings, so <see cref="ZS.BuildingAudit"/> can check doors, boards and colliders.
    /// </summary>
    public partial class BogRegion
    {
        /// <summary>Set while a building's walls are made: every opening with no sill becomes an audited door.</summary>
        string auditLabel;

        /// <summary>The reserve centre's own surfaces: natural jute hessian for the pinboards (the photo canvas re-tinted;
        /// the boards were flat white and green colours).</summary>
        void HutMaterials()
        {
            if (!M("Bog_Hessian")) Variant("Hessian", "Canvas", new Color(0.8f, 0.74f, 0.6f), 0.15f);
        }

        /// <summary>A building shell: floor centre, front = local +z of <paramref name="m"/>, outer size (w, wall height, d).</summary>
        void AuditBuilding(string holder, string label, Matrix4x4 m, Vector3 floorCentre, Vector3 outerSize)
        {
            var go = new GameObject($"AuditBuilding {holder} {label}");
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(m.MultiplyPoint3x4(floorCentre), m.rotation);
            go.transform.localScale = outerSize;
            go.AddComponent<ZS.AuditMarker>();
        }

        /// <summary>A walk-through opening: bottom centre on the wall's centre plane, facing out.</summary>
        void AuditDoor(Matrix4x4 m, Vector3 bottomCentre, Vector3 outward, float width, float height, float wall)
        {
            if (auditLabel == null) return;
            var go = new GameObject($"AuditDoor {auditLabel}");
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(m.MultiplyPoint3x4(bottomCentre), m.rotation * Quaternion.LookRotation(outward, Vector3.up));
            go.transform.localScale = new Vector3(width, height, wall);
            go.AddComponent<ZS.AuditMarker>();
        }
    }
}
