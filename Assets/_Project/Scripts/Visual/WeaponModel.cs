using UnityEngine;

namespace ZS
{
    /// <summary>Anchor points on a weapon model, used by the first-person view model and for attachments.</summary>
    public class WeaponModel : MonoBehaviour
    {
        public WeaponModelKind kind;
        [Header("Anchors")]
        public Transform muzzle;
        public Transform sight;
        public Transform leftHand;
        public Transform mag;
        public Transform slide;
        public Transform pump;
        public Transform sightMount;
        public Transform muzzleMount;
        public Transform headMount;
        public Transform gripMount;
        public Transform attachments;
        [Tooltip("Modelled nails, shown instead of the generic ones when the nails mod is fitted")]
        public Transform nails;
        [Tooltip("Revolver cylinder: pivot on its axis, swings out on reload and turns per shot")]
        public Transform cylinder;

        [Header("First-person placement")]
        public Vector3 hipOffset = new Vector3(0.14f, -0.16f, 0.3f);
        public Vector3 hipEuler;
        [Tooltip("Distance from the eye to the sight when aiming down sights")]
        public float adsDistance = 0.26f;
        [Tooltip("Turn applied when fully aimed, so the bore lines up with the view (the animated rigs hold the gun at a slight angle)")]
        public Vector3 adsEuler;
        public bool oneHanded;
        public Vector3 magBottom;

        [HideInInspector] public Vector3 slideRest, magRest, pumpRest, muzzleRest, sightRest, cylinderRest;
        [HideInInspector] public Quaternion magRestRot = Quaternion.identity;

        public void CacheRest()
        {
            if (slide) slideRest = slide.localPosition;
            if (mag) { magRest = mag.localPosition; magRestRot = mag.localRotation; }
            if (pump) pumpRest = pump.localPosition;
            if (muzzle) muzzleRest = muzzle.localPosition;
            if (sight) sightRest = sight.localPosition;
            if (cylinder) cylinderRest = cylinder.localPosition;
        }
    }
}
