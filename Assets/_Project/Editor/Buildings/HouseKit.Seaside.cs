using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>The seaside pieces of the building kit (rework 2, MAP007): the funfair's food kiosks.</summary>
    public static partial class HouseKit
    {
        /// <summary>
        /// A seafront food kiosk built into parent (the funfair's own node): painted tongue-and-groove boarding on a
        /// framed body with corner posts, a serving hatch with a roller shutter part down and a steel counter shelf, a
        /// pent roof with a deep overhang and a fascia board for the section's neon name, a flue. Front = -Z (the
        /// funfair's convention), footprint w x d, eaves h. Colliders stay the caller's.
        /// </summary>
        public static void Kiosk(Transform parent, float w, float d, float h, Color paint, Color fascia, int seed)
        {
            var root = new GameObject("KioskBody").transform;
            root.SetParent(parent, false);
            root.localRotation = Quaternion.Euler(0, 180f, 0);         // the kit builds facing +Z
            var cream = new Color(0.84f, 0.8f, 0.7f);
            var pal = new Palette { wallTag = "paint", wall = paint, dressTag = "paint", dress = cream, joinery = cream, slate = new Color(0.22f, 0.22f, 0.23f) };
            var k = new Kit(root, pal, new System.Random(seed));
            float hw = w * 0.5f, hd = d * 0.5f;
            // body: boarded walls (the planks layer, painted), a solid lower front under the hatch
            k.Box(All, "Base", "planks", new Vector3(0, 0.5f, 0), new Vector3(w - 0.04f, 1.0f, d - 0.04f), paint * 0.92f, false, 0f, 0.01f);
            k.Box(Near, "Back", "planks", new Vector3(0, (1f + h) * 0.5f, -hd + 0.05f), new Vector3(w - 0.1f, h - 1f, 0.1f), paint, false, 0f, 0.008f);
            foreach (float s in new[] { -1f, 1f })
                k.Box(Near, "Side", "planks", new Vector3(s * (hw - 0.05f), (1f + h) * 0.5f, 0), new Vector3(0.1f, h - 1f, d - 0.1f), paint, false, 0f, 0.008f);
            k.Box(Near, "Head", "planks", new Vector3(0, h - 0.22f, hd - 0.05f), new Vector3(w - 0.1f, 0.44f, 0.1f), paint, false, 0f, 0.008f);
            k.Box(L2, "Body", "planks", new Vector3(0, h * 0.5f, 0), new Vector3(w, h, d), paint, false, 0f, 0f);
            // corner posts and rails in the cream trim
            foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                k.Box(Near, "Post", "paint", new Vector3(sx * (hw - 0.04f), h * 0.5f, sz * (hd - 0.04f)), new Vector3(0.1f, h, 0.1f), cream, false, 0f, 0.008f);
            k.Box(Near, "Rail", "paint", new Vector3(0, 1.02f, hd), new Vector3(w, 0.08f, 0.06f), cream, false, 0f, 0.006f);
            // the hatch: dark inside, a stainless counter shelf, the shutter part down from its box
            k.Box(Near, "Inside", "none", new Vector3(0, 1.62f, hd - 0.5f), new Vector3(w - 0.3f, 1.2f, 0.02f), new Color(0.03f, 0.03f, 0.03f), false, 0f, 0f);
            k.Box(Near, "CounterShelf", "metal", new Vector3(0, 1.04f, hd + 0.16f), new Vector3(w - 0.2f, 0.05f, 0.42f), new Color(0.55f, 0.56f, 0.57f), false, Glossy, 0.006f);
            k.Piece(Near, "ShutterBox", new Vector3(0, h - 0.5f, hd + 0.02f), Quaternion.identity, new Vector3(w - 0.25f, 0.6f, 0.6f));
            float down = 0.35f + (float)k.rng.NextDouble() * 0.6f;
            k.Piece(Near, "Shutter", new Vector3(0, h - 0.47f, hd + 0.03f), Quaternion.identity, new Vector3(w - 0.3f, down, 1f));
            // pent roof with a deep overhang at the front, felt-covered, a fascia board for the name
            float rz = 0.5f;
            k.Box(All, "Roof", "metal", new Vector3(0, h + 0.09f, rz * 0.5f), new Vector3(w + 0.4f, 0.14f, d + rz + 0.2f), pal.slate, Quaternion.Euler(-4f, 0, 0), false, 0f, 0.01f);
            k.Box(All, "Fascia", "paint", new Vector3(0, h + 0.6f, hd + 0.45f), new Vector3(w + 0.3f, 0.8f, 0.12f), fascia, false, 0f, 0.012f);
            foreach (float s in new[] { -1f, 1f })
                k.Box(Near, "Bracket", "paint", new Vector3(s * (hw - 0.1f), h - 0.15f, hd + 0.25f), new Vector3(0.08f, 0.4f, 0.5f), cream, Quaternion.Euler(-35f, 0, 0), false, 0f, 0.006f);
            // a flue from the fryer through the roof
            k.Cyl(Near, "Flue", "metal", new Vector3(hw - 0.5f, h + 0.55f, -hd + 0.45f), 0.09f, 1.1f, new Color(0.45f, 0.46f, 0.47f), Quaternion.identity);
            k.Cyl(L0, "FlueCap", "metal", new Vector3(hw - 0.5f, h + 1.15f, -hd + 0.45f), 0.16f, 0.08f, new Color(0.4f, 0.41f, 0.42f), Quaternion.identity);
            k.Finish(0.12f, 0.03f, 0.004f);
        }
    }
}
