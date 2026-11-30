// The pad before the core, and what hides it (2026-11-29, the Polish Phase).
//
// The seventh pad (slot 6) stands 6.6 m before the core, on the core's far side from the camera: from the game
// camera the top of the core machine (about 5.8 m) lies on the line of sight to the pad, and the pad's near half and
// the foot of a guard on it are behind it (OPEN_DECISIONS item 37, entry 18). The pad's place is kept: what it covers
// in the rules is the middle lane before the core. Three things make it usable all the same, and none of them is
// rule state:
//   - while the pad is free, can be built on and is hidden, a jade ring is drawn over whatever stands before it;
//   - while the pad is what the player is looking at (hovered, dragged over, chosen), or the guard on it was just
//     hurt, or it is the pad the Boss is about to strike, and it is hidden: the core machine goes translucent, to a
//     third (the copies of its materials that blend instead of writing depth; made once);
//   - a click or a drag finds the pad by the lowest point above it that is in sight (PickPoint).
// With the camera turned (TacticalCamera) the pad is in sight and none of this shows. -bsXray0 takes all three away.
// -bsHoverSlot <n> holds a pad hovered, for a capture (evidence).
using System.Collections.Generic;
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeyondSight.Battle
{
    public sealed partial class BattleController
    {
        const int CorePad = 6;                     // the pad before the core (Battlefield.Slots)
        static readonly bool XrayOff = ShotRunner.Has("-bsXray0");
        int _hoverSlot = -1;                       // -bsHoverSlot: a pad held as hovered, for evidence

        Bounds _coreBox;                           // the core machine's bounds in the world, a little shrunk
        bool _coreBoxKnown;
        Renderer[] _coreSolid;                     // the machine's renderers that can be made translucent
        Material[][] _coreOwn, _coreGhost;
        Color[] _ghostBase;                        // each ghost material's colour as its own has it (alpha included)
        ShadowCastingMode[] _coreShadows;
        float _coreGhostK = -1f;                   // how translucent the machine is drawn (0..1); -1: not yet

        /// <summary>True when the core machine stands between the camera and a world point.</summary>
        bool CoreHides(Vector3 world)
        {
            if (_cam == null || !_coreBoxKnown) return false;
            return SegmentHitsBox(_cam.transform.position, world, _coreBox);
        }

        // The segment from a to b against a box (the slab test). Ends inside the box count; a segment that only touches a face does not matter here.
        static bool SegmentHitsBox(Vector3 a, Vector3 b, Bounds box)
        {
            Vector3 d = b - a, min = box.min, max = box.max;
            float t0 = 0f, t1 = 1f;
            for (int i = 0; i < 3; i++)
            {
                if (Mathf.Abs(d[i]) < 1e-6f) { if (a[i] < min[i] || a[i] > max[i]) return false; continue; }
                float inv = 1f / d[i], ta = (min[i] - a[i]) * inv, tb = (max[i] - a[i]) * inv;
                if (ta > tb) { float t = ta; ta = tb; tb = t; }
                if (ta > t0) t0 = ta;
                if (tb < t1) t1 = tb;
                if (t0 > t1) return false;
            }
            return t1 > 0f && t0 < 1f;
        }

        /// <summary>
        /// The point a pad is found by: the pad itself, or, where the core hides that, the lowest point above it that
        /// is in sight (the part of the pad, or of a guard on it, that can be seen over the core).
        /// </summary>
        Vector3 PickPoint(int slot)
        {
            Vector3 p = TowerPos(slot);
            if (slot != CorePad || XrayOff || !CoreHides(p + Vector3.up * 0.3f)) return p;
            for (float h = 0.5f; h <= 4f; h += 0.25f)
                if (!CoreHides(p + Vector3.up * h)) return p + Vector3.up * h;
            return p + Vector3.up * 3f;
        }

        bool PadHidden => !XrayOff && CoreHides(TowerPos(CorePad) + Vector3.up * 0.3f);

        /// <summary>True while the pad before the core is free and a guard could be put on it.</summary>
        bool CorePadFree => _state.Result == RunResult.Running && _state.Guards[CorePad] == null && _state.SlotUnlocked[CorePad] &&
                            (_state.Phase == RunPhase.Prep || _state.CanBuild);

        // The machine's bounds and its translucent copies, made the first time they are needed.
        void EnsureCoreGhost()
        {
            if (_coreSolid != null) return;
            _coreSolid = new Renderer[0];
            FindCore();
            if (_core == null) return;
            var renderers = new List<Renderer>();
            var own = new List<Material[]>();
            var ghost = new List<Material[]>();
            var shadows = new List<ShadowCastingMode>();
            var bases = new List<Color>();
            Bounds box = default(Bounds);
            bool first = true;
            foreach (var r in _core.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                if (first) { box = r.bounds; first = false; } else box.Encapsulate(r.bounds);
                Material[] ms = r.sharedMaterials;
                var g = new Material[ms.Length];
                bool any = false;
                for (int i = 0; i < ms.Length; i++)
                {
                    Material m = ms[i];
                    // Only the standard lit surface is given a blending copy; anything drawn by a shader of the project's own stays as it is.
                    if (m == null || m.shader == null || m.shader.name != "Universal Render Pipeline/Lit") { g[i] = m; continue; }
                    var c = new Material(m) { name = m.name + "_ghost", renderQueue = (int)RenderQueue.Transparent };
                    c.SetFloat("_Surface", 1f);
                    c.SetFloat("_Blend", 0f);
                    c.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    c.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    c.SetInt("_ZWrite", 0);
                    c.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    g[i] = c;
                    bases.Add(m.GetColor(BaseColorId));
                    any = true;
                }
                if (!any) continue;
                renderers.Add(r); own.Add(ms); ghost.Add(g); shadows.Add(r.shadowCastingMode);
            }
            _coreSolid = renderers.ToArray();
            _coreOwn = own.ToArray();
            _coreGhost = ghost.ToArray();
            _coreShadows = shadows.ToArray();
            _ghostBase = bases.ToArray();
            // A little inside the machine: a line that only grazes its bounds does not hide the point it is drawn to.
            Vector3 shrink = Vector3.Max(box.extents - Vector3.one * 0.25f, box.extents * 0.5f);
            _coreBox = new Bounds(box.center, shrink * 2f);
            _coreBoxKnown = true;
            Debug.Log("[BATTLE] the core machine: " + _coreSolid.Length + " renderers, " + _ghostBase.Length + " materials that can be made translucent; bounds " + box.size.ToString("0.0") +
                      " at " + box.center.ToString("0.0") + "; the pad before it is " + (PadHidden ? "hidden from the camera" : "in sight from the camera"));
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        // Called once a frame from Update.
        void UpdateCoreGhost(float dt)
        {
            if (XrayOff) return;
            EnsureCoreGhost();
            if (_coreSolid.Length == 0) return;
            bool look = _previewSlot == CorePad || _state.PendingSlot == CorePad;
            bool hurt = _guardHurtUntil[CorePad] > Time.time || (_state.BossSlamTelegraph && _state.BossSlamSlot == CorePad);
            float want = PadHidden && (look || hurt) ? 1f : 0f;
            if (_coreGhostK < 0f) _coreGhostK = 0f;
            _coreGhostK += (want - _coreGhostK) * (1f - Mathf.Exp(-dt / 0.12f));
            if (Mathf.Abs(_coreGhostK - _ghostDrawn) < 0.004f && (_coreGhostK < 0.02f) == (_ghostDrawn < 0.02f)) return;
            DrawCoreGhost(_coreGhostK);
        }
        float _ghostDrawn = -1f;

        // 0: the machine as it was built. Above 0: the blending copies, their colour's alpha taken down with it, and no shadow.
        void DrawCoreGhost(float k)
        {
            _ghostDrawn = k;
            bool ghost = k >= 0.02f;
            float alpha = 1f - 0.68f * k;
            for (int i = 0; i < _coreSolid.Length; i++)
            {
                Renderer r = _coreSolid[i];
                if (r == null) continue;
                r.sharedMaterials = ghost ? _coreGhost[i] : _coreOwn[i];
                r.shadowCastingMode = ghost ? ShadowCastingMode.Off : _coreShadows[i];
            }
            if (ghost)
            {
                int n = 0;
                for (int i = 0; i < _coreGhost.Length; i++)
                    for (int j = 0; j < _coreGhost[i].Length; j++)
                    {
                        Material m = _coreGhost[i][j];
                        if (m == null || !m.HasProperty(BaseColorId)) continue;
                        Color c = _ghostBase[n++];
                        m.SetColor(BaseColorId, new Color(c.r, c.g, c.b, c.a * alpha));
                    }
            }
        }
    }
}
