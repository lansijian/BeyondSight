// The battle's interface in the room (AR03, 2026-11-30; the pointer's click and drag since AR03-H2; fixed battlefield
// and the game's own ray since AR03-H3; the head-following HUD and tray since AR03-H4, 2026-12-02): Unity's own uGUI
// with TextMeshPro, in world space, hit by the pointer's ray. On a spatial launch it stands in place of what the PC
// draws on the screen.
//
// Where it stands: every panel is a world-space canvas under the rig placement (BattlefieldSpace, rule 2), so it
// has its size in real metres whatever the battlefield's scale, and its local position is a tracking-space value.
//
// THREE INDEPENDENT THINGS (AR03-H4): the battlefield is fixed in the room (placed once, AR03-H3); THE INTERFACE
// FOLLOWS THE HEAD; the ray follows the controller. With version 7 the tray stood at the battlefield's near edge and
// the order panel above it, both turned to where the head had been at the placement: they stood before the field at
// the opening, and from another side of the table they were behind the player's back (the user's report of
// 2026-12-02). Now:
//   GlobalHUD — above the line of sight: the wave and the phase, the core's life and its bar, the crystals, the rift
//               energy; the Boss's life while it is on the field. It is not clicked and takes no ray.
//   The tray — on the plane the battlefield stands on, before its near edge along the line before the eyes (a board
//               laid before the scene): under the line from the eyes to the near edge, so that it never stands before
//               the field. On it: the three guard cards, 开始潮汐 / 开始决战, 暂停, and a line of hint. The pad's panel and
//               the rift panel open in the same place (the tray steps aside while one is up): they too never cover a
//               pad, an enemy or a gate.
//   Both are laid out from the head's POSITION AND TURN (tracking space, never from the ray) by an ArFollower: the
//   place is made again only when the head has moved more than a dead zone from the pose the last place was made for
//   (10 cm, 10°), and then the panel goes there smoothly (0.2 s) — a nod does not shake it, a walk or a turn brings it
//   back before the eyes. Their height is measured from the horizontal through the eyes, never from where the head
//   looks: looking down at the field does not push the tray under the table nor pull the HUD over the field.
//   While the button is down or a card is dragged, the tray stands still; if the head goes far away then, the press
//   or the drag is cancelled before the tray follows again, so nothing is deployed by a release on a tray that has
//   moved under the ray.
//   The cards of the upgrade and the result are placed as before (where the head is when they open; approved by the
//   user). There is no order panel any more: 重新开始 lives in the pause menu and asks to be confirmed.
// Nothing of the interface moves the battlefield, and nothing of the controller moves the interface.
//
// How it is used: nothing here needs a keyboard or a mouse. The pointer is the Station Pro's controller ray on a
// device and the mouse in the simulator, used the way a mouse is: a button under the ray lights up; the button is
// pressed when the primary button goes down on it and let go while it is still under the ray — one press, one
// order; a guard card that is pressed and carried off is dragged, and the release on a pad deploys it there (the
// rules refuse an illegal place and spend nothing); the cancel key lets go of what was under way, one thing at a
// time; a pointer that stops tracking cancels a drag.
//
// ONE TARGET A RAY (AR03-H4): the controller's hover is updated before this reads the frame; the ray's target is
// decided before any order — a button, when one is under the ray and no pad or gate stands nearer along the ray;
// else the pad or the gate; else nothing — and only the target acts. A panel never clicks through a pad before it,
// a pad never clicks through a panel before it, and a card is not dropped on a pad that stands behind a panel.
// While the upgrade or the result is up, or the game is paused, the battlefield gets nothing.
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
    /// <summary>
    /// A panel that follows the head: its place is made from the head's position and turn when the head has gone
    /// beyond a dead zone from the pose the last place was made for, and it goes there smoothly. While it is locked
    /// it stands still; when the locked head goes beyond twice the dead zone it says so, and the caller lets the
    /// operation go.
    /// </summary>
    public sealed class ArFollower
    {
        public Vector3 Position { get; private set; }
        /// <summary>The facing without any tilt (the panel adds its own): turned to the head's turn, upright.</summary>
        public Quaternion Rotation { get; private set; } = Quaternion.identity;
        public bool Locked { get; set; }
        /// <summary>True while the panel is on its way to a new place (tests, the overlay).</summary>
        public bool Moving { get; private set; }

        Vector3 _refPos;
        float _refYaw;
        Vector3 _targetPos;
        Quaternion _targetRot = Quaternion.identity;
        bool _has;

        /// <summary>
        /// The head's forward flattened to the horizontal. Looking straight up or down (the forward is vertical): the
        /// turn the head still has, from its right axis — never the top of the head, which would turn the panel round.
        /// </summary>
        public static Vector3 Flat(HeadPoseState head)
        {
            Vector3 f = head.Rotation * Vector3.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.0001f)
            {
                Vector3 right = head.Rotation * Vector3.right;
                right.y = 0f;
                f = Vector3.Cross(right, Vector3.up);
            }
            return f.sqrMagnitude < 0.0001f ? Vector3.forward : f.normalized;
        }

        /// <summary>The head's turn in degrees about the vertical (its forward flattened).</summary>
        public static float Yaw(HeadPoseState head)
        {
            Vector3 f = Flat(head);
            return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        }

        /// <summary>How far the head is from the pose the last place was made for: its move in metres, its turn in degrees.</summary>
        public void Away(HeadPoseState head, out float metres, out float degrees)
        {
            metres = Vector3.Distance(head.Position, _refPos);
            degrees = Mathf.Abs(Mathf.DeltaAngle(Yaw(head), _refYaw));
        }

        /// <summary>
        /// One step. `where` and `turn` make the place and the facing for a head pose. Returns true when the panel is
        /// locked and the head has gone beyond twice the dead zone: the operation on it is to be let go.
        /// </summary>
        public bool Step(HeadPoseState head, SpatialConfig config, float dt, Func<HeadPoseState, Vector3> where, Func<HeadPoseState, Quaternion> turn, bool headTracked)
        {
            if (!_has) { Snap(head, where, turn); return false; }
            if (!headTracked) { Moving = false; return false; }   // the last good layout stands; nothing jumps
            Away(head, out float metres, out float degrees);
            if (Locked)
            {
                Moving = false;
                return metres > 2f * config.FollowDeadZoneMetres || degrees > 2f * config.FollowDeadZoneDegrees;
            }
            if (metres > config.FollowDeadZoneMetres || degrees > config.FollowDeadZoneDegrees)
            {
                _refPos = head.Position;
                _refYaw = Yaw(head);
                _targetPos = where(head);
                _targetRot = turn(head);
            }
            float k = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, config.FollowSeconds));
            Position = Vector3.Lerp(Position, _targetPos, k);
            Rotation = Quaternion.Slerp(Rotation, _targetRot, k);
            Moving = Vector3.Distance(Position, _targetPos) > 0.002f || Quaternion.Angle(Rotation, _targetRot) > 0.5f;
            return false;
        }

        /// <summary>Puts the panel somewhere at once (the first layout).</summary>
        public void Snap(HeadPoseState head, Func<HeadPoseState, Vector3> where, Func<HeadPoseState, Quaternion> turn)
        {
            _refPos = head.Position;
            _refYaw = Yaw(head);
            Position = where(head);
            Rotation = turn(head);
            _targetPos = Position;
            _targetRot = Rotation;
            _has = true;
            Moving = false;
        }
    }

    public sealed class ArBattleInterface : MonoBehaviour
    {
        /// <summary>The panel under the pointer's ray in this frame (null: none).</summary>
        public ArPanel Hovered { get; private set; }

        /// <summary>The name of that button.</summary>
        public string HoveredButton => _hoverButton != null ? _hoverButton.Name : null;

        /// <summary>True when a button stands under the pointer's ray.</summary>
        public bool UnderRay => _hoverButton != null;

        /// <summary>How far along the ray that button stands, in real metres; infinite when none does.</summary>
        public float UnderRayDistance { get; private set; } = float.PositiveInfinity;

        /// <summary>True when the ray's one target is a button (one is under the ray and nothing of the battlefield is nearer along it).</summary>
        public bool UiTookTheRay { get; private set; }

        /// <summary>True when the battlefield is to get nothing from the ray: a modal is up or the game is paused.</summary>
        public bool BattlefieldBlocked { get; private set; }

        public ArSnapshot Snapshot { get; private set; }

        public SpatialBattlefieldController Controller { get; private set; }

        /// <summary>The rig placement: every panel is a child of it.</summary>
        public Transform Root => _root;

        public ArPanel Hud => _hud;
        public ArPanel Console => _console;
        public ArPanel Context => _context;
        public ArPanel Rift => _rift;
        public ArPanel Modal => _modal;
        public ArPanel PauseMenu => _pauseMenu;

        /// <summary>The followers of the HUD and of the tray's place (their pose, whether they are locked or moving).</summary>
        public ArFollower HudFollow => _hudFollow;
        public ArFollower TrayFollow => _trayFollow;
        public Vector3 TrayPosition => _console.Transform.localPosition;
        public Quaternion TrayRotation => _console.Transform.localRotation;
        public Vector3 TrayScale => _console.Transform.localScale;
        public bool Placed { get; private set; }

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

        /// <summary>For tests: how many drops reached a pad (deployed or refused).</summary>
        public int Drops { get; private set; }

        /// <summary>For tests and the log: the last click (panel and button).</summary>
        public string LastClick { get; private set; } = "";

        /// <summary>True when the pointer gives no ray now (said in the hint, and by the view: the ray is hidden).</summary>
        public bool PointerLost { get; private set; }

        /// <summary>The tray's line that says what to do next (for tests).</summary>
        public string HintText => _hint.text;

        /// <summary>True while 重新开始 in the pause menu waits for its second click.</summary>
        public bool RestartConfirmed => _confirmRestart;

        /// <summary>True while the tray stands still (the button is down, a card is dragged, a modal is up).</summary>
        public bool TrayLocked => _trayFollow.Locked;

        /// <summary>A button was pressed: its panel and its name (for a sound, or a test).</summary>
        public event Action<ArPanel, string> Pressed;

        Transform _root;
        BattleController _battle;
        ArPanel _hud, _console, _context, _rift, _modal, _pauseMenu;
        readonly List<ArPanel> _order = new List<ArPanel>();   // hit test order: the modal, the pause menu, the tray's place last
        Sprite _round;
        SpatialTarget? _contextTarget;
        SpatialTarget? _riftTarget;
        bool _riftForced;
        ArButton _hoverButton, _pressButton;
        bool _modalWasOpen, _pauseWasOpen, _subscribed, _pointerWasLost;
        Vector3 _modalAt, _pauseAt;
        HeadPoseState _modalFacing, _pauseFacing;
        int _cardDrag = -1;            // the card that was pressed (it becomes a drag when the ray leaves it)
        bool _dragging;
        int _dragVerdict;
        string _dragLine = "";
        bool _confirmRestart;
        readonly SpatialConfig _config = new SpatialConfig();
        readonly ArFollower _hudFollow = new ArFollower();
        readonly ArFollower _trayFollow = new ArFollower();

        // hud
        TMP_Text _hudWave, _hudCore, _hudCry, _hudRift, _hudHint;
        Image _coreBar, _bossBar;
        // tray
        ArButton _start, _pause;
        readonly ArButton[] _card = new ArButton[3];
        TMP_Text _hint;
        // the pad's panel
        TMP_Text _ctxTitle, _ctxText;
        Image _ctxBar;
        readonly ArButton[] _deploy = new ArButton[3];
        ArButton _unlock, _ctxCancel;
        // the rift panel
        TMP_Text _riftTitle;
        readonly ArButton[] _riftGo = new ArButton[3];
        readonly TMP_Text[] _riftRow = new TMP_Text[3];
        ArButton _riftCancel, _seal;
        readonly int[] _routes = new int[3];
        // modal
        TMP_Text _modalTitle, _modalText;
        readonly ArButton[] _choose = new ArButton[3];
        readonly TMP_Text[] _chooseText = new TMP_Text[3];
        ArButton _skip, _again;
        // pause menu
        TMP_Text _pauseTitle;
        ArButton _resume, _restart;

        void Awake()
        {
            _root = LaunchContext.RigPlacement != null ? LaunchContext.RigPlacement : transform;
            _round = ArSprites.Round();
            ArFont.Get();
            _hud = MakePanel("Hud", 36f, 6.2f);
            _console = MakePanel("Console", 38f, 6.9f);
            _context = MakePanel("Context", 38f, 8.4f);
            _rift = MakePanel("Rift", 38f, 8.4f);
            _modal = MakePanel("Modal", 54f, 22f);
            _pauseMenu = MakePanel("PauseMenu", 28f, 11f);
            BuildHud();
            BuildConsole();
            BuildContext();
            BuildRift();
            BuildModal();
            BuildPauseMenu();
            _order.Add(_modal); _order.Add(_pauseMenu); _order.Add(_context); _order.Add(_rift); _order.Add(_console);
            foreach (ArPanel panel in _order) panel.Visible = false;   // nothing is up before it is called for
        }

        ArPanel MakePanel(string name, float width, float height)
        {
            var panel = new ArPanel(name, _root, width, height, _round);
            panel.Camera(LaunchContext.Camera);
            return panel;
        }

        // ---- one frame ----

        /// <summary>
        /// Draws the state of the battle, lays the panels out, finds the ray's one target, and acts on the button by
        /// that target. Called before the controller steps; the controller's hover is this frame's.
        /// </summary>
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
            HeadPoseState head = frame.Head;
            bool placed = Placed;
            bool modal = placed && (s.Finished || s.UpgradeOpen);
            bool paused = placed && !modal && s.Paused;
            BattlefieldBlocked = modal || paused;

            // Where the cards of the upgrade / the result and the pause menu open is where they stay.
            if (modal)
            {
                if (!_modalWasOpen)
                {
                    _modalAt = Before(head, 0.9f, -0.12f);
                    _modalFacing = head;
                    if (_dragging) CancelCardDrag("the cards of the upgrade opened");
                    DropPress();
                }
                _modalWasOpen = true;
            }
            else _modalWasOpen = false;
            if (paused)
            {
                if (!_pauseWasOpen)
                {
                    _pauseAt = Before(head, 0.9f, -0.06f);
                    _pauseFacing = head;
                    _confirmRestart = false;
                    if (_dragging) CancelCardDrag("the game was paused");
                    DropPress();
                }
                _pauseWasOpen = true;
            }
            else { _pauseWasOpen = false; _confirmRestart = false; }

            // The tray's place: the tray, or the pad's panel, or the rift panel (the tray steps aside while one is up).
            bool context = placed && !modal && !paused && _contextTarget.HasValue;
            bool rift = placed && !modal && !paused && !context && (_riftTarget.HasValue || _riftForced);
            _modal.Visible = modal;
            _pauseMenu.Visible = paused;
            _hud.Visible = placed && !modal;
            _console.Visible = placed && !modal && !paused && !context && !rift;
            _context.Visible = context;
            _rift.Visible = rift;

            // The pointer: lost (no ray, or the head not tracked) is said in the hint and by the view.
            PointerState p = frame.Pointer;
            bool headTracked = head.Tracked;
            PointerLost = !headTracked || !p.Tracked || !p.RayValid;
            ControllerHeadTracked = headTracked;
            if (PointerLost != _pointerWasLost)
            {
                _pointerWasLost = PointerLost;
                Debug.Log("[AR] pointer " + (PointerLost ? "lost (head " + headTracked + ", controller " + p.Tracked + ", ray " + p.RayValid + ")" : "back"));
            }

            DrawHud(s, _console.Visible);
            DrawConsole(s);
            DrawContext(s);
            DrawRift(s);
            DrawModal(s, modal);
            DrawPauseMenu();

            // ---- the layout: the HUD and the tray's place follow the head; the tray stands still under a press or a drag ----
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.1f);
            if (placed)
            {
                _hudFollow.Locked = false;
                _hudFollow.Step(head, _config, dt, HudPlace, h => Facing(h, 0f), headTracked);
                _trayFollow.Locked = modal || paused || _pressButton != null || _dragging;
                if (_trayFollow.Step(head, _config, dt, TrayPlace, h => Facing(h, 0f), headTracked))
                {
                    // The head went far while the button was held on the tray: the press or the drag is let go before
                    // the tray follows, so the release deploys nothing where the tray has moved to.
                    Debug.Log("[AR] the head went far with the button held: the press or the drag is let go");
                    if (_dragging) CancelCardDrag("the head went far");
                    DropPress();
                    _trayFollow.Locked = false;
                    _trayFollow.Step(head, _config, dt, TrayPlace, h => Facing(h, 0f), headTracked);
                }
                Put(_hud, _hudFollow.Position, _hudFollow.Rotation);
                Put(_console, _trayFollow.Position, _trayFollow.Rotation * Tilt(_config.TrayTilt));
                Put(_context, _trayFollow.Position, _trayFollow.Rotation * Tilt(_config.PanelTilt));
                Put(_rift, _trayFollow.Position, _trayFollow.Rotation * Tilt(_config.PanelTilt));
            }
            if (_modal.Visible) Put(_modal, _modalAt, Facing(_modalFacing, 8f));
            if (_pauseMenu.Visible) Put(_pauseMenu, _pauseAt, Facing(_pauseFacing, 8f));

            // ---- the ray's one target ----
            ArButton hit = null;
            if (!PointerLost)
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
            if (_hoverButton == null) UnderRayDistance = float.PositiveInfinity;
            // A button is the target when one is under the ray and no pad or gate of the battlefield stands nearer along it.
            UiTookTheRay = _hoverButton != null && (!controller.Hover.HasValue || UnderRayDistance <= controller.HoverDistance);
            bool usable = UiTookTheRay && _hoverButton.Enabled && _hoverButton.Show;

            // ---- the button: press, hold, release — on the target only ----
            // A pointer that stops tracking or giving a ray cancels what was under way (its release, if reported, is not
            // a click nor a drop). The cancel key lets go one thing at a time.
            if (PointerLost)
            {
                if (_dragging) CancelCardDrag("the pointer was lost");
                DropPress();
            }
            else
            {
                if (p.PrimaryDown)
                {
                    _pressButton = usable ? _hoverButton : null;
                    _cardDrag = _pressButton != null ? CardIndex(_pressButton) : -1;
                    Debug.Log("[AR] primary down on " + (_pressButton != null ? _pressButton.Panel.Name + "/" + _pressButton.Name : "nothing"));
                }
                // The drag begins when the ray has left the card it pressed — as a mouse's drag begins when the pointer
                // leaves what it pressed.
                if (!_dragging && _cardDrag >= 0 && p.PrimaryHeld && _hoverButton != _pressButton && !modal && !paused)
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
                    DropPress();   // the release that follows is nobody's click
                }
                if (p.PrimaryUp)
                {
                    if (_dragging) DropCardDrag(controller);
                    else if (_pressButton != null && usable && _hoverButton == _pressButton)
                    {
                        // One press, one order: the release on the button that was pressed.
                        ArButton button = _pressButton;
                        DropPress();
                        button.Press?.Invoke();
                        LastClick = button.Panel.Name + "/" + button.Name;
                        Debug.Log("[AR] click " + LastClick);
                        Pressed?.Invoke(button.Panel, button.Name);
                    }
                    else Debug.Log("[AR] primary up: no click (pressed " + (_pressButton != null ? _pressButton.Name : "nothing") + ", under the ray " + (_hoverButton != null ? _hoverButton.Name : "nothing") + ")");
                    DropPress();
                }
            }
            foreach (ArPanel panel in _order)
                foreach (ArButton button in panel.Buttons)
                {
                    button.SetHover(!PointerLost && button == _hoverButton && button.Enabled && button.Show && (UiTookTheRay || !controller.Hover.HasValue));
                    button.Paint();
                }
        }

        /// <summary>After the controller stepped (its Hover is this frame's): the drag's hologram and range follow the ray.</summary>
        public void LateStep(SpatialInputFrame frame, SpatialBattlefieldController controller)
        {
            if (!_dragging || _battle == null) return;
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

        /// <summary>Forgets the button that was pressed and the card that might be dragged (nothing acts on the release after this).</summary>
        void DropPress()
        {
            _pressButton = null;
            _cardDrag = -1;
        }

        void DropCardDrag(SpatialBattlefieldController controller)
        {
            int type = _cardDrag, slot = controller.Hover.HasValue && controller.Hover.Value.IsPad ? controller.Hover.Value.Index : -1;
            _dragging = false;
            _dragLine = "";
            _battle.ArDragHide();
            DropPress();
            if (slot < 0)
            {
                Debug.Log("[AR] drag card " + type + " released on nothing");
                return;                                   // open ground or a panel: nothing happens, nothing is spent
            }
            // A pad behind a panel is not a target: the panel takes the ray, and nothing is dropped through it.
            if (UnderRay && (!controller.Hover.HasValue || UnderRayDistance <= controller.HoverDistance))
            {
                Debug.Log("[AR] drag card " + type + " released over the panel " + Hovered.Name + " (button " + HoveredButton + "): not dropped through it");
                return;
            }
            Drops++;
            bool placed = _battle.ArDeploy(type, slot);
            Debug.Log("[AR] drag card " + type + " released on pad " + slot + " verdict " + _dragVerdict + " -> " + (placed ? "deployed" : "refused by the rules"));
            if (placed) _armedCard = type;    // the rules took the crystals; the card stays chosen, as on the PC
        }

        void CancelCardDrag(string why)
        {
            _dragging = false;
            _dragLine = "";
            if (_battle != null) _battle.ArDragHide();
            DropPress();
            Debug.Log("[AR] drag cancelled: " + why);
        }

        /// <summary>The cancel key: lets go of what is under way, the first of these that is.</summary>
        void CancelOneLevel()
        {
            ArSnapshot s = Snapshot;
            if (_pauseWasOpen) { _confirmRestart = false; return; }
            if (s != null && (s.Finished || s.UpgradeOpen)) return;   // the cards of the result or of the upgrade are the only orders then
            if (_dragging) { CancelCardDrag("cancel key"); return; }
            if (_contextTarget.HasValue) { CloseContext(); return; }
            if (_riftTarget.HasValue || _riftForced) { CloseRift(); return; }
            if (_armedCard >= 0) { _armedCard = -1; _battle.ArCancel(); return; }
        }

        /// <summary>The battle starts again or a panel lets go: what was selected is let go, so nothing is ordered by accident.</summary>
        public void LetGo()
        {
            if (_dragging) CancelCardDrag("let go");
            DropPress();
            _contextTarget = null; _riftTarget = null; _riftForced = false; _armedCard = -1;
            _confirmRestart = false;
            if (_battle != null) _battle.ArCancel();
        }

        // ---- the layout: the HUD above, the tray's place below ----

        /// <summary>
        /// The battlefield has been placed: the HUD and the tray are laid out once before the eyes; from here they
        /// follow the head. Nothing here depends on where the battlefield was put: the tray is under the eyes, not at
        /// the field's edge.
        /// </summary>
        void OnPlaced()
        {
            if (Placed || Controller == null) return;
            HeadPoseState head = Controller.AnchorHead;
            _hudFollow.Snap(head, HudPlace, h => Facing(h, 0f));
            _trayFollow.Snap(head, TrayPlace, h => Facing(h, 0f));
            Placed = true;
            Debug.Log("[AR] HUD at " + _hudFollow.Position.ToString("0.00") + " and the tray's place at " + _trayFollow.Position.ToString("0.00") + " (room), from the head " +
                      head.Position.ToString("0.00") + "; they follow the head's position and turn beyond " + _config.FollowDeadZoneMetres.ToString("0.00") + " m / " +
                      _config.FollowDeadZoneDegrees.ToString("0") + "°");
        }

        /// <summary>A point before the eyes: along the head's turn (the horizontal), this far away and this far above them (negative: below).</summary>
        static Vector3 Before(HeadPoseState head, float distance, float up)
            => head.Position + ArFollower.Flat(head) * distance + Vector3.up * up;

        Vector3 HudPlace(HeadPoseState head) => Before(head, _config.HudDistance, _config.HudRise);

        /// <summary>
        /// The tray's place: on the plane the battlefield stands on, before its near edge — where the line before the
        /// eyes meets the field's ground, three tenths of the way back from it — so that it is a board laid before the
        /// scene, never a board held up in front of it. Its top edge stays under the line from the eyes to the near edge
        /// by three centimetres whatever side the player stands on (at the opening the ground is 0.35 m below the eyes
        /// and its near edge 1.33 m away: the line falls 14.7°; the tray is 0.93 m away, its top edge at 16°), and its
        /// lower edge clears the plaza (SpatialConfig.TrayRise). When the line before the eyes misses the ground, or the
        /// eyes are over it, the tray floats TrayDistance before the eyes, TrayDrop below them.
        /// </summary>
        Vector3 TrayPlace(HeadPoseState head)
        {
            float near = NearEdge(head);
            if (near > _config.TrayNearest)
            {
                float d = Mathf.Clamp(near * (1f - _config.TrayGapShare), _config.TrayNearest, _config.TrayFarthest);
                return new Vector3(head.Position.x, Controller.AnchorPosition.y + _config.TrayRise, head.Position.z) + ArFollower.Flat(head) * d;
            }
            return Before(head, _config.TrayDistance, -_config.TrayDrop);
        }

        /// <summary>
        /// Where the horizontal line before the eyes meets the battlefield's ground, in metres from the eyes: 0 when
        /// the eyes are over it, infinite when the line misses it.
        /// </summary>
        public float NearEdge(HeadPoseState head)
        {
            BattlefieldSpace space = Controller != null ? Controller.Space : null;
            if (space == null) return float.PositiveInfinity;
            Vector3 origin = new Vector3(head.Position.x, Controller.AnchorPosition.y, head.Position.z);
            Quaternion toLocal = Quaternion.Inverse(space.Rotation);
            Vector3 p = (toLocal * (origin - space.Position)) / Mathf.Max(0.0001f, space.Scale);
            Vector3 d = toLocal * ArFollower.Flat(head);
            Bounds b = BattlefieldSpace.LocalBounds;
            float t = RayMeetsGround(new Vector2(p.x, p.z), new Vector2(d.x, d.z), new Vector2(b.min.x, b.min.z), new Vector2(b.max.x, b.max.z));
            return float.IsInfinity(t) ? t : t * space.Scale;
        }

        /// <summary>A line across a horizontal rectangle: how far along the line its near side is (0: the start is inside; infinite: it misses).</summary>
        static float RayMeetsGround(Vector2 origin, Vector2 direction, Vector2 min, Vector2 max)
        {
            float lo = 0f, hi = float.PositiveInfinity;
            for (int axis = 0; axis < 2; axis++)
            {
                float o = axis == 0 ? origin.x : origin.y, d = axis == 0 ? direction.x : direction.y;
                float a = axis == 0 ? min.x : min.y, b = axis == 0 ? max.x : max.y;
                if (Mathf.Abs(d) < 1e-6f) { if (o < a || o > b) return float.PositiveInfinity; continue; }
                float t1 = (a - o) / d, t2 = (b - o) / d;
                if (t1 > t2) { float swap = t1; t1 = t2; t2 = swap; }
                lo = Mathf.Max(lo, t1);
                hi = Mathf.Min(hi, t2);
                if (lo > hi) return float.PositiveInfinity;
            }
            return lo;
        }

        /// <summary>
        /// The panel turned to the head's turn as it is now; the tilt leans it back (0: upright, 90: lying with its face
        /// up). A canvas shows its face towards its own −z, so its +z is made to point away from the head, along the
        /// head's turn. (Written the other way round on 2026-12-02, the HUD and the tray showed their backs: every word
        /// mirrored — seen on the first renders through the device's field of view, and by nothing else.)
        /// </summary>
        static Quaternion Facing(HeadPoseState head, float tilt)
            => Quaternion.LookRotation(ArFollower.Flat(head), Vector3.up) * Tilt(tilt);

        /// <summary>Leans a panel back by some degrees, about its own right axis.</summary>
        static Quaternion Tilt(float degrees) => Quaternion.AngleAxis(degrees, Vector3.right);

        static void Put(ArPanel panel, Vector3 position, Quaternion rotation)
        {
            Transform t = panel.Transform;
            t.localPosition = position;
            t.localRotation = rotation;
            t.localScale = Vector3.one * 0.01f;          // a panel's own units are centimetres: 0.01 is its real size
        }

        // ---- the HUD above the eyes ----

        void BuildHud()
        {
            _hud.Back(new Color(ArTheme.InkDeep.r, ArTheme.InkDeep.g, ArTheme.InkDeep.b, 0.62f));
            _hudWave = _hud.Text("hudWave", 0.6f, 3.5f, 15.4f, 2.4f, 1.7f, ArTheme.Paper, TextAlignmentOptions.Left);
            _bossBar = _hud.Bar("bossBar", 0.6f, 2.85f, 15.4f, 0.3f, ArTheme.Gold);
            _hudCore = _hud.Text("hudCore", 16.4f, 3.5f, 12f, 2.4f, 1.7f, ArTheme.Paper, TextAlignmentOptions.Left);
            _coreBar = _hud.Bar("coreBar", 16.4f, 2.85f, 12f, 0.3f, ArTheme.Jade);
            _hudCry = _hud.Text("hudCry", 28.8f, 3.5f, 6.6f, 2.4f, 1.7f, ArTheme.Gold, TextAlignmentOptions.Left);
            _hudRift = _hud.Text("hudRift", 0.6f, 0.3f, 11.4f, 2.2f, 1.35f, ArTheme.Jade, TextAlignmentOptions.Left);
            _hudHint = _hud.Text("hudHint", 12.6f, 0.3f, 22.8f, 2.2f, 1.3f, ArTheme.Paper, TextAlignmentOptions.Left);   // the hint is said here too while the tray is hidden
        }

        /// <summary>For tests: the HUD's words.</summary>
        public string HudWave => _hudWave.text;
        public string HudCore => _hudCore.text;
        public string HudCrystals => _hudCry.text;
        public string HudRift => _hudRift.text;
        public float HudCoreFill => _coreBar.rectTransform.anchorMax.x - _coreBar.rectTransform.anchorMin.x;

        void DrawHud(ArSnapshot s, bool trayShown)
        {
            if (!_hud.Visible) return;
            string phase = s.Phase == RunPhase.Wave ? " · 进行中" : s.Phase == RunPhase.Finished ? " · 结束" : " · 整备";
            _hudWave.text = s.BossActive ? "决战 · 断界将 " + Mathf.CeilToInt(s.BossHp01 * 100f) + "%"
                : s.BossPending ? "决战将至 · " + s.WaveCount + " / " + s.WaveCount + phase
                : "第 " + Mathf.Max(1, s.Wave) + " / " + s.WaveCount + " 潮" + phase;
            _hudWave.color = s.BossActive || s.BossPending ? ArTheme.Gold : ArTheme.Paper;
            ArFills.SetFill(_bossBar, s.BossActive ? s.BossHp01 : 0f);
            _hudCore.text = "界核 " + s.CoreHp + " / " + s.CoreMaxHp;
            _hudCore.color = s.CoreHp * 3 <= s.CoreMaxHp ? ArTheme.Danger : ArTheme.Paper;
            ArFills.SetFill(_coreBar, Mathf.Clamp01((float)s.CoreHp / Mathf.Max(1, s.CoreMaxHp)));
            _hudCry.text = "晶石 " + s.Crystals;
            _hudRift.text = "裂隙能量 " + s.RiftEnergy + " / " + s.RiftEnergyMax;
            _hudHint.text = trayShown ? " " : Hint(s);
        }

        // ---- the tray below the eyes ----

        void BuildConsole()
        {
            // 38 x 6.9 cm, seen from above and in front: the three guard cards in the middle with the two orders of the
            // battle to their right, and under them the line that says what to do next. The state of the battle (the
            // wave, the core, the crystals, the rift energy) is in the HUD above the eyes since AR03-H4.
            _console.Back(ArTheme.Ink);
            _start = _console.Button("start", "开始潮汐", 31.4f, 4.85f, 6f, 1.7f, ArTheme.Bronze, () => _battle.ArBeginWave());
            _pause = _console.Button("pause", "暂停", 31.4f, 3.0f, 6f, 1.7f, ArTheme.InkLight, () => _battle.ArSetPaused(true));
            _card[0] = _console.Card("card0", 0.6f, "bolt");
            _card[1] = _console.Card("card1", 10.5f, "piercer");
            _card[2] = _console.Card("card2", 20.4f, "frost");
            _hint = _console.Text("hint", 0.6f, 0.2f, 36.8f, 2.5f, 1.3f, ArTheme.Jade, TextAlignmentOptions.Left);
            _console.Line(0f, 2.75f, 38f, 0.1f, ArTheme.BronzeDim);
        }

        void DrawConsole(ArSnapshot s)
        {
            if (!_console.Visible) return;
            bool prep = s.Phase == RunPhase.Prep;
            _start.Show = prep;
            _start.SetText(s.BossPending ? "开始决战" : "开始潮汐");
            _pause.Show = true;
            _pause.SetText("暂停");
            for (int i = 0; i < _card.Length && i < s.Guards.Length; i++)
            {
                ArGuardInfo g = s.Guards[i];
                _card[i].SetText(g.Name + "  <size=80%>" + g.Cost + "</size>");
                _card[i].Sub(g.Text);
                _card[i].Enabled = g.Affordable && s.Running;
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
            if (_armedCard == type) { _armedCard = -1; return; }
            _armedCard = type;
            _contextTarget = null;
            _battle.ArSelectGuard(type);
        }

        string Hint(ArSnapshot s)
        {
            if (PointerLost) return !ControllerHeadTracked ? "头部追踪丢失 · 稍等片刻" : "控制器射线不可用 · 晃动一下 Station Pro 或按任意键";
            if (_dragging) return _dragLine;
            if (s.Toast != null) return s.Toast;
            if (s.Paused) return "已暂停";
            if (_armedCard >= 0 && _armedCard < s.Guards.Length) return "已选 " + s.Guards[_armedCard].Name + " · 射线指向空塔位点击即部署 · 再点一次卡片取消";
            if (s.LinkCooldownLeft > 0f && !s.LinkActive) return "裂隙冷却 " + Mathf.CeilToInt(s.LinkCooldownLeft) + " 秒";
            if (s.Phase == RunPhase.Prep && s.Wave == 0 && NoGuards(s))
                return "点击卡片再点塔位部署 · 或把卡片拖到塔位 · 然后开始潮汐";
            if (s.Phase == RunPhase.Prep && NoGuards(s) && s.Crystals < 35) return "晶石不足 · 开始下一潮赢回晶石";
            if (s.Phase == RunPhase.Prep) return "整备 · 寒霜减速配合震弩聚敌 · 开始潮汐后可开门";
            if (s.Phase == RunPhase.Wave) return s.LinkActive ? "裂隙已开 · 敌人正被改道" : s.BossActive ? "断界将免疫 · 外门送走随从破盾" : s.Wave <= 1 ? "第一潮先试伏击 · 送入另一条路的内门并定身" : s.Wave == 2 ? "聚敌 · 跨路送到外门，配合寒霜与震弩" : "内门回流争取时间 · 每敌限一次";
            return " ";
        }

        bool ControllerHeadTracked { get; set; }

        static bool NoGuards(ArSnapshot s)
        {
            foreach (var slot in s.Slots) if (slot.Occupied) return false;
            return true;
        }

        // ---- the pad's panel: the pad that was picked, in the tray's place ----

        void BuildContext()
        {
            _context.Back(ArTheme.Ink);
            _ctxTitle = _context.Text("ctxTitle", 0.6f, 5.9f, 29.6f, 2.2f, 1.7f, ArTheme.Gold, TextAlignmentOptions.Left);
            _ctxCancel = _context.Button("ctxCancel", "收起", 30.8f, 6.0f, 6.6f, 2.0f, ArTheme.InkLight, CloseContext);
            _ctxBar = _context.Bar("ctxBar", 0.6f, 5.45f, 36.8f, 0.3f, ArTheme.Jade);
            _ctxText = _context.Text("ctxText", 0.6f, 3.7f, 36.8f, 1.7f, 1.35f, ArTheme.Paper, TextAlignmentOptions.Left);
            for (int i = 0; i < 3; i++)
            {
                int type = i;
                _deploy[i] = _context.Button("deploy" + i, "", 0.6f + i * 12.45f, 0.2f, 11.9f, 3.2f, ArTheme.InkLight, () => Deploy(type));
            }
            _unlock = _context.Button("unlock", "解锁塔位", 0.6f, 0.2f, 36.8f, 3.2f, ArTheme.Bronze, () => Unlock());
        }

        void DrawContext(ArSnapshot s)
        {
            if (!_context.Visible) return;
            int slot = _contextTarget.Value.Index;
            ArSlotInfo info = s.Slots[slot];
            bool occupied = info.Occupied;
            ArGuardInfo guard = occupied ? s.Guards[Mathf.Clamp(info.GuardType, 0, s.Guards.Length - 1)] : null;
            _ctxTitle.text = "塔位 " + (slot + 1) + (occupied ? " · " + guard.Name : info.Unlocked ? " · 空位" : " · 未解锁");
            _ctxText.text = occupied ? guard.Text + "\n<size=85%>自动攻击射程内的敌人 · 守卫会被掷矛者击毁</size>"
                : info.Unlocked ? "点击一张卡片，把守卫部署在这里" : " ";
            ArFills.SetFill(_ctxBar, occupied ? info.Hp01 : 0f);
            for (int i = 0; i < 3 && i < s.Guards.Length; i++)
            {
                ArGuardInfo g = s.Guards[i];
                _deploy[i].Show = !occupied && info.Unlocked;
                _deploy[i].SetText(g.Name + "\n<size=80%>" + g.Cost + "</size>");
                _deploy[i].Enabled = g.Affordable && s.Running;
                _deploy[i].Chosen = s.SelectedGuard == i;
            }
            _unlock.Show = !occupied && !info.Unlocked;
            _unlock.SetText(info.UnlockCost > 0 ? "解锁 · 晶石 " + info.UnlockCost : "解锁塔位");
            _unlock.Enabled = s.Crystals >= info.UnlockCost;
        }

        // ---- the rift panel, in the tray's place ----

        void BuildRift()
        {
            _rift.Back(ArTheme.Ink);
            _riftTitle = _rift.Text("riftTitle", 0.6f, 5.9f, 29.6f, 2.2f, 1.6f, ArTheme.Gold, TextAlignmentOptions.Left);
            _seal = _rift.Button("seal", "封门护核", 20f, 6f, 10f, 2f, ArTheme.Bronze, () => { _battle.ArSeal(); CloseRift(); });
            _riftCancel = _rift.Button("riftCancel", "收起", 30.8f, 6.0f, 6.6f, 2.0f, ArTheme.InkLight, CloseRift);
            for (int i = 0; i < 3; i++)
            {
                _riftRow[i] = _rift.Text("riftRow" + i, 0.6f, 3.75f - i * 1.7f, 27.6f, 1.6f, 1.25f, ArTheme.Paper, TextAlignmentOptions.Left);
                _riftGo[i] = _rift.Button("riftGo" + i, "开启", 28.6f, 3.75f - i * 1.7f, 8.8f, 1.6f, ArTheme.Bronze, OpenRift(i));
            }
        }

        public ArRiftInfo PreviewRoute
        {
            get
            {
                if (!_rift.Visible || !_riftTarget.HasValue || Snapshot == null) return null;
                int pick = -1;
                for (int i = 0; i < 3; i++)
                {
                    if (!_riftGo[i].Show) continue;
                    int j = _routes[i];
                    if (j >= Snapshot.Rifts.Length) continue;
                    if (_hoverButton == _riftGo[i]) return Snapshot.Rifts[j];
                    if (pick < 0 && Snapshot.Rifts[j].Entry == _riftTarget.Value.Index) pick = j;
                }
                return pick < 0 ? null : Snapshot.Rifts[pick];
            }
        }

        void DrawRift(ArSnapshot s)
        {
            if (!_rift.Visible) return;
            int lane = _riftTarget.HasValue ? _riftTarget.Value.Index / 2 : 0;
            _seal.Show = s.CanSeal;
            _riftTitle.text = s.LinkActive ? "通道开启 · 剩 " + Mathf.CeilToInt(s.LinkLeft) + " 秒"
                : s.LinkCooldownLeft > 0 ? "冷却 " + Mathf.CeilToInt(s.LinkCooldownLeft) + " 秒"
                : "本路裂隙 · 持续 " + s.RiftDuration + " 秒 · 冷却 " + s.RiftCooldown + " 秒";
            int row = 0;
            for (int j = 0; j < s.Rifts.Length && row < 3; j++)
            {
                var r = s.Rifts[j];
                if (r.Entry / 2 != lane) continue;
                int i = row++;
                _routes[i] = j;
                bool suggested = s.SuggestedRift == r.Entry && r.Ready;
                _riftRow[i].text = (suggested ? "建议 · " : "") + r.Action + "  " + r.EntryName + " → " + r.ExitName + "  " + r.Cost + "能  "
                    + (r.Ready ? r.Incoming + " 接近" : r.Why);
                _riftRow[i].color = r.Ready ? (suggested || r.Entry == _riftTarget?.Index ? ArTheme.Gold : ArTheme.Paper) : ArTheme.PaperDim;
                _riftGo[i].Show = true;
                _riftGo[i].Enabled = r.Ready;
            }
            for (int i = row; i < 3; i++)
            {
                _riftRow[i].text = "";
                _riftGo[i].Show = false;
            }
        }

        // ---- the modal panel: the upgrade choice, the result (as the user approved it) ----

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
                if (!has) { _chooseText[i].text = " "; continue; }   // nothing of the upgrade stays over the result
                ArUpgradeInfo u = s.Upgrades[i];
                string text = "<color=#f2c860>" + u.School + "</color>\n<b>" + u.Name + "</b>\n" + u.Text;
                if (_chooseText[i].text != text) _chooseText[i].text = text;
            }
        }

        // ---- the pause menu: go on, or begin again (asked twice) ----

        readonly ArButton[] _levels = new ArButton[3];
        void BuildPauseMenu()
        {
            _pauseMenu.Back(ArTheme.Ink);
            for (int i = 0; i < 3; i++)
            {
                int group = i;
                _levels[i] = _pauseMenu.Button("level" + i, "音量", .6f + 9f*i, 5.65f, 8.7f, 2f, ArTheme.InkLight, () => BattleSound.StepLevel(group));
            }
            _pauseTitle = _pauseMenu.Text("pauseTitle", 0.6f, 7.6f, 26.8f, 2.4f, 1.9f, ArTheme.Gold, TextAlignmentOptions.Left);
            _resume = _pauseMenu.Button("resume", "继续", 0.6f, 3.1f, 26.8f, 2.2f, ArTheme.Bronze, () => _battle.ArSetPaused(false));
            _restart = _pauseMenu.Button("restart", "重新开始", 0.6f, 0.4f, 26.8f, 2.2f, ArTheme.InkLight, RestartPressed);
        }

        void RestartPressed()
        {
            if (!_confirmRestart)
            {
                _confirmRestart = true;    // the first click asks; the second begins again
                return;
            }
            _confirmRestart = false;
            LetGo();
            _battle.ArRestart();
        }

        void DrawPauseMenu()
        {
            if (!_pauseMenu.Visible) return;
            _pauseTitle.text = "已暂停 · 点按循环调节";
            var d = BattleSound.SpatialLevels;
            foreach (var level in _levels) level.Show = d != null;
            if (d != null)
            {
                _levels[0].SetText("总音 " + Mathf.RoundToInt(100*d.master));
                _levels[1].SetText("音乐 " + Mathf.RoundToInt(100*d.music));
                _levels[2].SetText("音效 " + Mathf.RoundToInt(100*d.battle));
            }
            _restart.SetText(_confirmRestart ? "确认重新开始？再点一次" : "重新开始");
            _restart.Chosen = _confirmRestart;
        }

        // ---- what the battlefield's picks become ----

        /// <summary>A pad or a gate was clicked: the pad's panel, or the rift panel on that gate, opens in the tray's place.</summary>
        public void Pick(SpatialTarget target)
        {
            if (BattlefieldBlocked) return;   // the cards of the upgrade, the result or the pause menu are up: the battlefield gets nothing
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
                ArRiftInfo r = s.Rifts[_routes[index]];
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
            ArPanel p = Panel(panel);
            return p != null ? p.Button(name) : null;
        }

        public ArPanel Panel(string name) => name == "Hud" ? _hud : name == "Console" ? _console : name == "Context" ? _context : name == "Rift" ? _rift
            : name == "Modal" ? _modal : name == "PauseMenu" ? _pauseMenu : null;
    }
}
