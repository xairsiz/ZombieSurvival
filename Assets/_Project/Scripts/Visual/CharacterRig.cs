using UnityEngine;

namespace ZS
{
    /// <summary>Joint transforms of a procedural character, animated by code (no Animator needed).</summary>
    public class CharacterRig : MonoBehaviour
    {
        public Transform body;   // leans and bobs
        public Transform hips;
        public Transform torso;
        public Transform head;
        public Transform armL, armR;
        public Transform legL, legR;
        public float height = 1.8f;
    }
}
