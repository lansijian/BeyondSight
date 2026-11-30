// The look of the cloud sea (2026-11-26): the noise the cloud shader reads, and the way one launch tunes the clouds.
//
// The banks and the floor are drawn by BeyondSight/Cloud (Resources/Shaders/BS_Cloud.shader), which models a cloud's
// light instead of lighting a surface; why, and what was measured, is written at the top of that file. The noise is
// made here, at run time, out of arithmetic only: the project's own work, with no file and no licence to register.
// The defaults live in Tools/blender/material_table.json (MaterialBuilder writes them into the two materials);
// -bsCloud changes them for one launch, so that the look is tried from the game camera without a rebuild, as -bsTint
// did for the lighting study.
//
//   -bsCloud "key=value;Role.key=value;..."   Role is the material's name without BS_ (Cloud, CloudSea); without a
//                                             role the value goes to both. A colour is written r,g,b.
//   keys: shadow mid lit rimcolor rim wrap up sun suntint bias basey topy height scale bump breakup edge erode
//         opacity fog stretch
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace BeyondSight.Boot
{
    public static class CloudLook
    {
        const int NoiseSize = 256;

        static readonly Dictionary<string, string> Keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "shadow", "_ShadowColor" }, { "mid", "_MidColor" }, { "lit", "_LitColor" }, { "rimcolor", "_RimColor" },
            { "rim", "_Rim" }, { "wrap", "_Wrap" }, { "up", "_Up" }, { "sun", "_Sun" }, { "suntint", "_SunTint" },
            { "bias", "_Bias" }, { "basey", "_BaseY" }, { "topy", "_TopY" }, { "height", "_Height" },
            { "scale", "_NoiseScale" }, { "bump", "_Bump" }, { "breakup", "_Breakup" }, { "edge", "_Edge" },
            { "erode", "_Erode" }, { "noisealpha", "_NoiseAlpha" }, { "opacity", "_Opacity" }, { "fog", "_FogAmount" },
            { "stretch", "_Stretch" },
        };
        static readonly string[] Shown = { "shadow", "mid", "lit", "rim", "up", "sun", "bias", "height", "scale", "bump", "breakup", "edge", "erode", "noisealpha", "opacity", "fog", "stretch" };
        // The banks and the floor on one side, the veils on the other: the same light (BS_CloudCore.hlsl), two passes.
        static readonly string[] ShaderNames = { "BeyondSight/Cloud", "BeyondSight/Mist" };

        static readonly List<Material> Materials = new List<Material>();

        /// What the captures' metadata records: the values in force for each cloud material.</summary>
        public static string Text { get; private set; }

        /// <summary>
        /// After the world is built: finds the materials drawn by the cloud shader, gives them the noise and applies
        /// -bsCloud. Returns the values in force, or null when nothing in this build uses the shader.
        /// </summary>
        public static string Setup()
        {
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (m != null && m.shader != null && System.Array.IndexOf(ShaderNames, m.shader.name) >= 0 && !Materials.Contains(m)) Materials.Add(m);
            if (Materials.Count == 0) { Debug.LogWarning("[CLOUD] no material uses " + string.Join(" or ", ShaderNames) + ": the cloud sea is not drawn"); return null; }
            Texture2D noise = MakeNoise();
            foreach (var m in Materials) m.SetTexture("_NoiseTex", noise);
            string changed = Apply(ShotRunner.Arg("-bsCloud"));
            Text = Describe();
            Debug.Log("[CLOUD] materials=" + Materials.Count + " noise=" + NoiseSize + (changed != null ? " changed: " + changed : "") + " | " + Text);
            return Text;
        }

        public static string Apply(string spec)
        {
            if (spec == null) return null;
            var report = new StringBuilder();
            foreach (var part in spec.Split(';'))
            {
                string p = part.Trim();
                int eq = p.IndexOf('=');
                if (p.Length == 0 || eq <= 0) continue;
                string left = p.Substring(0, eq).Trim(), value = p.Substring(eq + 1).Trim();
                string role = null, key = left;
                int dot = left.IndexOf('.');
                if (dot > 0) { role = left.Substring(0, dot); key = left.Substring(dot + 1); }
                if (!Keys.TryGetValue(key, out var prop)) { report.Append('[').Append(left).Append(" unknown] "); continue; }
                bool isColour = value.IndexOf(',') >= 0;
                Color colour = Color.white;
                float number = 0f;
                bool ok = isColour ? Rgb(value, out colour) : float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
                if (!ok) { report.Append('[').Append(left).Append(" unreadable] "); continue; }
                int n = 0;
                foreach (var m in Materials)
                {
                    if (role != null && !Role(m).Equals(role, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!m.HasProperty(prop)) continue;
                    if (isColour) m.SetColor(prop, colour); else m.SetFloat(prop, number);
                    n++;
                }
                report.Append(left).Append(" x").Append(n).Append(' ');
            }
            return report.ToString();
        }

        static string Describe()
        {
            var sb = new StringBuilder();
            foreach (var m in Materials)
            {
                sb.Append(Role(m)).Append('(');
                foreach (var key in Shown)
                {
                    string prop = Keys[key];
                    if (!m.HasProperty(prop)) continue;
                    sb.Append(key).Append('=');
                    if (prop.EndsWith("Color")) { var c = m.GetColor(prop); sb.Append(c.r.ToString("0.##", CultureInfo.InvariantCulture)).Append('/').Append(c.g.ToString("0.##", CultureInfo.InvariantCulture)).Append('/').Append(c.b.ToString("0.##", CultureInfo.InvariantCulture)); }
                    else sb.Append(m.GetFloat(prop).ToString("0.##", CultureInfo.InvariantCulture));
                    sb.Append(' ');
                }
                sb.Append(") ");
            }
            return sb.ToString().TrimEnd();
        }

        static string Role(Material m)
        {
            string n = m.name;
            if (n.StartsWith("BS_", StringComparison.Ordinal)) n = n.Substring(3);
            int cut = n.IndexOf('(');
            return cut > 0 ? n.Substring(0, cut) : n;
        }

        static bool Rgb(string text, out Color c)
        {
            c = Color.white;
            string[] p = text.Split(',');
            if (p.Length < 3) return false;
            float[] v = new float[3];
            for (int i = 0; i < 3; i++)
                if (!float.TryParse(p[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return false;
            c = new Color(v[0], v[1], v[2], 1f);
            return true;
        }

        // ---- the noise -------------------------------------------------------------------------------------------------
        // Tileable value noise on a lattice that repeats every `period` cells, so the texture tiles without a seam.
        // Four channels: R large forms (3 octaves), G fine grain (3 octaves), B billow (rounded, 1 - |noise - 0.5|),
        // A single-cell grain. All in 0..1 with the mean near 0.5. Linear data, never colour.

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }

        static float Value(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            int ax0 = Mod(x0, period), ax1 = Mod(x0 + 1, period), ay0 = Mod(y0, period), ay1 = Mod(y0 + 1, period);
            float a = Hash(ax0, ay0, seed), b = Hash(ax1, ay0, seed), c = Hash(ax0, ay1, seed), d = Hash(ax1, ay1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static int Mod(int v, int m) => ((v % m) + m) % m;

        static float Fbm(float x, float y, int period, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Value(x, y, period, seed + o * 101);
                norm += amp;
                x *= 2f; y *= 2f; period *= 2; amp *= 0.5f;
            }
            return sum / norm;
        }

        public static Texture2D MakeNoise()
        {
            int n = NoiseSize;
            var px = new Color32[n * n];
            for (int j = 0; j < n; j++)
            {
                float v = (float)j / n;
                for (int i = 0; i < n; i++)
                {
                    float u = (float)i / n;
                    float forms = Fbm(u * 4f, v * 4f, 4, 3, 11);
                    float grain = Fbm(u * 16f, v * 16f, 16, 3, 23);
                    float billow = 1f - Mathf.Abs(2f * Fbm(u * 8f, v * 8f, 8, 3, 37) - 1f);
                    float cell = Value(u * 64f, v * 64f, 64, 51);
                    px[j * n + i] = new Color32(ToByte(forms), ToByte(grain), ToByte(billow), ToByte(cell));
                }
            }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, true) { name = "CloudNoise", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat, anisoLevel = 2 };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        static byte ToByte(float f) => (byte)Mathf.RoundToInt(Mathf.Clamp01(f) * 255f);
    }
}
