// Builds Assets/_Game/Art/Materials/BS_*.mat (URP/Lit) from Tools/blender/material_table.json.
// Textured materials use the packed maps from Tools/py/pack_textures.py. Tiling = 1 / tile_m because
// UV0 of every mesh is in metres. Idempotent: rewrites properties on existing .mat files, keeps GUIDs.
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BeyondSight.EditorTools
{
    public static class MaterialBuilder
    {
        const string Table = "../../Tools/blender/material_table.json";   // relative to Application.dataPath (UnityProject/Assets)
        const string TexDir = "Assets/_Game/Art/Textures/";
        const string MatDir = "Assets/_Game/Art/Materials/";

        [System.Serializable] class Spec
        {
            public string set; public float tile_m; public float[] tint; public float[] color; public float roughness; public float metallic;
            public float detail_m;   // metres covered by one <set>_Detail.png: a large-scale stain map over the tiling (0: none)
            public float detail_strength = 1f;   // how far the stains move the stone: 1 = URP's x2, 0 = none
            public float[] emission; public float emission_strength; public float alpha;
            public string texture; public bool alpha_texture;   // a self-made RGBA picture instead of a packed set
            // A role drawn by a shader of the project's own instead of URP/Lit (the clouds, 2026-11-26). Every
            // value is written on each build, so a role that names a shader must carry all of them in the table:
            // one left out would be written as 0, not left at the shader's default.
            public string shader;
            public float[] shadow, mid, lit, rimcolor;
            public float rim, wrap, up, sun, suntint, bias, basey, topy, height, scale, bump, breakup, edge, erode, noisealpha, opacity, fog;
            public float stretch = 1f;      // streaks in the noise (Q156, 2026-11-28): 1 = none; both cloud roles carry it in the table
            // A role drawn by BeyondSight/FarRock (2026-11-30): the far rock. `color` is the wall colour; the rest are its own.
            public float[] ledgecolor, linecolor;
            public float ledge, linemetres, linestrength;
        }

        // Written each time the materials are built. The table being newer than this means a role's values
        // changed and the existing materials have to be rebuilt (a first pass of the cloud floor was too bright,
        // 2026-11-25, and nothing rebuilt it because every role already had its material).
        const string Stamp = MatDir + ".table_stamp";

        // Bumped whenever this builder changes what it writes into the materials, not only when the table does.
        // Until 2026-11-26 the stamp watched the table alone: a build that moved the stone to the scalable detail
        // keyword (Q58) rebuilt nothing, because the table had not changed since the build before it.
        const int BuilderVersion = 4;

        /// <summary>
        /// Runs the build when a role in the table has no material asset yet (a new role), when the table is newer
        /// than the last build (a changed value), or when the builder itself is newer than the last build.
        /// </summary>
        public static void EnsureAll()
        {
            string table = Path.GetFullPath(Path.Combine(Application.dataPath, Table));
            string json = File.ReadAllText(table);
            foreach (var kv in MiniJson(json))
                if (AssetDatabase.LoadAssetAtPath<Material>(MatDir + kv.Key + ".mat") == null) { Run(); return; }
            bool stale = !File.Exists(Stamp) || File.GetLastWriteTimeUtc(table) > File.GetLastWriteTimeUtc(Stamp) ||
                         !File.ReadAllText(Stamp).Contains("builder=" + BuilderVersion);
            if (stale) Run();
        }

        [MenuItem("BeyondSight/Build Materials")]
        public static void Run()
        {
            Directory.CreateDirectory(MatDir);
            string json = File.ReadAllText(Path.GetFullPath(Path.Combine(Application.dataPath, Table)));
            var root = MiniJson(json);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            int n = 0;
            foreach (var kv in root)
            {
                var spec = JsonUtility.FromJson<Spec>(kv.Value);
                string path = MatDir + kv.Key + ".mat";
                bool own = !string.IsNullOrEmpty(spec.shader);
                var shader = own ? Shader.Find(spec.shader) : lit;
                if (shader == null) { Debug.LogWarning($"[MATERIALS] shader not found for {kv.Key}: {(own ? spec.shader : "URP/Lit")}"); continue; }
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
                if (mat.shader != shader) mat.shader = shader;      // keeps the asset and its GUID
                if (own && spec.shader == "BeyondSight/FarRock") ApplyFarRock(mat, spec);
                else if (own) ApplyCloud(mat, spec);
                else if (!string.IsNullOrEmpty(spec.set)) ApplyTextured(mat, spec);
                else ApplyFlat(mat, spec);
                EditorUtility.SetDirty(mat);
                n++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[MATERIALS] built {n} materials into {MatDir}");
            BuildSky();
            // Models are imported before their materials exist on a fresh checkout, so re-import them now.
            int models = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/_Game/Resources/Models" }))
            {
                AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(guid), ImportAssetOptions.ForceUpdate);
                models++;
            }
            Debug.Log($"[MATERIALS] re-imported {models} models against BS_* materials");
            File.WriteAllText(Stamp, System.DateTime.UtcNow.ToString("O") + " builder=" + BuilderVersion + " table=" + Path.GetFullPath(Path.Combine(Application.dataPath, Table)));
        }

        // Skybox/Panoramic material from the CC0 Poly Haven HDRI. Lives under Resources so the shader is referenced
        // by an asset (not Shader.Find) and survives shader stripping. Nothing is added to Always Included Shaders.
        static void BuildSky()
        {
            const string hdr = "Assets/_Game/Art/Sky/kloofendal_48d_partly_cloudy_puresky_2k.hdr";
            var ti = (TextureImporter)AssetImporter.GetAtPath(hdr);
            if (ti == null) { Debug.LogWarning("[SKY] HDRI missing: " + hdr); return; }
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.sRGBTexture = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.mipmapEnabled = true;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
            var tex = AssetDatabase.LoadAssetAtPath<Texture>(hdr);
            Directory.CreateDirectory("Assets/_Game/Resources/Sky");
            const string path = "Assets/_Game/Resources/Sky/BS_Sky.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("Skybox/Panoramic");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetTexture("_MainTex", tex);
            m.SetFloat("_Mapping", 1f);          // latitude-longitude layout
            m.SetFloat("_ImageType", 0f);        // 360 degrees
            m.SetFloat("_Exposure", 1.0f);
            m.SetFloat("_Rotation", 0f);
            m.SetColor("_Tint", Color.white);
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SKY] {path} tex={(tex != null ? tex.width + "x" + tex.height : "NULL")} shader={sh.name}");
        }

        // A role drawn by BeyondSight/Cloud (Resources/Shaders/BS_Cloud.shader): the values of its light model.
        // The noise it reads is made at run time (CloudLook.cs); nothing is stored in the material for it.
        static void ApplyCloud(Material m, Spec s)
        {
            m.SetColor("_ShadowColor", Rgb(s.shadow));
            m.SetColor("_MidColor", Rgb(s.mid));
            m.SetColor("_LitColor", Rgb(s.lit));
            m.SetColor("_RimColor", Rgb(s.rimcolor));
            m.SetFloat("_Rim", s.rim);
            m.SetFloat("_Wrap", s.wrap);
            m.SetFloat("_Up", s.up);
            m.SetFloat("_Sun", s.sun);
            m.SetFloat("_SunTint", s.suntint);
            m.SetFloat("_Bias", s.bias);
            m.SetFloat("_BaseY", s.basey);
            m.SetFloat("_TopY", s.topy);
            m.SetFloat("_Height", s.height);
            m.SetFloat("_NoiseScale", s.scale);
            m.SetFloat("_Bump", s.bump);
            m.SetFloat("_Breakup", s.breakup);
            m.SetFloat("_Edge", s.edge);
            m.SetFloat("_Erode", s.erode);
            m.SetFloat("_NoiseAlpha", s.noisealpha);
            m.SetFloat("_Opacity", s.opacity);
            m.SetFloat("_FogAmount", s.fog);
            m.SetFloat("_Stretch", s.stretch);
        }

        // A role drawn by BeyondSight/FarRock (Resources/Shaders/BS_FarRock.shader, 2026-11-30): the wall colour is the
        // role's `color`, the shelves and the lines have colours of their own. No texture, no noise of its own.
        static void ApplyFarRock(Material m, Spec s)
        {
            m.SetColor("_RockColor", Rgb(s.color));
            m.SetColor("_LedgeColor", Rgb(s.ledgecolor));
            m.SetColor("_LineColor", Rgb(s.linecolor));
            m.SetFloat("_Ledge", s.ledge);
            m.SetFloat("_LineMetres", s.linemetres);
            m.SetFloat("_LineStrength", s.linestrength);
            m.SetFloat("_Breakup", s.breakup);
            m.SetFloat("_Wrap", s.wrap);
            m.SetFloat("_FogAmount", s.fog);
        }

        static Color Rgb(float[] v) => v != null && v.Length >= 3 ? new Color(v[0], v[1], v[2], 1f) : Color.white;

        static void ApplyTextured(Material m, Spec s)
        {
            string b = TexDir + s.set + "/" + s.set;
            var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(b + "_Base.jpg");
            var ms = AssetDatabase.LoadAssetAtPath<Texture2D>(b + "_MS.png");
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(b + "_Normal.jpg");
            if (baseMap == null) Debug.LogWarning("[MATERIALS] missing base map for " + s.set);
            float t = 1f / Mathf.Max(0.01f, s.tile_m);
            var tint = s.tint != null && s.tint.Length >= 3 ? new Color(s.tint[0], s.tint[1], s.tint[2], 1) : Color.white;
            m.SetTexture("_BaseMap", baseMap);
            m.SetTextureScale("_BaseMap", new Vector2(t, t));
            m.SetColor("_BaseColor", tint);
            if (ms != null)
            {
                m.SetTexture("_MetallicGlossMap", ms);
                m.SetTextureScale("_MetallicGlossMap", new Vector2(t, t));
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Metallic", 1f);
                m.SetFloat("_Smoothness", 1f);
                m.SetFloat("_SmoothnessTextureChannel", 0f);   // smoothness from metallic map alpha
            }
            if (nrm != null)
            {
                m.SetTexture("_BumpMap", nrm);
                m.SetTextureScale("_BumpMap", new Vector2(t, t));
                m.EnableKeyword("_NORMALMAP");
                m.SetFloat("_BumpScale", 1f);
            }
            // A large-scale stain map over the tiling (2026-11-26). URP/Lit's detail albedo multiplies the base by the
            // detail map at the detail map's own tiling: 0.5 there changes nothing, darker and lighter values weather
            // the stone; detail_strength scales how far they move (URP's "detail albedo x2" with a factor). The map is
            // linear data (import rule for the _Detail suffix). Without one the keywords are off, or a material that
            // once had one would keep sampling the default texture.
            Texture2D detail = s.detail_m > 0f ? AssetDatabase.LoadAssetAtPath<Texture2D>(b + "_Detail.png") : null;
            if (s.detail_m > 0f && detail == null) Debug.LogWarning("[MATERIALS] missing detail map for " + s.set + " (detail_m is set)");
            m.SetTexture("_DetailAlbedoMap", detail);
            m.DisableKeyword("_DETAIL_MULX2");
            if (detail != null)
            {
                float td = 1f / Mathf.Max(0.01f, s.detail_m);
                m.SetTextureScale("_DetailAlbedoMap", new Vector2(td, td));
                m.SetTextureOffset("_DetailAlbedoMap", Vector2.zero);
                m.SetFloat("_DetailAlbedoMapScale", Mathf.Max(0.01f, s.detail_strength));
                m.EnableKeyword("_DETAIL_SCALED");
            }
            else m.DisableKeyword("_DETAIL_SCALED");
        }

        static void ApplyFlat(Material m, Spec s)
        {
            var c = s.color != null && s.color.Length >= 3 ? new Color(s.color[0], s.color[1], s.color[2], 1) : Color.gray;
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Metallic", s.metallic);
            m.SetFloat("_Smoothness", 1f - s.roughness);
            // A self-made RGBA picture (the rift swirls): colour and alpha come from the picture. It is also the
            // emission map, so the swirl glows without being lit.
            Texture2D pic = null;
            if (!string.IsNullOrEmpty(s.texture))
            {
                string tp = TexDir + s.texture + ".png";
                pic = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
                if (pic == null) Debug.LogWarning("[MATERIALS] missing picture: " + tp);
                else
                {
                    var ti = AssetImporter.GetAtPath(tp) as TextureImporter;
                    if (ti != null && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ti.SaveAndReimport(); }
                    m.SetTexture("_BaseMap", pic);
                    m.SetColor("_BaseColor", Color.white);
                }
            }
            if (s.emission != null && s.emission.Length >= 3)
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
                if (pic != null) m.SetTexture("_EmissionMap", pic);
                m.SetColor("_EmissionColor", new Color(s.emission[0], s.emission[1], s.emission[2]) * s.emission_strength);
            }
            if ((s.alpha > 0f && s.alpha < 1f) || s.alpha_texture)
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                if (!s.alpha_texture) m.SetColor("_BaseColor", new Color(c.r, c.g, c.b, s.alpha));
            }
        }

        // Minimal top-level splitter for { "materials": { "A": {...}, "B": {...} } } -> name -> raw JSON of each entry.
        static System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>> MiniJson(string json)
        {
            var list = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>>();
            int i = json.IndexOf("\"materials\"");
            i = json.IndexOf('{', i) + 1;
            while (i < json.Length)
            {
                int q1 = json.IndexOf('"', i); if (q1 < 0) break;
                int q2 = json.IndexOf('"', q1 + 1);
                string name = json.Substring(q1 + 1, q2 - q1 - 1);
                int o = json.IndexOf('{', q2); if (o < 0) break;
                int depth = 0, j = o;
                for (; j < json.Length; j++)
                {
                    if (json[j] == '{') depth++;
                    else if (json[j] == '}') { depth--; if (depth == 0) break; }
                }
                list.Add(new System.Collections.Generic.KeyValuePair<string, string>(name, json.Substring(o, j - o + 1)));
                i = j + 1;
                int nextQ = json.IndexOf('"', i), close = json.IndexOf('}', i);
                if (nextQ < 0 || (close >= 0 && close < nextQ)) break;
            }
            return list;
        }
    }
}
