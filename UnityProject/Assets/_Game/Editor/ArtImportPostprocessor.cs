// Import rules for the art pipeline.
//  * Textures named *_Normal.* import as Normal maps; *_MS.png is linear (not sRGB); *_Base.* is sRGB.
//  * FBX under Resources/Models import with materials remapped BY NAME to Assets/_Game/Art/Materials/<name>.mat
//    (Blender writes BS_* material names; MaterialBuilder creates the .mat files from material_table.json).
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BeyondSight.EditorTools
{
    public class ArtImportPostprocessor : AssetPostprocessor
    {
        const string MatDir = "Assets/_Game/Art/Materials/";

        void OnPreprocessTexture()
        {
            var ti = (TextureImporter)assetImporter;
            // Pictures of the interface (the tower thumbnails of the cards, 2026-11-26, rendered by
            // Tools/blender/hud_thumbs.py): colour with transparency, drawn at one size, so no mipmaps (they grey the
            // rim of an alpha edge) and no tiling. Kept uncompressed: three 320 px pictures.
            if (assetPath.StartsWith("Assets/_Game/Resources/Sprites/Hud/"))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Bilinear;
                ti.maxTextureSize = 512;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                return;
            }
            if (!assetPath.StartsWith("Assets/_Game/Art/Textures/")) return;
            string n = Path.GetFileNameWithoutExtension(assetPath);
            if (n.EndsWith("_Normal")) ti.textureType = TextureImporterType.NormalMap;
            // A large-scale stain map over a tiling texture (URP/Lit's detail albedo, x2): linear data, or 0.5 would
            // not be neutral in a linear project (Tools/py/make_stone_detail.py, 2026-11-26).
            else if (n.EndsWith("_MS") || n.EndsWith("_Detail")) { ti.sRGBTexture = false; }
            ti.mipmapEnabled = true;
            ti.anisoLevel = 8;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.Compressed;
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/_Game/Resources/Models/")) return;
            var mi = (ModelImporter)assetImporter;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.importCameras = false;
            mi.importLights = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.optimizeMeshPolygons = true;
            mi.optimizeMeshVertices = true;
            mi.importBlendShapes = false;
            mi.generateSecondaryUV = false;
        }

        Material OnAssignMaterialModel(Material material, Renderer renderer)
        {
            if (!assetPath.StartsWith("Assets/_Game/Resources/Models/")) return null;
            var m = AssetDatabase.LoadAssetAtPath<Material>(MatDir + material.name + ".mat");
            if (m == null)
                Debug.LogWarning($"[ART] no BS material '{material.name}' for {assetPath}; run BeyondSight/Build Materials");
            return m;
        }
    }
}
