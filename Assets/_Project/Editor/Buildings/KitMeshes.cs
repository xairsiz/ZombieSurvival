using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// The building kit's detailed pieces (rework 2, MAP007): sash and uPVC windows, doors and fanlights, chimney pots,
    /// ridge tiles, gutters and downpipes, cornices, console brackets, columns, the chapel's round-headed windows and
    /// steeple, railings, roller shutters, satellite dishes. Made by Tools/Blender/house_kit.py into one FBX; each piece
    /// is one object per surface, named "Piece__surface" (and "Piece_lod1__surface" for the far version).
    /// The FBX is imported readable (the mesh merge copies the vertices), with its own normals and no materials.
    /// </summary>
    public static class KitMeshes
    {
        public const string Fbx = "Assets/_Project/Art/Rework2/buildings/DV_BuildingKit.fbx";
        static Dictionary<string, List<(string surface, Mesh mesh)>> pieces;

        public static bool Ready => Load() > 0;

        /// <summary>Forgets the loaded meshes (a new build may have re-imported the FBX).</summary>
        public static void Reset() => pieces = null;

        static int Load()
        {
            if (pieces != null) return pieces.Count;
            pieces = new Dictionary<string, List<(string, Mesh)>>();
            var mi = AssetImporter.GetAtPath(Fbx) as ModelImporter;
            if (!mi) { Debug.LogError($"[Kit] {Fbx} missing: run Tools/Blender/house_kit.py (buildings fall back to plain boxes)"); return 0; }
            if (!mi.isReadable || mi.materialImportMode != ModelImporterMaterialImportMode.None || mi.importNormals != ModelImporterNormals.Import
                || mi.importAnimation || mi.importCameras || mi.importLights || mi.importBlendShapes || mi.globalScale != 1f || mi.addCollider)
            {
                mi.isReadable = true;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.importNormals = ModelImporterNormals.Import;
                mi.importTangents = ModelImporterTangents.None;
                mi.importAnimation = false; mi.importCameras = false; mi.importLights = false; mi.importBlendShapes = false;
                mi.globalScale = 1f; mi.useFileScale = true; mi.addCollider = false;
                mi.meshCompression = ModelImporterMeshCompression.Off;
                mi.optimizeMeshPolygons = true; mi.optimizeMeshVertices = true;
                mi.SaveAndReimport();
            }
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Fbx))
            {
                if (!(o is Mesh m)) continue;
                int k = m.name.LastIndexOf("__", System.StringComparison.Ordinal);
                if (k <= 0) continue;
                string piece = m.name.Substring(0, k), surface = m.name.Substring(k + 2);
                if (!pieces.TryGetValue(piece, out var list)) pieces[piece] = list = new List<(string, Mesh)>();
                list.Add((surface, m));
            }
            Debug.Log($"[Kit] {pieces.Count} kit pieces loaded from {Fbx}");
            return pieces.Count;
        }

        public static bool Has(string piece) => Load() > 0 && pieces.ContainsKey(piece);

        /// <summary>The piece's surfaces; empty (and an error, once) when it is missing.</summary>
        public static List<(string surface, Mesh mesh)> Parts(string piece)
        {
            Load();
            if (pieces.TryGetValue(piece, out var list)) return list;
            if (missing.Add(piece)) Debug.LogError($"[Kit] piece {piece} is not in {Fbx}");
            return Empty;
        }

        static readonly HashSet<string> missing = new HashSet<string>();
        static readonly List<(string, Mesh)> Empty = new List<(string, Mesh)>();

        /// <summary>Bounds of a piece in its own space (all surfaces).</summary>
        public static Bounds BoundsOf(string piece)
        {
            var parts = Parts(piece);
            if (parts.Count == 0) return new Bounds(Vector3.zero, Vector3.one * 0.1f);
            var b = parts[0].mesh.bounds;
            for (int i = 1; i < parts.Count; i++) b.Encapsulate(parts[i].mesh.bounds);
            return b;
        }
    }
}
