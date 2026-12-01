using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The guns' own field of view (rework 2, WPN006; research VM1). The first-person guns and arms shared the world
    /// camera: aiming narrowed it from 68 to about 50 degrees and magnified the gloves 1.5x right under the sights
    /// ("aimed, my hand covers half the Deagle", eighth playtest), and the field-of-view slider shrank or swelled them.
    /// Shipped shooters draw the viewmodel with a fixed, narrower field of view (39-54 degrees vertical).
    ///
    /// This does the same without a second camera or a custom shader: the viewmodel hangs under this transform, which
    /// scales it across the view (x and y in the camera's space, not depth) by tan(world/2) / tan(viewmodel/2). A point
    /// at (x, y, z) then lands on screen exactly where a camera of the viewmodel's field of view would put it. Depth is
    /// unchanged. The scale is applied last in the frame (execution order 10000), after the arms are solved in the
    /// unscaled space (RiggedViewModel calls Neutral first), so poses and bone lengths stay true.
    /// Only firearms use it; melee weapons, fists and the use arms keep the world's projection (k = 1).
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public class ViewmodelLens : MonoBehaviour
    {
        public Camera cam;
        [Tooltip("The guns' vertical field of view at the hip and fully aimed, degrees")]
        public float hipFov = HipFov, aimFov = AimFov;
        /// <summary>The defaults, settled in the rework 2 master plan (X1): 50 degrees vertical at the hip (the Cransh rigs
        /// were authored for about 50; shooters commonly sit at 39-54), 46 aimed.</summary>
        public const float HipFov = 50f, AimFov = 46f;
        [System.NonSerialized] public float aim;
        [System.NonSerialized] public bool active;
        /// <summary>The scale across the view applied this frame (1: none).</summary>
        public float K { get; private set; } = 1f;
        /// <summary>The viewmodel's vertical field of view now, degrees.</summary>
        public float Fov => Mathf.Lerp(hipFov, aimFov, Mathf.Clamp01(aim));

        /// <summary>Takes the scale off until the end of the frame (the arms are solved in the unscaled space).</summary>
        public void Neutral()
        {
            if (transform.localScale != Vector3.one) transform.localScale = Vector3.one;
        }

        void LateUpdate() => Apply();

        public void Apply()
        {
            if (!active || !cam) { K = 1f; Neutral(); return; }
            K = KFor(cam.fieldOfView, Fov);
            transform.localScale = new Vector3(K, K, 1f);
        }

        public static float KFor(float worldFov, float viewmodelFov) =>
            Mathf.Tan(worldFov * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(Mathf.Clamp(viewmodelFov, 10f, 120f) * 0.5f * Mathf.Deg2Rad);
    }
}
