using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Import settings for the city's photo textures, so they come in right the first time: normal maps as normal maps,
    /// data maps (roughness, the generated metal/smoothness masks) linear, 2K with strong anisotropic filtering for
    /// the streets seen at grazing angles, and the generated effect sprites with clean alpha. The downloaded glTF
    /// models' own textures are left to the glTF importer apart from a 1K cap.
    /// </summary>
    public class CityAssetImport : AssetPostprocessor
    {
        const string Root = "Assets/_Project/Art/Remaster/city/";

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root)) return;
            var ti = (TextureImporter)assetImporter;
            string f = System.IO.Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            if (assetPath.Contains("/Models/")) { ti.maxTextureSize = 1024; return; }
            ti.maxTextureSize = 2048;
            ti.anisoLevel = 8;
            ti.mipmapEnabled = true;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            if (f.Contains("_nor_gl")) ti.textureType = TextureImporterType.NormalMap;
            else if (f.Contains("_rough") || f.Contains("_mask_")) ti.sRGBTexture = false;
            if (assetPath.Contains("/Textures/FX/"))
            {
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = 256;
                ti.anisoLevel = 2;
            }
        }
    }
}
