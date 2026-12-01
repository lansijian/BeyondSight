// The battle's interface in the room (AR03, 2026-11-30; the pointer's click and drag since AR03-H2, fixed panels since
// AR03-H3, 2026-12-01): Unity's own uGUI with TextMeshPro, in world space, hit by the pointer's ray. On a spatial
// launch it stands in place of what the PC draws on the screen.
//
// Where it stands: every panel is a world-space canvas under the rig placement (BattlefieldSpace, rule 2), so it
// has its size in real metres whatever the battlefield's scale, and its local position is a tracking-space value.
//
// FIXED (AR03-H3): the tray and the order beside it are put once, when the battlefield is placed — before the
// battlefield's near edge, facing where the head was then — and from then on their position, rotation and scale are
// never written again: the head may turn, the Station may move, the tray stands in the room with the battlefield.
// (H2 let the tray follow the head with a lag; on the device the whole interface swung with the Station in the
// player's hand.) The pad's panel and the rift panel stand by their pad and their gate; the cards and the result
// stand where they opened. None of them follows anything.
//
// How it is used: nothing here needs a keyboard or a mouse. The pointer is the Station Pro's controller ray on a
// device and the mouse in the simulator, and it is used the way a mouse is:
//   a button under the ray lights up; the button is pressed when the primary button goes down on it and let go
//   while it is still under the ray — one press, one order;
//   a guard card that is pressed and carried away is dragged: the hologram of the guard and its range follow the
//   ray, and the release on a pad deploys it there (the rules refuse an illegal place and spend nothing);
//   the cancel key (back) lets go of what was under way, one thing at a time; a pointer that stops tracking cancels
//   a drag.
// The hit of the ray is about this frame: the controller's hover is updated before this reads the frame, and the
// same ray that is drawn is the one that hits the panels, the pads and the gates (SpatialBattlefieldView).
//
// What it may do: only what BattleController.Spatial exposes; every order goes through the rules.
using System;
using System.Collections.Generic;
using BeyondSight.Battle;
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using BeyondSight.Spatial;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BeyondSight.Ar
{
    public sealed class ArBattleInterface : MonoBehaviour
    {
        /// <summary>The panel under the pointer's ray in this frame (null: none).</summary>
        public ArPanel Hovered { get; private set; }

        /// <summary>The name of that button.</summary>
        public string HoveredButton => _hoverButton != null ? _hoverButton.Name : null;

        /// <summary>True when a button stands under the pointer's ray.</summary>
        public bool UnderRay { get; private set; }

        /// <summary>How far along the ray that button stands, in real metres; infinite when none does.</summary>
        public float UnderRayDistance { get; private set; } = float.PositiveInfinity;

        public ArSnapshot Snapshot { get; private set; }

        public SpatialBattlefieldController Controller { get; private set; }

        /// <summary>The rig placement: every panel is a child of it.</summary>
        public Transform Root => _root;

        public ArPanel Console => _console;
        public ArPanel Context => _context;
        public ArPanel Rift => _rift;
        public ArPanel Modal => _modal;
        public ArPanel Orders => _orders;

        /// <summary>Where the tray stands in the room and what it faces (set once, when the battlefield is placed).</summary>
        public Vector3 TrayPosition => _trayAt;
        public Quaternion TrayRotation => _trayRot;
        public Vector3 TrayScale => _console.Transform.localScale;
        public bool TrayFixed { get; private set; }

        /// <summary>The pad or gate the context / rift panel is open on (null: closed).</summary>
        public SpatialTarget? ContextTarget => _contextTarget;
        public SpatialTarget? RiftTarget => _riftTarget;
        public bool RiftForced => _riftForced;

        /// <summary>
        /// The guard card that is chosen (-1: none). While one is chosen, a click on an empty pad sets that guard
        /// there at once — click the card, point at the pad, click — and the card stays chosen for the next pad.
        /// Clicking the chosen card again lets the choice go.
        /// </summary>
        public int ArmedCard => _armedCard;
        int _armedCard = -1;

        /// <summary>A guard card is being dragged by the ray: the hologram follows it until the release.</summary>
        public bool DraggingCard => _dragging;

        /// <summary>For tests and the overlay: the drag's verdict for the pad under the ray (-1: over no pad).</summary>
        public int DragVerdict => _dragging ? _dragVerdict : -1;

        /// <summary>For tests: how many drops released a guard on a pad (legal or not).</summary>
        public int Drops { get; private set; }

        /// <summary>For tests and the log: the last click (panel and button) and the last press of the primary button.</summary>
        public string LastClick { get; private set; } = "";

        /// <summary>A button was pressed: its panel and its name (for a sound, or a test).</summary>
        public event Action<ArPanel, string> Pressed;

        Transform _root;
        BattlefieldSpace _space;
        BattleController _battle;
        ArPanel _console, _context, _rift, _modal, _orders;
        readonly List<ArPanel> _order = new List<ArPanel>();   // hit test order: the modal panel first, the console last
        Sprite _round;
        SpatialTarget? _contextTarget;
        SpatialTarget? _riftTarget;
        bool _riftForced;
        ArButton _hoverButton, _pressButton;
        Pose _pressRay;
        bool _modalWasOpen;
        Vector3 _modalAt;
        Vector3 _trayAt, _ordersAt;
        Quaternion _trayRot, _ordersRot;
        HeadPoseState _facing;
        bool _subscribed, _pointerWasLost, _heldLogged;
        int _cardDrag = -1;            // the card that was pressed (it becomes a drag when the ray carries it away)
        bool _dragging;
        int _dragVerdict;
        string _dragLine = "";

        // console
        ArButton _start, _pause;
        readonly ArButton[] _card = new ArButton[3];
        TMP_Text _hudWave, _hudCore, _hudCry, _hudRift, _hint;
        Image _coreBar, _riftBar;
        // context
        TMP_Text _ctxTitle, _ctxText;
        Image _ctxBar;
        readonly ArButton[] _deploy = new ArButton[3];
        ArButton _unlock, _ctxCancel;
        // rift
        TMP_Text _riftTitle, _riftText;
        readonly ArButton[] _riftGo = new ArButton[3];
        readonly TMP_Text[] _riftRow = new TMP_Text[3];
        ArButton _riftCancel;
        // modal
        TMP_Text _modalTitle, _modalText;
        readonly ArButton[] _choose = new ArButton[3];
        readonly TMP_Text[] _chooseText = new TMP_Text[3];
        ArButton _skip, _again;
        // the one order beside the tray
        ArButton _restart;

        void Awake()
        {
            _root = LaunchContext.RigPlacement != null ? LaunchContext.RigPlacement : transform;
            _space = BattlefieldSpace.Current;
            _round = ArSprites.Round();
            ArFont.Get();
            _console = MakePanel("Console", 38f, 9.5f);
            _context = MakePanel("Context", 26f, 15f);
            _rift = MakePanel("Rift", 32f, 15f);
            _modal = MakePanel("Modal", 54f, 22f);
            _orders = MakePanel("Orders", 20f, 4.6f);
            BuildConsole();
            BuildContext();
            BuildRift();
            BuildModal();
            BuildOrders();
            _order.Add(_modal); _order.Add(_orders); _order.Add(_context); _order.Add(_rift); _order.Add(_console);
            foreach (ArPanel panel in _order) panel.Visible = false;
        }

        ArPanel MakePanel(string name, float width, float height)
        {
            var panel = new ArPanel(name, _root, width, height, _round);
            panel.Camera(LaunchContext.Camera);
            return panel;
        }

        // ---- one frame ----

        /// <summary>Draws the state of the battle and reads the pointer's button. Called before the controller steps; the controller's hover is this frame's.</summary>
        public void Step(SpatialInputFrame frame, SpatialBattlefieldController controller, double now)
        {
            Controller = controller;
            _battle = BattleController.Live;
            if (_battle == null || controller == null) return;
            if (!_subscribed)
            {
                _subscribed = true;
                controller.Placed += OnPlaced;
                if (controller.State != PlacementState.WaitingForTracking) OnPlaced();
            }
            ArSnapshot s = _battle.ArSnapshot();
            Snapshot = s;
            bool placed = TrayFixed;
            bool modal = s.Finished || s.UpgradeOpen;
            if (modal)
            {
                if (!_modalWasOpen)
                {
                    // Where the cards open is where they stay: before the eyes as they are at this moment.
                    Vector3 forward = frame.Head.Rotation * Vector3.forward; forward.y = 0f;
                    _modalAt = frame.Head.Position + (forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward) * 0.9f
                        + Vector3.down * 0.12f;
                    _facingModal = frame.Head;
                }
                _modalWasOpen = true;
                if (_dragging) CancelCardDrag();
            }
            else _modalWasOpen = false;

            _modal.Visible = modal;
            _orders.Visible = placed && !modal;
            _console.Visible = placed && !modal;
            _context.Visible = placed && !modal && !s.Paused && _contextTarget.HasValue;
            _rift.Visible = placed && !modal && !s.Paused && (_riftTarget.HasValue || _riftForced);

            // ---- the ray: the one the view draws, this frame ----
            PointerState p = frame.Pointer;
            bool pointerLost = !frame.Head.Tracked || !p.Tracked || !p.RayValid;
            PointerLost = pointerLost;
            ControllerHeadTracked = frame.Head.Tracked;
            if (pointerLost != _pointerWasLost)
            {
                _pointerWasLost = pointerLost;
                Debug.Log("[AR] pointer " + (pointerLost ? "lost (head " + frame.Head.Tracked + ", controller " + p.Tracked + ", ray " + p.RayValid + ")" : "back") +
                          (frame.Head.Tracked ? "" : " | head tracking lost"));
            }

            DrawConsole(s);
            DrawContext(s);
            DrawRift(s);
            DrawModal(s, modal);
            DrawOrders();
            PlacePanels();
            ArButton hit = null;
            if (!pointerLost)
            {
                Ray ray = p.ToRay();
                foreach (ArPanel panel in _order)
                {
                    if (!panel.Visible) continue;
                    hit = panel.Hit(ray, _root);
                    if (hit != null) { UnderRayDistance = panel.HitDistance; break; }
                }
            }
            _hoverButton = hit;
            Hovered = _hoverButton != null ? _hoverButton.Panel : null;
            UnderRay = _hoverButton != null;
            if (_hoverButton == null) UnderRayDistance = float.PositiveInfinity;
            bool usable = _hoverButton != null && _hoverButton.Enabled && _hoverButton.Show;

            // ---- the button: press, hold, release ----
            // A pointer that stops tracking or giving a ray cancels what was under way (its release, if reported, is not
            // a click nor a drop). The cancel key lets go one thing at a time.
            if (pointerLost)
            {
                if (_dragging) CancelCardDrag();
                _pressButton = null; _cardDrag = -1;
            }
            else
            {
                if (p.PrimaryDown)
                {
                    _pressButton = usable ? _hoverButton : null;
                    _pressRay = p.Ray;
                    _cardDrag = _pressButton != null ? CardIndex(_pressButton) : -1;
                    Debug.Log("[AR] primary down on " + (_pressButton != null ? _pressButton.Panel.Name + "/" + _pressButton.Name : "nothing"));
                }
                // The drag begins when the ray has left the card it pressed — as a mouse's drag begins when the pointer
                // leaves what it pressed — or has turned well away from where it was pressed.
                if (!_dragging && _cardDrag >= 0 && p.PrimaryHeld && (_hoverButton != _pressButton || Carried(p.Ray, _pressRay, controller)))
                {
                    _dragging = true;
                    _dragVerdict = -1;
                    _contextTarget = null; _riftTarget = null; _riftForced = false; _armedCard = -1;
                    _battle.ArCancel();
                    Debug.Log("[AR] drag card " + _cardDrag + " begins");
                }
                if (p.Cancel)
                {
                    Debug.Log("[AR] cancel key");
                    CancelOneLevel();
                }
                if (p.PrimaryUp)
                {
                    if (_dragging) DropCardDrag(controller);
                    else if (_pressButton != null && _hoverButton == _pressButton && usable)
                    {
                        // One press, one order: the release on the button that was pressed.
                        ArButton button = _pressButton;
                        _pressButton = null;
                        button.Press?.Invoke();
                        LastClick = button.Panel.Name + "/" + button.Name;
                        Debug.Log("[AR] click " + LastClick);
                        Pressed?.Invoke(button.Panel, button.Name);
                    }
                    else Debug.Log("[AR] primary up: no click (pressed " + (_pressButton != null ? _pressButton.Name : "nothing") + ", under the ray " + (_hoverButton != null ? _hoverButton.Name : "nothing") + ")");
                    _pressButton = null; _cardDrag = -1;
                }
            }
            foreach (ArPanel panel in _order)
                foreach (ArButton button in panel.Buttons)
                {
                    button.SetHover(!pointerLost && button == _hoverButton && button.Enabled && button.Show);
                    button.Paint();
                }
        }

        /// <summary>After the controller stepped (its Hover is this frame's): the drag's hologram and range follow the ray.</summary>
        public void LateStep(SpatialInputFrame frame, SpatialBattlefieldController controller)
        {
            if (!_dragging || _battle == null) return;
            PointerState p = frame.Pointer;
            int slot = controller.Hover.HasValue && controller.Hover.Value.IsPad ? controller.Hover.Value.Index : -1;
            _dragVerdict = _battle.ArDragShow(_cardDrag, slot, Ground(frame, controller));
            _dragLine = _battle.ArDragCost(_cardDrag) + (slot < 0 ? " · 把它带到塔位上松开"
                : _dragVerdict == 0 ? " · 松开部署" : " · " + _battle.ArDragVerdict(_cardDrag, _dragVerdict));
        }

        /// <summary>Where the ray meets the horizontal plane through the battlefield (scene coordinates): the hologram's ground.</summary>
        Vector3 Ground(SpatialInputFrame frame, SpatialBattlefieldController controller)
        {
            Ray ray = frame.Pointer.ToRay();
            float y = controller.AnchorPosition.y;
            if (Mathf.Abs(ray.direction.y) > 0.02f)
            {
                float t = (y - ray.origin.y) / ray.direction.y;
                if (t > 0f && t < 10f) return controller.Space.ToScene(ray.origin + ray.direction * t);
            }
            return controller.Space.ToScene(ray.origin + ray.direction * 1.5f);
        }

        int CardIndex(ArButton button)
        {
            for (int i = 0; i < _card.Length; i++) if (button == _card[i]) return i;
            return -1;
        }

        /// <summary>A press on a card becomes a drag when the ray has been carried off where it was pressed.</summary>
        bool Carried(Pose now, Pose then, SpatialBattlefieldController controller)
        {
            Vector3 a = then.rotation * Vector3.forward, b = now.rotation * Vector3.forward;
            return Vector3.Angle(a, b) > controller.DragStartDegrees || Vector3.Distance(now.position, then.position) > controller.DragStartMetres;
        }

        void DropCardDrag(SpatialBattlefieldController controller)
        {
            int type = _cardDrag, slot = controller.Hover.HasValue && controller.Hover.Value.IsPad ? controller.Hover.Value.Index : -1;
            _dragging = false;
            _dragLine = "";
            _battle.ArDragHide();
            if (slot < 0)
            {
                Debug.Log("[AR] drag card " + type + " released on nothing");
                return;                                   // open ground or a panel: nothing happens, nothing is spent
            }
            Drops++;
            bool placed = _battle.ArDeploy(type, slot);
            Debug.Log("[AR] drag card " + type + " released on pad " + slot + " verdict " + _dragVerdict + " -> " + (placed ? "deployed" : "refused by the rules"));
            if (placed) _armedCard = type;    // the rules took the crystals; the card stays chosen, as on the PC
        }

        void CancelCardDrag()
        {
            _dragging = false;
            _dragLine = "";
            if (_battle != null) _battle.ArDragHide();
            Debug.Log("[AR] drag cancelled");
        }

        /// <summary>The cancel key: lets go of what is under way, the first of these that is.</summary>
        void CancelOneLevel()
        {
            ArSnapshot s = Snapshot;
            if (s != null && (s.Finished || s.UpgradeOpen)) return;   // the cards of the result or of the upgrade are the only orders then
            if (_dragging) { CancelCardDrag(); return; }
            if (_contextTarget.HasValue) { CloseContext(); return; }
            if (_riftTarget.HasValue || _riftForced) { CloseRift(); return; }
            if (_armedCard >= 0) { _armedCard = -1; _battle.ArCancel(); return; }
        }

        /// <summary>The battle starts again: what was selected is let go, so nothing is ordered by accident.</summary>
        public void LetGo()
        {
            if (_dragging) CancelCardDrag();
            _contextTarget = null; _riftTarget = null; _riftForced = false; _armedCard = -1;
            _pressButton = null; _cardDrag = -1;
            if (_battle != null) _battle.ArCancel();
        }

        // ---- where the panels stand (tracking space; set once) ----

        /// <summary>
        /// The battlefield has been placed: the tray goes before its near edge, a hand's width in front of the ground
        /// and a little above its plane, leaning up towards where the head was; the one order beside it, up and to the
        /// left. Nothing of this is written again.
        /// </summary>
        void OnPlaced()
        {
            if (TrayFixed || Controller == null) return;
            HeadPoseState head = Controller.AnchorHead;
            Vector3 anchor = Controller.AnchorPosition;
            Vector3 toPlayer = -(Controller.AnchorRotation * Vector3.forward);
            toPlayer.y = 0f;
            toPlayer = toPlayer.sqrMagnitude > 0.0001f ? toPlayer.normalized : Vector3.back;
            Vector3 right = new Vector3(toPlayer.z, 0f, -toPlayer.x);
            Bounds b = BattlefieldSpace.LocalBounds;
            float nearEdge = (b.center.z - b.extents.z) * Controller.InitialScale;   // local +z points away from the player: the near edge is at -z
            float before = Mathf.Max(0.08f, -nearEdge) + 0.20f;
            _trayAt = anchor + toPlayer * before + Vector3.up * 0.03f;
            Vector3 toHead = head.Position - _trayAt; toHead.y = 0f;
            Vector3 facing = toHead.sqrMagnitude > 0.0001f ? toHead.normalized : toPlayer;
            _trayRot = Quaternion.LookRotation(-facing, Vector3.up) * Quaternion.AngleAxis(40f, Vector3.right);
            _ordersAt = _trayAt + Vector3.up * 0.17f - right * 0.30f + toPlayer * 0.03f;
            _ordersRot = Quaternion.LookRotation(-facing, Vector3.up) * Quaternion.AngleAxis(10f, Vector3.right);
            _facing = head;
            TrayFixed = true;
            Debug.Log("[AR] tray fixed at " + _trayAt.ToString("0.00") + " (room), " + Vector3.Distance(head.Position, _trayAt).ToString("0.00") + " m from the eyes; order at " + _ordersAt.ToString("0.00"));
        }

        void PlacePanels()
        {
            if (!TrayFixed) return;
            // Written as they were set: nothing here depends on where the head or the pointer is now.
            _console.Transform.localPosition = _trayAt;
            _console.Transform.localRotation = _trayRot;
            _console.Transform.localScale = Vector3.one * 0.01f;          // a panel's own units are centimetres: 0.01 is its real size
            _orders.Transform.localPosition = _ordersAt;
            _orders.Transform.localRotation = _ordersRot;
            _orders.Transform.localScale = Vector3.one * 0.01f;
            // The context panel: over the pad that was picked, lifted towards where the head was when the battlefield was placed.
            if (_contextTarget.HasValue && _contextTarget.Value.IsPad)
            {
                Vector3 pad = _space.LocalToWorld(SpatialTarget.Pad(_contextTarget.Value.Index));
                Vector3 toHead = _facing.Position - pad; toHead.y = 0f;
                Vector3 side = toHead.sqrMagnitude > 0.001f ? toHead.normalized : Vector3.back;
                Vector3 at = pad + Vector3.up * 0.13f + side * 0.03f;
                PlaceFixed(_context, at, _facing, 1f, 15f);
            }
            // The rift panel: over its gate.
            if (_rift.Visible)
            {
                int gate = _riftTarget.HasValue && !_riftTarget.Value.IsPad ? _riftTarget.Value.Index : 0;
                Vector3 gateAt = _space.LocalToWorld(SpatialTarget.Gate(gate));
                Vector3 toHead = _facing.Position - gateAt; toHead.y = 0f;
                Vector3 side = toHead.sqrMagnitude > 0.001f ? toHead.normalized : Vector3.back;
                Vector3 at = gateAt + Vector3.up * 0.12f + side * 0.04f;
                PlaceFixed(_rift, at, _facing, Far(_facing, at), 10f);
            }
            // The cards of the upgrade and the result: where they opened, turned to where the head was then.
            if (_modal.Visible) PlaceFixed(_modal, _modalAt, _facingModal, 1f, 8f);
        }

        void PlaceFixed(ArPanel panel, Vector3 at, HeadPoseState facing, float size, float tilt)
        {
            // As ArPanel.Place, with the pose the panel is to face given outright: never where the head is now.
            Transform t = panel.Transform;
            t.localPosition = at;
            Vector3 toHead = facing.Position - at; toHead.y = 0f;
            Vector3 forward = toHead.sqrMagnitude > 0.0001f ? toHead.normalized : Vector3.back;
            t.localRotation = Quaternion.LookRotation(-forward, Vector3.up) * Quaternion.AngleAxis(tilt, Vector3.right);
            t.localScale = Vector3.one * (0.01f * Mathf.Max(0.1f, size));
        }

        /// <summary>How much larger a panel makes itself at a distance, so that it keeps its size in the view: 1 at 90 cm, 2.2 far away.</summary>
        static float Far(HeadPoseState head, Vector3 at) => Mathf.Clamp(Vector3.Distance(head.Position, at) / 0.9f, 1f, 2.2f);

        HeadPoseState _facingModal;

        // ---- the console: GlobalHUD, BuildPalette, BattleControl, the hint ----

        void BuildConsole()
        {
            // The tray, 38 x 9.5 cm, seen from above and in front: the state of the battle on top, the three guard cards
            // in the middle with the two orders of the battle to their right, and under them the line that says what to
            // do next. (46 cm wide, its lower half fell out of the view: the screenshots of 2026-12-01.)
            _console.Back(ArTheme.Ink);
            _hudWave = _console.Text("hudWave", 0.6f, 7.2f, 8.2f, 2.1f, 1.4f, ArTheme.Paper, TextAlignmentOptions.Left);
            _hudCore = _console.Text("hudCore", 9.2f, 7.2f, 7.6f, 2.1f, 1.4f, ArTheme.Paper, TextAlignmentOptions.Left);
            _hudCry = _console.Text("hudCry", 17.2f, 7.2f, 6.6f, 2.1f, 1.4f, ArTheme.Paper, TextAlignmentOptions.Left);
            _hudRift = _console.Text("hudRift", 24.2f, 7.2f, 6.6f, 2.1f, 1.4f, ArTheme.Paper, TextAlignmentOptions.Left);
            _coreBar = _console.Bar("coreBar", 9.2f, 6.75f, 7.6f, 0.3f, ArTheme.Jade);
            _riftBar = _console.Bar("riftBar", 24.2f, 6.75f, 6.6f, 0.3f, ArTheme.Bronze);
            _start = _console.Button("start", "开始潮汐", 31.4f, 4.85f, 6f, 1.7f, ArTheme.Bronze, () => _battle.ArBeginWave());
            _pause = _console.Button("pause", "暂停", 31.4f, 3.0f, 6f, 1.7f, ArTheme.InkLight, () => _battle.ArSetPaused(!Snapshot.Paused));
            _card[0] = _console.Card("card0", 0.6f);
            _card[1] = _console.Card("card1", 10.5f);
            _card[2] = _console.Card("card2", 20.4f);
            _hint = _console.Text("hint", 0.6f, 0.2f, 36.8f, 2.5f, 1.3f, ArTheme.Jade, TextAlignmentOptions.Left);
            _console.Line(0f, 6.65f, 38f, 0.1f, ArTheme.BronzeDim);
            _console.Line(0f, 2.75f, 38f, 0.1f, ArTheme.BronzeDim);
        }

        void DrawConsole(ArSnapshot s)
        {
            if (!_console.Visible) return;
            _hudWave.text = s.BossActive ? "决战 · 断界将 " + Mathf.CeilToInt(s.BossHp01 * 100f) + "%"
                : s.BossPending ? "决战将至 · " + s.WaveCount + " / " + s.WaveCount
                : "第 " + Mathf.Max(1, s.Wave) + " / " + s.WaveCount + " 潮" + (s.Phase == RunPhase.Wave ? " · 进行中" : " · 整备");
            _hudCore.text = "界核 " + s.CoreHp;
            ArFills.SetFill(_coreBar, Mathf.Clamp01((float)s.CoreHp / Mathf.Max(1, s.CoreMaxHp)));
            _hudCry.text = "晶石 " + s.Crystals;
            _hudRift.text = "裂隙 " + s.RiftEnergy + " / " + s.RiftEnergyMax;
            ArFills.SetFill(_riftBar, s.LinkActive ? Mathf.Clamp01(s.LinkLeft / Mathf.Max(0.01f, s.RiftDuration)) : (float)s.RiftEnergy / Mathf.Max(1, s.RiftEnergyMax));
            bool prep = s.Phase == RunPhase.Prep;
            _start.Show = prep && !s.Paused;
            _start.SetText(s.BossPending ? "开始决战" : "开始潮汐");
            _pause.Show = true;
            _pause.SetText(s.Paused ? "继续" : "暂停");
            for (int i = 0; i < _card.Length && i < s.Guards.Length; i++)
            {
                ArGuardInfo g = s.Guards[i];
                _card[i].SetText(g.Name + "  <size=80%>" + g.Cost + "</size>");
                _card[i].Sub(g.Text);
                _card[i].Enabled = !s.Paused && g.Affordable;
                _card[i].Chosen = _armedCard == i || (_dragging && _cardDrag == i);
                int typeOfCard = i;   // a for loop's variable is one variable: the lambda must keep this card's number
                _card[i].Press = () => CardPressed(typeOfCard);
            }
            _hint.text = Hint(s);
        }

        void CardPressed(int type)
        {
            ArSnapshot s = Snapshot;
            if (s == null) return;
            // A card chooses the guard: the next pad that is clicked gets it. Clicking the chosen card again lets the choice go.
            if (_armedCard == type) { _armedCard = -1; return; }   // the chosen card, clicked again: the choice is let go
            _armedCard = type;
            _contextTarget = null;
            _battle.ArSelectGuard(type);
        }

        /// <summary>True when the pointer gives no ray now (said in the hint, and by the view: the ray is hidden).</summary>
        public bool PointerLost { get; private set; }

        /// <summary>The tray's line that says what to do next (for tests).</summary>
        public string HintText => _hint.text;

        string Hint(ArSnapshot s)
        {
            if (PointerLost) return !ControllerHeadTracked ? "头部追踪丢失 · 稍等片刻" : "控制器射线不可用 · 晃动一下 Station Pro 或按任意键";
            if (_dragging) return _dragLine;
            if (s.Toast != null) return s.Toast;
            if (s.Paused) return "已暂停 · 点击“继续”";
            if (_armedCard >= 0 && _armedCard < s.Guards.Length) return "已选 " + s.Guards[_armedCard].Name + " · 射线指向空塔位点击即部署 · 再点一次卡片取消";
            if (s.LinkCooldownLeft > 0f && !s.LinkActive) return "裂隙冷却 " + Mathf.CeilToInt(s.LinkCooldownLeft) + " 秒";
            if (s.Phase == RunPhase.Prep && s.Wave == 0 && NoGuards(s))
                return "点击守卫卡片选中，再点击塔位部署 · 或按住卡片拖到塔位上松开 · 然后开始潮汐";
            if (s.Phase == RunPhase.Prep && NoGuards(s) && s.Crystals < 35) return "晶石不足 · 开始下一潮赢回晶石";
            if (s.Phase == RunPhase.Prep) return "整备 · 补塔或开启裂隙 · 然后开始潮汐";
            if (s.Phase == RunPhase.Wave) return s.LinkActive ? "裂隙已开 · 敌人正被改道" : "点击门可开启裂隙，把敌人改道";
            return " ";
        }

        bool ControllerHeadTracked { get; set; }

        static bool NoGuards(ArSnapshot s)
        {
            foreach (var slot in s.Slots) if (slot.Occupied) return false;
            return true;
        }

        // ---- the context panel: the pad that was picked ----

        void BuildContext()
        {
            _context.Back(ArTheme.Ink);
            _ctxTitle = _context.Text("ctxTitle", 0.6f, 12.3f, 18f, 2.2f, 1.7f, ArTheme.Gold, TextAlignmentOptions.Left);
            _ctxBar = _context.Bar("ctxBar", 0.6f, 11.7f, 24.8f, 0.3f, ArTheme.Jade);
            _ctxText = _context.Text("ctxText", 0.6f, 9.0f, 24.8f, 2.4f, 1.4f, ArTheme.Paper, TextAlignmentOptions.Left);
            for (int i = 0; i < 3; i++)
            {
                int type = i;
                _deploy[i] = _context.Button("deploy" + i, "", 0.6f + i * 8.3f, 3.9f, 7.8f, 4.6f, ArTheme.InkLight, () => Deploy(type));
            }
            _unlock = _context.Button("unlock", "解锁塔位", 0.6f, 3.9f, 24.8f, 4.6f, ArTheme.Bronze, () => Unlock());
            _ctxCancel = _context.Button("ctxCancel", "收起", 19.6f, 12.1f, 5.8f, 2.7f, ArTheme.InkLight, CloseContext);
        }

        void DrawContext(ArSnapshot s)
        {
            if (!_context.Visible) return;
            int slot = _contextTarget.Value.Index;
            ArSlotInfo info = s.Slots[slot];
            if (info.Occupied)
            {
                ArGuardInfo g = s.Guards[Mathf.Clamp(info.GuardType, 0, s.Guards.Length - 1)];
                _ctxTitle.text = "塔位 " + (slot + 1) + " · " + g.Name;
                _ctxText.text = g.Text + "\n<size=85%>自动攻击射程内的敌人 · 守卫会被掷矛者击毁</size>";
            }
            else if (!info.Unlocked)
            {
                _ctxTitle.text = "塔位 " + (slot + 1) + " · 未解锁";
                _ctxText.text = " ";
            }
            else
            {
                _ctxTitle.text = "塔位 " + (slot + 1) + " · 空位";
                _ctxText.text = "点击一张卡片，把守卫部署在这里";
            }
            ArFills.SetFill(_ctxBar, info.Occupied ? info.Hp01 : info.Unlocked ? 1f : 0f);
            for (int i = 0; i < 3; i++)
            {
                ArGuardInfo g = s.Guards[i];
                _deploy[i].Show = !info.Occupied && info.Unlocked;
                _deploy[i].SetText(g.Name + "\n<size=85%>" + g.Cost + "</size>");
                _deploy[i].Enabled = g.Affordable && s.Phase != RunPhase.Finished;
                _deploy[i].Chosen = s.SelectedGuard == i;
            }
            _unlock.Show = !info.Occupied && !info.Unlocked;
            _unlock.SetText(info.UnlockCost > 0 ? "解锁 · 晶石 " + info.UnlockCost : "解锁塔位");
            _unlock.Enabled = s.Crystals >= info.UnlockCost;
        }

        // ---- the rift panel ----

        void BuildRift()
        {
            _rift.Back(ArTheme.Ink);
            _riftTitle = _rift.Text("riftTitle", 0.6f, 12.3f, 22f, 2.2f, 1.7f, ArTheme.Gold, TextAlignmentOptions.Left);
            for (int i = 0; i < 3; i++)
            {
                _riftRow[i] = _rift.Text("riftRow" + i, 0.6f, 9.5f - i * 3.5f, 21.2f, 3.1f, 1.45f, ArTheme.Paper, TextAlignmentOptions.Left);
                _riftGo[i] = _rift.Button("riftGo" + i, "开启", 22.2f, 9.8f - i * 3.5f, 9.2f, 2.6f, ArTheme.Bronze, OpenRift(i));
            }
            _riftText = _rift.Text("riftText", 0.6f, 0.2f, 30.8f, 2.4f, 1.25f, ArTheme.Jade, TextAlignmentOptions.Left);
            _riftCancel = _rift.Button("riftCancel", "收起", 23f, 12.1f, 8.4f, 2.7f, ArTheme.InkLight, CloseRift);
        }

        void DrawRift(ArSnapshot s)
        {
            if (!_rift.Visible) return;
            _riftTitle.text = "裂隙联结";
            for (int i = 0; i < 3 && i < s.Rifts.Length; i++)
            {
                ArRiftInfo r = s.Rifts[i];
                bool picked = _riftTarget.HasValue && !_riftTarget.Value.IsPad && (_riftTarget.Value.Index == r.Entry || _riftTarget.Value.Index == r.Exit);
                bool due = r.Ready && r.Entry == s.SuggestedRift;
                _riftRow[i].text = (picked ? "▶ " : "") + (due ? "★ " : "") + r.EntryName + " → " + r.ExitName + (r.Ready ? "" : "   <size=85%>" + r.Why + "</size>");
                _riftRow[i].color = r.Ready ? ArTheme.Paper : ArTheme.PaperDim;
                _riftGo[i].Show = r.Exit >= 0;
                _riftGo[i].Enabled = r.Ready;
                _riftGo[i].Press = OpenRift(i);
            }
            _riftText.text = "消耗 " + s.RiftCost + " 能量 · 持续 " + s.RiftDuration.ToString("0") + " 秒 · 冷却 " + s.RiftCooldown.ToString("0") + " 秒"
                + (s.LinkActive ? " · 联结中 剩 " + Mathf.CeilToInt(s.LinkLeft) + " 秒" : s.LinkCooldownLeft > 0f ? " · 冷却 " + Mathf.CeilToInt(s.LinkCooldownLeft) + " 秒" : "");
        }

        // ---- the modal panel: the upgrade choice, the result ----

        void BuildModal()
        {
            _modal.Back(ArTheme.Ink);
            _modalTitle = _modal.Text("modalTitle", 0.6f, 18.6f, 52.8f, 2.6f, 1.9f, ArTheme.Gold, TextAlignmentOptions.Left);
            _modalText = _modal.Text("modalText", 0.6f, 15.9f, 52.8f, 2.4f, 1.5f, ArTheme.Paper, TextAlignmentOptions.Left);
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                _choose[i] = _modal.Button("choose" + i, " ", 0.6f + i * 17.6f, 4.4f, 17f, 10.8f, ArTheme.InkLight, () => Choose(index));
                _chooseText[i] = _modal.Text("chooseText" + i, 1.2f + i * 17.6f, 4.8f, 15.8f, 10f, 1.4f, ArTheme.Paper, TextAlignmentOptions.TopLeft);
            }
            _skip = _modal.Button("skip", "跳过强化", 0.6f, 0.6f, 16f, 3.2f, ArTheme.InkLight, () => _battle.ArSkipUpgrade());
            _again = _modal.Button("again", "再玩一次", 19f, 0.6f, 34.4f, 3.2f, ArTheme.Bronze, () => { LetGo(); _battle.ArRestart(); });
        }

        void DrawModal(ArSnapshot s, bool modal)
        {
            if (!modal) return;
            bool result = s.Finished;
            bool win = s.Result == RunResult.Victory;
            _modalTitle.text = result ? (win ? "界核屹立 · 胜利" : "界核失守") : "潮汐已守住 · 选择一项强化";
            _modalText.text = result
                ? "界核 " + s.CoreHp + " / " + s.CoreMaxHp + "    击杀 " + s.Kills + "    改道 " + s.Redirects + "    损失守卫 " + s.GuardsLost
                    + (string.IsNullOrEmpty(s.ResultText) ? "" : "\n" + s.ResultText)
                : "三选一 · 点击卡片确认";
            _again.Show = result;
            _skip.Show = !result;
            for (int i = 0; i < 3; i++)
            {
                bool has = !result && i < s.Upgrades.Count;
                _choose[i].Show = has;
                if (!has) continue;
                ArUpgradeInfo u = s.Upgrades[i];
                string text = "<color=#f2c860>" + u.School + "</color>\n<b>" + u.Name + "</b>\n" + u.Text;
                if (_chooseText[i].text != text) _chooseText[i].text = text;
            }
        }

        // ---- the one order beside the tray ----

        void BuildOrders()
        {
            _orders.Back(ArTheme.Ink);
            _restart = _orders.Button("restart", "重新开始", 0.6f, 0.6f, 18.8f, 3.4f, ArTheme.InkLight, () => { LetGo(); _battle.ArRestart(); });
        }

        void DrawOrders() { }

        // ---- what the battlefield's picks become ----

        /// <summary>A pad or a gate was clicked: the pad's panel, or the rift panel on that gate, opens.</summary>
        public void Pick(SpatialTarget target)
        {
            if (target.IsPad)
            {
                _riftTarget = null; _riftForced = false;
                // A card chosen and an empty, open pad that can be paid for: the guard is set by this one click.
                // (The rules decide; refused, the pad's panel opens and says why.)
                ArSnapshot s = Snapshot;
                if (_armedCard >= 0 && s != null && _armedCard < s.Guards.Length && target.Index < s.Slots.Length)
                {
                    ArSlotInfo pad = s.Slots[target.Index];
                    if (!pad.Occupied && pad.Unlocked && s.Phase != RunPhase.Finished)
                    {
                        bool placed = _battle.ArDeploy(_armedCard, target.Index);
                        Debug.Log("[AR] pad " + target.Index + " clicked with card " + _armedCard + " -> " + (placed ? "deployed" : "refused by the rules"));
                        if (placed) return;
                    }
                }
                _contextTarget = target;
            }
            else { _riftTarget = target; _riftForced = true; _contextTarget = null; }
        }

        void Deploy(int type)
        {
            if (_contextTarget.HasValue && _contextTarget.Value.IsPad) _battle.ArDeploy(type, _contextTarget.Value.Index);
            _contextTarget = null;
        }

        void Unlock()
        {
            if (_contextTarget.HasValue) _battle.ArUnlockSlot(_contextTarget.Value.Index);
        }

        Action OpenRift(int index)
        {
            return () =>
            {
                ArSnapshot s = Snapshot;
                if (s == null || index < 0 || index >= s.Rifts.Length) return;
                ArRiftInfo r = s.Rifts[index];
                if (r.Ready) _battle.ArOpenRift(r.Entry, r.Exit);
                _riftTarget = null; _riftForced = false;
            };
        }

        void Choose(int index)
        {
            ArSnapshot s = Snapshot;
            if (s == null || index < 0 || index >= s.Upgrades.Count) return;
            _battle.ArChooseUpgrade(s.Upgrades[index].Id);
        }

        void CloseContext()
        {
            _contextTarget = null;
            if (Snapshot != null && Snapshot.PendingSlot >= 0) _battle.ArCancel();
        }

        void CloseRift()
        {
            _riftTarget = null; _riftForced = false;
            if (Snapshot != null && (Snapshot.RiftEntry >= 0 || Snapshot.RiftExit >= 0)) _battle.ArCancel();
        }

        // ---- for tests and tools ----

        /// <summary>A button by panel and name; null when there is no such button.</summary>
        public ArButton Button(string panel, string name)
        {
            foreach (string p in new[] { "Console", "Context", "Rift", "Modal", "Orders" })
                if (p == panel) return Panel(p)?.Button(name);
            return null;
        }

        public ArPanel Panel(string name) => name == "Console" ? _console : name == "Context" ? _context : name == "Rift" ? _rift
            : name == "Modal" ? _modal : name == "Orders" ? _orders : null;
    }
}
