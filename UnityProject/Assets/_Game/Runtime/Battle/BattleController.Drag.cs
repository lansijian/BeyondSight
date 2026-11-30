// Dragging a guard from its card onto a pad (2026-11-27).
//
// Until now a guard was placed in three clicks: the card, the pad, "确认部署" (or Enter). That way still works and
// is the fallback; this is the way the game expects. A press on a card that moves more than a few pixels becomes a
// drag:
//   the guard's own model walks with the mouse as a hologram (BeyondSight/Hologram: its edges and scanlines, nothing
//   solid), on the ground under the cursor;
//   over a pad it snaps to it: the pad's disc lights (jade: can be placed; amber: short of crystals; red: occupied
//   or locked), the guard's range is drawn round it, and the stretches of every lane inside that range light up, so
//   the roads it would cover can be read before it is placed;
//   released on a pad it can stand on, it is placed at once: three commands to the rules (choose the type, preview
//   the pad, confirm), which is what the three clicks sent. The rules take the crystals at the confirm and nowhere
//   earlier: a drag that is let go anywhere else has cost nothing.
//   right-click or Esc lets go of it.
// The mouse belongs to the drag while it lasts: no world click is read, so no gate is picked and no pad is
// selected under it. A release outside the window (the interface never hears of it) ends the drag with nothing
// placed. Events are read in OnGUI (DragEvents, before anything is drawn); the hologram's place is found in Update
// (UpdateDrag, from UpdateGhost), like the preview of the click way.
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using UnityEngine;
using EventType = UnityEngine.EventType;

namespace BeyondSight.Battle
{
    public sealed partial class BattleController
    {
        enum DragPhase { None, Pressed, Dragging }
        DragPhase _drag;
        int _dragType = -1;                 // the guard on the card that was pressed
        Vector2 _dragStart;                 // where it was pressed (interface coordinates)
        const float DragStartPx = 7f;       // interface pixels (at the reference size) before a press is a drag
        int _dragSlot = -1;                 // the pad the hologram has snapped to, -1 when it is over open ground
        int _dragVerdict;                   // 0 can be placed, 1 short of crystals, 2 occupied, 3 locked
        int _droppedSlot = -1;              // the pad a guard was just dropped on (UpdatePreview: nothing is said about it while the pointer stays)
        readonly GameObject[] _ghosts = new GameObject[3];
        Material _holo, _padWarn;
        Rect[] _cardRects;                  // the cards, as drawn (DrawCards)

        /// <summary>True from the press on a card that becomes a drag until it is let go.</summary>
        bool DragActive => _drag != DragPhase.None;

        // The drag's own reading of the mouse, once for each event, before the interface draws.
        void DragEvents()
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown && e.type != EventType.MouseUp && e.type != EventType.MouseDrag) return;
            if (_state == null || _state.Result != RunResult.Running || _paused || _upgrade.IsOpen) { if (DragActive) CancelDrag(); return; }
            if (e.type == EventType.MouseDown && e.button == 1)
            {
                if (DragActive) { CancelDrag(); e.Use(); }
                return;
            }
            if (e.button != 0) return;
            if (e.type == EventType.MouseDown)
            {
                if (DragActive) return;     // a second press while one is on: the first stays
                // CanBuild: a preparation, and a wave too since 2026-11-28 (RulesConfig.buildInWave).
                if (!_state.CanBuild || _cardRects == null) return;
                for (int i = 0; i < _cardRects.Length && i < _state.Config.guards.Length; i++)
                    if (_cardRects[i].Contains(e.mousePosition))
                    {
                        _drag = DragPhase.Pressed; _dragType = i; _dragStart = e.mousePosition;
                        return;             // the event is left to HudSkin.Click: a press and release without moving picks the card
                    }
                return;
            }
            if (!DragActive) return;
            if (e.type == EventType.MouseDrag)
            {
                if (_drag == DragPhase.Pressed && Vector2.Distance(e.mousePosition, _dragStart) > DragStartPx * HudSkin.S)
                {
                    _drag = DragPhase.Dragging;
                    Snd("ui_click");     // the card is picked up; a drop that places plays "ui_place", one that cannot "ui_reject"
                    HudSkin.ForgetPress();  // the release at the end of the drag is a drop, not a click on the card
                    if (_state.PendingSlot >= 0) Send(CommandType.CancelSelection);   // the click way's preview gives way
                }
                if (_drag == DragPhase.Dragging) e.Use();
                return;
            }
            // MouseUp
            if (_drag == DragPhase.Dragging) { DropDrag(); e.Use(); }
            else _drag = DragPhase.None;    // a click on the card: HudSkin.Click reads the release
        }

        // The drag's state for this frame: the pad under the mouse, the verdict, the hologram's place.
        void UpdateDrag()
        {
            var g = _state.Config.guards[_dragType];
            Vector2 mouse = new Vector2(BattleInput.mousePosition.x, BattleInput.mousePosition.y);
            int slot = PickSlot(mouse, PickPx(84f));
            int verdict = 0;
            if (slot >= 0)
            {
                if (_state.Guards[slot] != null) verdict = 2;
                else if (!_state.SlotUnlocked[slot]) verdict = 3;
                else if (_state.Crystals < g.cost) verdict = 1;
            }
            _dragSlot = slot;
            _dragVerdict = verdict;
            _previewSlot = slot;
            _previewValid = slot >= 0 && (verdict == 0 || verdict == 1);
            // The pad's disc, as in the click way: jade, amber or red.
            if (slot >= 0)
            {
                if (_padWarn == null) _padWarn = new Material(_padBad) { color = new Color(0.95f, 0.62f, 0.16f) };
                Vector3 pos = WorldMap.ToWorld(Battlefield.Slots[slot].pos, WorldMap.SlotHeight(slot));
                _pad.SetActive(true);
                _pad.GetComponent<Renderer>().sharedMaterial = verdict == 0 ? _padOk : verdict == 1 ? _padWarn : _padBad;
                _pad.transform.position = pos + Vector3.up * 0.15f;
            }
            else _pad.SetActive(false);
            _body.SetActive(false);         // the real model stands in for the placeholder
            var ghost = GhostFor(_dragType);
            if (ghost == null) return;
            ghost.SetActive(true);
            Color tint = slot < 0 ? new Color(1f, 0.45f, 0.40f, 1f) : verdict == 0 ? new Color(0.45f, 1f, 0.8f, 1f)
                          : verdict == 1 ? new Color(1f, 0.74f, 0.30f, 1f) : new Color(1f, 0.40f, 0.35f, 1f);
            if (_holo != null) _holo.SetColor(ColorId, tint);
            if (slot >= 0) ghost.transform.position = WorldMap.ToWorld(Battlefield.Slots[slot].pos, WorldMap.SlotHeight(slot) + 0.12f);
            else
            {
                // Open ground: on a level plane at the height of the pad nearest the cursor, so that the hologram
                // walks on the terrace it is over and not through it.
                float h = 0.5f;
                int near = PickSlot(mouse, PickPx(320f));
                if (near >= 0) h = WorldMap.SlotHeight(near);
                Ray ray = _cam.ScreenPointToRay(BattleInput.mousePosition);
                var plane = new Plane(Vector3.up, new Vector3(0f, h + 0.12f, 0f));
                if (plane.Raycast(ray, out float dist)) ghost.transform.position = ray.GetPoint(dist);
            }
        }

        // The hologram of a guard: its own model with every surface drawn by the hologram shader. One a type, made
        // the first time it is dragged and kept.
        GameObject GhostFor(int type)
        {
            if (_holo == null)
            {
                var shader = Shader.Find("BeyondSight/Hologram");
                if (shader != null) _holo = new Material(shader);
            }
            var go = _ghosts[type];
            if (go != null) return go;
            var prefab = _towerPrefabs[type];
            if (prefab == null || _holo == null) return null;
            FirstUse.Mark("ghost:" + _state.Config.guards[type].id);
            go = Instantiate(prefab, _root);
            go.name = "DragGhost_" + _state.Config.guards[type].id;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterial = _holo;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            go.SetActive(false);
            _ghosts[type] = go;
            return go;
        }

        void HideDragViews()
        {
            for (int i = 0; i < _ghosts.Length; i++) if (_ghosts[i] != null) _ghosts[i].SetActive(false);
            _pad.SetActive(false);
            _dragSlot = -1;
            _previewSlot = -1;
        }

        void CancelDrag()
        {
            if (!DragActive) return;
            _drag = DragPhase.None;
            HideDragViews();
        }

        // The mouse was let go during a drag: placed if it is on a pad the guard can stand on, otherwise let go
        // with nothing spent. Read where the mouse is now, not where it was at the last frame.
        void DropDrag()
        {
            UpdateDrag();
            int slot = _dragSlot, verdict = _dragVerdict, type = _dragType;
            _drag = DragPhase.None;
            HideDragViews();
            if (slot < 0) return;                              // open ground, a panel, off the field: nothing happens
            if (verdict == 2) { Toast("这个塔位已有守卫", null, true); Snd("ui_reject"); return; }
            if (verdict == 3) { Toast("这个塔位还没有解锁", null, true); Snd("ui_reject"); return; }
            if (verdict == 1) { Toast("晶石不足，还差 " + (_state.Config.guards[type].cost - _state.Crystals), null, true); Snd("ui_reject"); return; }
            if (!_state.CanBuild) { Toast("潮汐中不能部署", null, true); return; }
            // The same three commands the click way sends; the rules take the crystals at the confirm.
            if (Send(CommandType.SelectGuardType, type) && Send(CommandType.PreviewPlacement, slot))
            {
                Send(CommandType.ConfirmPlacement);
                _droppedSlot = slot;             // the card stays the chosen one; its hover word on this pad waits (UpdatePreview)
            }
        }

        // Called from Update. The release of a drag is read by the interface (DragEvents, MouseUp), which runs after
        // Update in its frame: so the first frame without the button is that release, and nothing is done. A second
        // frame without it while the drag is still on means the interface never heard of the release (it happened
        // outside the window): the drag is let go, and nothing is placed by it.
        int _dragNoButton;
        void DragWatchdog()
        {
            if (!DragActive || BattleInput.GetMouseButton(0)) { _dragNoButton = 0; return; }
            if (++_dragNoButton >= 2) CancelDrag();
        }

        // The stretches of the lanes inside the range of the guard being placed or dragged, lit from above: where
        // its shots would reach. Drawn in the interface, over the roads.
        void DrawLaneCoverage(int slot)
        {
            var g = _state.Config.guards[DragActive ? _dragType : _state.SelectedGuardType];
            Vec2 at = Battlefield.Slots[slot].pos;
            float range = g.range;
            Color c = new Color(BattleFx.Teal.r, BattleFx.Teal.g, BattleFx.Teal.b, 0.6f);
            const float Step = 0.3f;                          // rules units between two points of a lane
            for (int l = 0; l < Battlefield.Lanes.Length; l++)
            {
                var lane = Battlefield.Lanes[l];
                Vector2 from = Vector2.zero;
                bool run = false;                             // inside the range, and the point before was on screen
                for (float s = 0f; s <= lane.totalLength + Step; s += Step)
                {
                    float ss = Mathf.Min(s, lane.totalLength);
                    bool inside = s <= lane.totalLength && Vec2.Distance(lane.PointAt(ss), at) <= range;
                    if (!inside) { run = false; continue; }
                    Vector3 sp = _cam.WorldToScreenPoint(WorldMap.LaneWorld(l, ss));
                    if (sp.z <= 0f) { run = false; continue; }
                    var to = new Vector2(sp.x, Screen.height - sp.y);
                    if (run) HudDraw.ScreenLine(from, to, 7f, c);
                    from = to;
                    run = true;
                }
            }
        }
    }
}
