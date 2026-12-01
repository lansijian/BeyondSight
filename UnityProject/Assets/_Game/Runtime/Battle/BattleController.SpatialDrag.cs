// The drag of a guard card by the pointer in the room (AR03-H2, 2026-12-01): what the PC's drag shows, shown where the
// pointer's ray is. BattleController.Drag.cs reads the mouse and the interface for its own drag; the spatial
// interface (Ar/ArBattleInterface.cs) reads the ray and calls this with the pad the ray is on. The same hologram of
// the guard, the same disc on the pad — jade when the guard can stand there, amber when the crystals are short, red
// when the pad is taken or locked — and the guard's range as a ring on the ground.
//
// Nothing is changed by the showing: the crystals are taken by the rules when the release sends ArDeploy, and an
// illegal release is refused by them (the reason is toasted as every refused order is).
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using UnityEngine;

namespace BeyondSight.Battle
{
    public sealed partial class BattleController
    {
        LineRenderer _arRange;
        Material _arRangeMaterial;

        /// <summary>
        /// Shows the guard of a card being dragged: the disc and the hologram on the pad the ray is on (slot, -1 when
        /// it is over open ground, where the hologram stands at ground), and the guard's range. Returns the rules'
        /// verdict for that pad: 0 it can stand there, 1 short of crystals, 2 occupied, 3 locked.
        /// </summary>
        public int ArDragShow(int type, int slot, Vector3 ground)
        {
            if (_state == null || type < 0 || type >= _state.Config.guards.Length) return 0;
            var g = _state.Config.guards[type];
            int verdict = 0;
            if (slot >= 0 && slot < _state.Guards.Length)
            {
                if (_state.Guards[slot] != null) verdict = 2;
                else if (!_state.SlotUnlocked[slot]) verdict = 3;
                else if (_state.Crystals < g.cost) verdict = 1;
            }
            if (slot >= 0)
            {
                if (_padWarn == null) _padWarn = new Material(_padBad) { color = new Color(0.95f, 0.62f, 0.16f) };
                _pad.SetActive(true);
                _pad.GetComponent<Renderer>().sharedMaterial = verdict == 0 ? _padOk : verdict == 1 ? _padWarn : _padBad;
                _pad.transform.position = WorldMap.ToWorld(Battlefield.Slots[slot].pos, WorldMap.SlotHeight(slot)) + Vector3.up * 0.15f;
            }
            else _pad.SetActive(false);
            GameObject ghost = GhostFor(type);
            Vector3 at = ground;
            if (slot >= 0) at = WorldMap.ToWorld(Battlefield.Slots[slot].pos, WorldMap.SlotHeight(slot) + 0.12f);
            if (ghost != null)
            {
                ghost.SetActive(true);
                ghost.transform.position = at;
                Color tint = slot < 0 ? new Color(1f, 0.45f, 0.40f, 1f) : verdict == 0 ? new Color(0.45f, 1f, 0.8f, 1f)
                              : verdict == 1 ? new Color(1f, 0.74f, 0.30f, 1f) : new Color(1f, 0.40f, 0.35f, 1f);
                if (_holo != null) _holo.SetColor(ColorId, tint);
            }
            DrawArRange(at, g.range * WorldMap.S, slot < 0 ? new Color(1f, 0.45f, 0.40f, 0.6f) : verdict == 0 ? new Color(0.45f, 1f, 0.8f, 0.8f) : new Color(1f, 0.45f, 0.35f, 0.8f));
            return verdict;
        }

        /// <summary>Hides everything the drag showed: after a drop, a cancel or a loss of the pointer.</summary>
        public void ArDragHide()
        {
            if (_drag == DragPhase.None) HideDragViews();
            if (_arRange != null) _arRange.enabled = false;
        }

        /// <summary>What a refused drop says, as the PC's drag says it (BattleController.Drag.cs, DropDrag).</summary>
        public string ArDragVerdict(int type, int verdict)
        {
            if (_state == null || type < 0 || type >= _state.Config.guards.Length) return " ";
            if (verdict == 2) return "这个塔位已有守卫";
            if (verdict == 3) return "这个塔位还没有解锁";
            if (verdict == 1) return "晶石不足，还差 " + (_state.Config.guards[type].cost - _state.Crystals);
            return " ";
        }

        /// <summary>The cost of a guard, for the drag's line: "震弩 · 晶石 20".</summary>
        public string ArDragCost(int type)
        {
            if (_state == null || type < 0 || type >= _state.Config.guards.Length) return " ";
            return _state.Config.guards[type].name + " · 晶石 " + _state.Config.guards[type].cost;
        }

        /// <summary>A ring of the guard's range on the ground round the hologram: a line of 72 points, world space, at the scene's root (never under the scaled rig).</summary>
        void DrawArRange(Vector3 centre, float radius, Color colour)
        {
            // Not without a graphics device: a line renderer drawn by the null device of a batch run crashes Unity.
            if (radius <= 0.01f || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if (_arRange == null)
            {
                var go = new GameObject("ArRangeRing");
                _arRange = go.AddComponent<LineRenderer>();
                _arRange.useWorldSpace = true;
                _arRange.loop = true;
                _arRange.startWidth = 0.06f;
                _arRange.endWidth = 0.06f;
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null) { _arRangeMaterial = new Material(shader); _arRange.material = _arRangeMaterial; }
                _arRange.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _arRange.receiveShadows = false;
                const int n = 72;
                _arRange.positionCount = n;
            }
            const int count = 72;
            for (int i = 0; i < count; i++)
            {
                float a = i / (float)count * Mathf.PI * 2f;
                _arRange.SetPosition(i, centre + new Vector3(Mathf.Cos(a) * radius, 0.02f, Mathf.Sin(a) * radius));
            }
            if (_arRangeMaterial != null) _arRangeMaterial.color = colour;
            _arRange.enabled = true;
        }
    }
}
