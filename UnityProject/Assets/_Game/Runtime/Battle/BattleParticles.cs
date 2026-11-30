// World-space particles for weapon fire: muzzle flashes, shot trails, impact sparks, dust and frost (2026-11-26).
//
// One dynamic mesh of camera-facing quads, one unlit material and a soft dot texture made here, so the whole
// system is a single draw call and needs no asset, prefab or scene object. Each particle's position is computed
// from its age, so the look does not depend on the frame rate. Depth is tested against the scene, so a spark
// behind a tower is hidden by it. Cosmetic only: nothing here is rule state.
using UnityEngine;
using UnityEngine.Rendering;

namespace BeyondSight.Battle
{
    public sealed class BattleParticles
    {
        struct P
        {
            public Vector3 pos, vel;
            public Color color;
            public float born, life, size, endSize, gravity, drag, stretch;
            public bool alive;
        }

        readonly P[] _p;
        readonly Vector3[] _verts;
        readonly Color32[] _colours;
        readonly Mesh _mesh;
        readonly Material _mat;
        readonly GameObject _go;
        readonly Camera _cam;
        int _next;
        public int Alive { get; private set; }
        public string ShaderName => _mat != null && _mat.shader != null ? _mat.shader.name : "none";

        public BattleParticles(Transform parent, Camera cam, int capacity = 600, bool additive = false)
        {
            _cam = cam;
            _p = new P[capacity];
            _verts = new Vector3[capacity * 4];
            _colours = new Color32[capacity * 4];
            var uv = new Vector2[capacity * 4];
            var tris = new int[capacity * 6];
            for (int i = 0; i < capacity; i++)
            {
                int v = i * 4, t = i * 6;
                uv[v] = new Vector2(0f, 0f); uv[v + 1] = new Vector2(1f, 0f); uv[v + 2] = new Vector2(1f, 1f); uv[v + 3] = new Vector2(0f, 1f);
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2; tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }
            _mesh = new Mesh { name = "BattleParticles" + (additive ? "Add" : "") };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.uv = uv;
            _mesh.colors32 = _colours;
            _mesh.triangles = tris;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 500f);   // the quads move every frame: never culled

            _mat = additive ? (AdditiveMaterial("BattleParticleAdd") ?? UnlitMaterial("BattleParticle")) : UnlitMaterial("BattleParticle");
            if (_mat == null) Debug.LogError("[BATTLE] no unlit shader found for battle particles; particles are disabled");
            else Debug.Log("[BATTLE] battle particles (" + (additive ? "additive light" : "alpha") + ") use shader " + _mat.shader.name);
            _go = new GameObject(additive ? "BattleParticlesAdd" : "BattleParticles");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var mr = _go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (_mat == null) _go.SetActive(false);     // no shader: draw nothing rather than an error material
        }

        /// <summary>
        /// One particle. stretch > 0 draws it as a streak along its velocity (metres of length per metre per
        /// second of speed); endSize is its size when it dies.
        /// </summary>
        public void Emit(Vector3 pos, Vector3 vel, Color color, float size, float life, float gravity = 0f, float drag = 0f, float stretch = 0f, float endSize = 0f)
        {
            int i = _next;
            _next = (_next + 1) % _p.Length;
            _p[i] = new P
            {
                pos = pos, vel = vel, color = color, born = Time.time, life = Mathf.Max(0.03f, life),
                size = Mathf.Max(0.01f, size), endSize = endSize, gravity = gravity, drag = drag, stretch = stretch, alive = true,
            };
        }

        public void Clear()
        {
            for (int i = 0; i < _p.Length; i++) _p[i].alive = false;
        }

        /// <summary>Writes the quads of the live particles into the mesh. Call once per frame, after the camera moved.</summary>
        public void Build()
        {
            if (_mat == null || _cam == null) return;
            float now = Time.time;
            Vector3 right = _cam.transform.right, up = _cam.transform.up, fwd = _cam.transform.forward;
            int alive = 0;
            for (int i = 0; i < _p.Length; i++)
            {
                int v = i * 4;
                var p = _p[i];
                if (!p.alive)
                {
                    _colours[v].a = 0; _colours[v + 1].a = 0; _colours[v + 2].a = 0; _colours[v + 3].a = 0;
                    continue;
                }
                float t = now - p.born, k = t / p.life;
                if (k >= 1f) { _p[i].alive = false; _colours[v].a = 0; _colours[v + 1].a = 0; _colours[v + 2].a = 0; _colours[v + 3].a = 0; continue; }
                alive++;

                // Motion from the age. Without drag: v = v0 + a t, p = p0 + v0 t + a t^2 / 2. With drag d the velocity
                // decays exponentially: v = v0 e^(-dt) + a (1 - e^(-dt)) / d, p = p0 + v0 e + a (t - e) / d.
                Vector3 pos, vel;
                if (p.drag > 0f)
                {
                    float decay = Mathf.Exp(-p.drag * t);
                    float e = (1f - decay) / p.drag;
                    vel = p.vel * decay + Vector3.down * (p.gravity * e);
                    pos = p.pos + p.vel * e + Vector3.down * (p.gravity * (t - e) / p.drag);
                }
                else
                {
                    vel = p.vel + Vector3.down * (p.gravity * t);
                    pos = p.pos + p.vel * t + Vector3.down * (0.5f * p.gravity * t * t);
                }

                float size = Mathf.Lerp(p.size, p.endSize, k);
                // Short-lived sparks and flashes fade fast; the puffs and motes that last longer fade evenly.
                float fade = p.life >= 0.3f ? 1f - k : (1f - k) * (1f - k);
                Vector3 a, b;
                if (p.stretch > 0f && vel.sqrMagnitude > 0.01f)
                {
                    Vector3 d = vel - fwd * Vector3.Dot(vel, fwd);          // the streak lies in the screen plane
                    if (d.sqrMagnitude < 1e-6f) d = up;
                    d.Normalize();
                    a = d * (0.5f * Mathf.Max(size, p.stretch * vel.magnitude));
                    b = Vector3.Cross(fwd, d) * (0.5f * size);
                }
                else
                {
                    a = right * (0.5f * size);
                    b = up * (0.5f * size);
                }
                _verts[v] = pos - a - b;
                _verts[v + 1] = pos + a - b;
                _verts[v + 2] = pos + a + b;
                _verts[v + 3] = pos - a + b;
                Color32 c = p.color;
                c.a = (byte)(c.a * fade);
                _colours[v] = c; _colours[v + 1] = c; _colours[v + 2] = c; _colours[v + 3] = c;
            }
            Alive = alive;
            _mesh.vertices = _verts;
            _mesh.colors32 = _colours;
        }

        // ---- shared with the rift link view ----

        /// <summary>
        /// The additive light material (BeyondSight/ParticleAdd, 2026-11-29): light that adds to what is behind it.
        /// Null when the build does not carry the shader; the caller then falls back to the alpha material or draws nothing.
        /// </summary>
        internal static Material AdditiveMaterial(string name)
        {
            Shader shader = Shader.Find("BeyondSight/ParticleAdd");
            if (shader == null) return null;
            var mat = new Material(shader) { name = name, renderQueue = (int)RenderQueue.Transparent + 5 };
            mat.SetTexture("_MainTex", SoftDot(64));
            return mat;
        }

        /// <summary>How many particles the mesh can hold.</summary>
        public int Capacity => _p.Length;

        /// <summary>
        /// A built-in unlit shader that multiplies vertex colour and texture. Which one a Player build carries is
        /// checked at run time and written to the log, not assumed; the first one found is used. Null: none.
        /// </summary>
        internal static Shader FindUnlitShader()
        {
            foreach (var name in new[] { "Sprites/Default", "Particles/Standard Unlit", "Unlit/Transparent", "Universal Render Pipeline/Unlit" })
            {
                Shader shader = Shader.Find(name);
                if (shader != null) return shader;
            }
            return null;
        }

        /// <summary>A transparent, unlit material that draws vertex colour through the soft dot texture. Null: none.</summary>
        internal static Material UnlitMaterial(string name)
        {
            Shader shader = FindUnlitShader();
            if (shader == null) return null;
            var mat = new Material(shader) { name = name, renderQueue = (int)RenderQueue.Transparent };
            Texture2D tex = SoftDot(64);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            return mat;
        }

        // A white disc with a soft edge: solid to 55% of the radius, falling smoothly to nothing at the rim. A
        // puff keeps a readable core this way (a (1 - r^2)^2 dot is see-through over most of its quad). Own work,
        // made at run time; no file, no licence.
        internal static Texture2D SoftDot(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "SoftDot", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float f = Mathf.Clamp01((1f - r) / 0.45f);        // 1 inside r = 0.55, 0 at the rim
                    byte a = (byte)(255f * f * f * (3f - 2f * f));    // smoothstep
                    px[y * n + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }
    }

    /// <summary>
    /// What each guard's fire looks like. The colours follow the three shot materials; the shapes differ by the
    /// guard's role, so that a player can read from the effect what hit: the bolt is a heavy area shot (stone
    /// dust, jade sparks, the splash ring), the piercer a fast single-target bolt (a sharp flash and sparks thrown
    /// back along its path), the frost a slow pulse (cold mist and ice shards; a slowed enemy is tinted by its rig).
    /// Nothing here is a full-screen effect: no camera shake, no flash of the whole frame.
    /// Sizes were set against the game camera, where an enemy is about 40 pixels high: the first version (about
    /// half these sizes, pale dust on pale stone) could not be seen there (Evidence/Fx01_gamecam).
    /// </summary>
    public static class WeaponFx
    {
        public static readonly Color Bolt = new Color(0.55f, 0.95f, 0.85f);
        public static readonly Color Pierce = new Color(1f, 0.80f, 0.35f);
        public static readonly Color Frost = new Color(0.62f, 0.86f, 1f);
        public static readonly Color Dust = new Color(0.52f, 0.46f, 0.40f, 0.62f);
        public static readonly Color Chip = new Color(0.26f, 0.21f, 0.15f);
        public static readonly Color Ice = new Color(0.80f, 0.94f, 1f);
        public static readonly Color Flash = new Color(1f, 0.97f, 0.88f, 0.95f);

        // Visuals only. The rules have their own random source and never read this one.
        static readonly System.Random Rng = new System.Random(20261126);
        public static float Range(float a, float b) => a + (float)Rng.NextDouble() * (b - a);
        public static Vector3 Scatter(Vector3 around, float spread)
        {
            var r = new Vector3((float)Rng.NextDouble() * 2f - 1f, (float)Rng.NextDouble() * 2f - 1f, (float)Rng.NextDouble() * 2f - 1f);
            return (around + r * spread).normalized;
        }

        /// <summary>A short flash at the muzzle and three sparks down the barrel.</summary>
        public static void Muzzle(this BattleParticles p, Vector3 at, Vector3 dir, Color c)
        {
            FirstUse.Mark("fx:Muzzle");
            p.Emit(at, Vector3.zero, new Color(c.r, c.g, c.b, 0.9f), 0.9f, 0.08f, 0f, 0f, 0f, 0.25f);
            for (int i = 0; i < 3; i++)
                p.Emit(at, Scatter(dir, 0.25f) * Range(4f, 6f), c, 0.10f, 0.11f, 2f, 0f, 0.06f);
        }

        /// <summary>A dot a shot leaves behind; it only shrinks and fades.</summary>
        public static void TrailDot(this BattleParticles p, Vector3 at, Color c, float size, float life) {
            FirstUse.Mark("fx:TrailDot");
            p.Emit(at, Vector3.zero, new Color(c.r, c.g, c.b, 0.65f), size, life, 0f, 0f, 0f, size * 0.3f);
        }

        /// <summary>A bolt lands: stone dust, jade energy sparks, dark chips, the splash ring drawn by the caller.</summary>
        public static void BoltImpact(this BattleParticles p, Vector3 at)
        {
            FirstUse.Mark("fx:BoltImpact");
            p.Emit(at, Vector3.zero, Flash, 1.7f, 0.10f, 0f, 0f, 0f, 0.4f);
            for (int i = 0; i < 4; i++)
            {
                Vector3 v = Scatter(Vector3.up, 0.8f);
                v = new Vector3(v.x * 0.7f, Mathf.Abs(v.y) * 0.5f + 0.15f, v.z * 0.7f);
                p.Emit(at, v * Range(0.7f, 1.3f), Dust, Range(0.8f, 1.1f), Range(0.35f, 0.50f), 0f, 4f, 0f, Range(1.9f, 2.6f));
            }
            for (int i = 0; i < 14; i++)
            {
                Vector3 v = Scatter(Vector3.up, 0.75f);
                v.y = Mathf.Abs(v.y) + 0.25f;
                p.Emit(at, v * Range(4f, 7.5f), Bolt, 0.17f, Range(0.30f, 0.45f), 9.8f, 1.5f, 0.09f);
            }
            for (int i = 0; i < 8; i++)
            {
                Vector3 v = Scatter(Vector3.up, 0.8f);
                v.y = Mathf.Abs(v.y) + 0.2f;
                p.Emit(at, v * Range(2.5f, 5f), Chip, 0.12f, Range(0.38f, 0.55f), 12f, 0.5f, 0.05f);
            }
        }

        /// <summary>A piercer bolt lands: a sharp flash, sparks thrown back along the bolt's path, a streak through.</summary>
        public static void PierceImpact(this BattleParticles p, Vector3 at, Vector3 dir)
        {
            FirstUse.Mark("fx:PierceImpact");
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
            p.Emit(at, Vector3.zero, Flash, 1.1f, 0.08f, 0f, 0f, 0f, 0.15f);
            p.Emit(at - dir * 0.4f, dir * 16f, new Color(Pierce.r, Pierce.g, Pierce.b, 0.85f), 0.09f, 0.10f, 0f, 0f, 0.10f);
            for (int i = 0; i < 12; i++)
            {
                Vector3 v = Scatter(-dir, 0.7f);
                v.y = Mathf.Abs(v.y) * 0.6f + 0.15f;
                p.Emit(at, v * Range(7f, 13f), Pierce, 0.14f, Range(0.14f, 0.22f), 5f, 2f, 0.10f);
            }
        }

        /// <summary>A frost pulse lands: cold mist that rises, ice motes that hang, shards thrown out flat.</summary>
        public static void FrostImpact(this BattleParticles p, Vector3 at)
        {
            FirstUse.Mark("fx:FrostImpact");
            for (int i = 0; i < 4; i++)
            {
                Vector3 v = Scatter(Vector3.up, 1f);
                v = new Vector3(v.x, Mathf.Abs(v.y) * 0.4f + 0.1f, v.z);
                p.Emit(at, v * Range(0.6f, 1.1f), new Color(0.66f, 0.88f, 1f, 0.55f), Range(0.6f, 0.8f), Range(0.40f, 0.55f), -0.4f, 5f, 0f, Range(1.8f, 2.3f));
            }
            for (int i = 0; i < 12; i++)
                p.Emit(at, Scatter(Vector3.up, 1f) * Range(0.5f, 1.7f), Ice, 0.14f, Range(0.50f, 0.80f), -0.6f, 2f);
            for (int i = 0; i < 8; i++)
            {
                Vector3 v = Scatter(Vector3.up, 1f);
                v = new Vector3(v.x, Mathf.Abs(v.y) * 0.35f + 0.1f, v.z);
                p.Emit(at, v * Range(3f, 4.8f), Frost, 0.15f, 0.30f, 6f, 0.5f, 0.07f);
            }
        }

        // ---- blows on a guard ----

        /// <summary>A blow lands on a guard: stone dust knocked off and dark chips, no flash of the whole frame.</summary>
        public static void GuardBlow(this BattleParticles p, Vector3 at, float strength = 1f)
        {
            FirstUse.Mark("fx:GuardBlow");
            int puffs = strength >= 1.5f ? 5 : 3;
            for (int i = 0; i < puffs; i++)
            {
                Vector3 v = Scatter(Vector3.up, 0.9f);
                v = new Vector3(v.x * 0.8f, Mathf.Abs(v.y) * 0.6f + 0.2f, v.z * 0.8f);
                p.Emit(at, v * Range(0.8f, 1.5f), Dust, Range(0.7f, 1.0f) * strength, Range(0.35f, 0.5f), 0f, 4f, 0f, Range(1.8f, 2.5f) * strength);
            }
            for (int i = 0; i < (strength >= 1.5f ? 14 : 7); i++)
            {
                Vector3 v = Scatter(Vector3.up, 0.9f);
                v.y = Mathf.Abs(v.y) + 0.3f;
                p.Emit(at, v * Range(2.5f, 5.5f) * strength, Chip, 0.13f, Range(0.35f, 0.55f), 12f, 0.5f, 0.05f);
            }
        }

        // ---- the rift link ----

        public static readonly Color Rift = new Color(0.15f, 0.90f, 0.95f);      // jade, the gate's own glow
        public static readonly Color RiftAmber = new Color(1.0f, 0.72f, 0.26f);  // a pair that is only being picked

        /// <summary>
        /// A mote drawn into a gate's opening. It starts on the lane, mostly behind the opening (where the units
        /// come from), a few in front, and moves straight to the middle of the opening, where it shrinks away.
        /// </summary>
        public static void RiftDrawIn(this BattleParticles p, Vector3 mouth, Vector3 lane, float radius, float life, Color c, float size, float alpha)
        {
            FirstUse.Mark("fx:RiftDrawIn");
            Vector3 r = Scatter(Vector3.up, 1f);
            r.y = Mathf.Abs(r.y) * 0.6f;
            float along = Range(0.2f, 1f) > 0.25f ? Range(0.5f, 1.5f) : Range(-0.6f, -0.2f);
            Vector3 at = mouth - lane * (along * radius) + r * Range(0.25f, 1f) * radius;
            Vector3 to = mouth - at;
            p.Emit(at, to / life, new Color(c.r, c.g, c.b, alpha), size, life, 0f, 0f, 0.05f, size * 0.3f);
        }

        /// <summary>The exit of an open link lets a stream out: a mote leaves the opening along the lane and fades.</summary>
        public static void RiftFlowOut(this BattleParticles p, Vector3 mouth, Vector3 lane)
        {
            FirstUse.Mark("fx:RiftFlowOut");
            Vector3 v = lane * Range(2.2f, 4f) + Scatter(Vector3.up, 1f) * Range(0.2f, 0.9f);
            v.y = Mathf.Abs(v.y) * 0.5f;
            p.Emit(mouth + Scatter(Vector3.up, 1f) * 0.2f, v, new Color(Rift.r, Rift.g, Rift.b, 0.85f), 0.16f, Range(0.4f, 0.6f), -0.3f, 1.5f, 0.05f, 0.05f);
        }

        /// <summary>A unit goes into the entry: what is left of it on this side is pulled into the opening.</summary>
        public static void RiftSwallow(this BattleParticles p, Vector3 from, Vector3 mouth)
        {
            FirstUse.Mark("fx:RiftSwallow");
            for (int i = 0; i < 14; i++)
            {
                Vector3 at = from + Scatter(Vector3.up, 1f) * Range(0.2f, 0.8f);
                Vector3 to = mouth - at;
                float life = Range(0.14f, 0.24f);
                p.Emit(at, to / life, new Color(Rift.r, Rift.g, Rift.b, 0.9f), Range(0.12f, 0.20f), life, 0f, 0f, 0.05f, 0.04f);
            }
        }

        /// <summary>
        /// While a unit is being drawn into the entry (2026-11-28, piece by piece): two motes leave it for the opening.
        /// Called every few hundredths of a second for as long as that takes.
        /// </summary>
        public static void RiftDraw(this BattleParticles p, Vector3 from, Vector3 mouth)
        {
            FirstUse.Mark("fx:RiftDraw");
            for (int i = 0; i < 3; i++)
            {
                Vector3 at = from + Scatter(Vector3.up, 1f) * Range(0.2f, 0.9f);
                float life = Range(0.18f, 0.30f);
                p.Emit(at, (mouth - at) / life, new Color(Rift.r, Rift.g, Rift.b, 0.9f), Range(0.16f, 0.26f), life, 0f, 0f, 0.06f, 0.05f);
            }
        }

        /// <summary>A unit comes out of the exit: jade motes fall from the opening to where it stands and scatter.</summary>
        public static void RiftArrive(this BattleParticles p, Vector3 mouth, Vector3 at)
        {
            FirstUse.Mark("fx:RiftArrive");
            Vector3 drop = at - mouth;
            for (int i = 0; i < 14; i++)
            {
                Vector3 side = Scatter(Vector3.up, 1f);
                side.y = Mathf.Abs(side.y) * 0.3f;
                p.Emit(mouth + side * 0.25f, drop * 5f + side * Range(0.5f, 1.5f), new Color(Rift.r, Rift.g, Rift.b, 0.9f),
                    Range(0.12f, 0.19f), Range(0.16f, 0.26f), 0f, 0f, 0.06f, 0.05f);
            }
        }
    }
}
