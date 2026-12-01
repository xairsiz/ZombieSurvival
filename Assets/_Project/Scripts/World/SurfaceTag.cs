using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Says what a collider (and everything under it) is made of, for footsteps and impacts, when its name and material
    /// can't: a builder puts one on a kitchen floor (Tile), a carpeted landing, a steel walkway. <see cref="Surface"/>
    /// reads it before anything else (rework 3, AUD005).
    /// </summary>
    public class SurfaceTag : MonoBehaviour
    {
        public Surface.Ground ground = Surface.Ground.Concrete;
    }
}
