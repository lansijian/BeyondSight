// The battle's interface in the room (AR03, 2026-11-30): Unity's own uGUI with TextMeshPro, in world space,
// hit by the hand's ray. On a spatial launch it stands in place of what the PC draws on the screen.
//
// Where it stands: every panel is a world-space canvas under the rig placement (BattlefieldSpace, rule 2),
// so it has its size in real metres whatever the battlefield's scale, and its local position is a
// tracking-space value.
//
// How it is used: nothing here needs a keyboard or a mouse. A hand's ray over a button lights it; keeping
// the pinch on it for the controller's ConfirmSeconds fills it and presses it — the time two hands take to
// begin a manipulation, so a pinch that turns into a two-hand gesture presses nothing. While a panel is
// under the ray, the pad behind it is not picked (SpatialBattlefieldView asks this first).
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
        /// <summary>The panel under the active hand's ray in this frame (null: none).</summary>
        public ArPanel Hovered { get; private set; }

        /// <summary>The name of that button.</summary>
        public string HoveredButton => _hoverButton != null ? _hoverButton.Name : null;

        /// <summary>True when a button stands under the active hand's ray.</summary>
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
        public ArPanel Placement => _placement;

        /// <summary>The pad or gate the context / rift panel is open on (null: closed).</summary>
        public SpatialTarget? ContextTarget => _contextTarget;
        public SpatialTarget? RiftTarget => _riftTarget;
        public bool RiftForced => _riftForced;

        /// <summary>A button was pressed: its panel and its name (for a sound, or a test).</summary>
        public event Action<ArPanel, string> Pressed;

        Transform _root;
        BattlefieldSpace _space;
        BattleController _battle;
        ArPanel _console, _context, _rift, _modal, _placement;
        readonly List<ArPanel> _order = new List<ArPanel>();   // hit test order: the modal panel first, the console last
        Sprite _round;
        SpatialTarget? _contextTarget;
        SpatialTarget? _riftTarget;
        bool _riftForced;
        bool _placementHidden;
        ArButton _hoverButton;
        double _holdStart = -1.0;
        bool _modalWasOpen;
        Vector3 _modalAt;

        // console
        ArButton _start, _pause, _restart;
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
        // placement
        TMP_Text _placeText;
        ArButton _placeConfirm, _placeAgain, _placeScale, _placeCancel;

        void Awake()
        {
            _root = LaunchContext.RigPlacement != null ? LaunchContext.RigPlacement : transform;
            _space = BattlefieldSpace.Current;
            _round = ArSprites.Round();
            ArFont.Get();
            _console = MakePanel("Console", 60f, 17f);
            _context = MakePanel("Context", 26f, 15f);
            _rift = MakePanel("Rift", 32f, 15f);
            _modal = MakePanel("Modal", 54f, 22f);
            _placement = MakePanel("Placement", 52f, 7f);
            BuildConsole();
            BuildContext();
            BuildRift();
            BuildModal();
            BuildPlacement();
            _order.Add(_modal); _order.Add(_placement); _order.Add(_context); _order.Add(_rift); _order.Add(_console);
        }

        ArPanel MakePanel(string name, float width, float height)
        {
            var panel = new ArPanel(name, _root, width, height, _round);
            panel.Camera(LaunchContext.Camera);
            return panel;
        }

        // ---- one frame ----

        /// <summary>Draws the state of the battle and resolves the hand's ray. Called before the controller steps.</summary>
        public void Step(SpatialInputFrame frame, SpatialBattlefieldController controller, double now)
        {
            Controller = controller;
            _battle = BattleController.Live;
            if (_battle == null || controller == null) return;
            ArSnapshot s = _battle.ArSnapshot();
            Snapshot = s;
            PlacementState state = controller.State;
            bool preview = state == PlacementState.PlacementPreview || state == PlacementState.WaitingForTracking || state == PlacementState.TrackingLost;
            bool placed = state == PlacementState.Placed || state == PlacementState.Manipulating || state == PlacementState.Recovery;
            bool working = controller.Gesture.BlocksSingleHand || state == PlacementState.Manipulating;
            if (preview) _placementHidden = false;

            // Two hands take the battlefield: what was selected is let go, so nothing is ordered by accident.
            if (working && (_contextTarget.HasValue || _riftTarget.HasValue || _riftForced))
            {
                _contextTarget = null; _riftTarget = null; _riftForced = false;
                if (s.PendingSlot >= 0 || s.RiftEntry >= 0 || s.RiftExit >= 0) _battle.ArCancel();
            }
            bool modal = s.Finished || s.UpgradeOpen;
            if (modal)
            {
                if (!_modalWasOpen)
                {
                    Vector3 forward = frame.Head.Rotation * Vector3.forward; forward.y = 0f;
                    _modalAt = frame.Head.Position + (forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward) * 0.9f
                        + Vector3.down * 0.12f;
                }
                _modalWasOpen = true;
            }
            else _modalWasOpen = false;

            _modal.Visible = modal;
            _placement.Visible = !modal && (preview || (placed && !_placementHidden));
            _console.Visible = placed && !modal;
            _context.Visible = placed && !modal && !s.Paused && _contextTarget.HasValue;
            _rift.Visible = placed && !modal && !s.Paused && (_riftTarget.HasValue || _riftForced);

            DrawConsole(s);
            DrawContext(s);
            DrawRift(s);
            DrawModal(s, modal);
            DrawPlacement(s, controller, frame.Head.Tracked);
            PlacePanels(frame, controller, s);

            // ---- the ray ----
            // No head tracking, or two hands at work (or about to be): no press, and a hold under way is dropped.
            HandState hand = frame.Hand(controller.Gesture.ActiveHand);
            bool blocked = !frame.Head.Tracked || frame.BothPinching || working;
            ArButton hit = null;
            if (!blocked && hand.Tracked && hand.RayValid)
            {
                Ray ray = hand.AimPose.ToRay();
                foreach (ArPanel panel in _order)
                {
                    if (!panel.Visible) continue;
                    hit = panel.Hit(ray, _root);
                    if (hit != null) { UnderRayDistance = panel.HitDistance; break; }
                }
            }
            if (hit != _hoverButton)
            {
                if (_hoverButton != null) _hoverButton.Progress(0f);
                _hoverButton = hit;
                _holdStart = -1.0;
            }
            Hovered = _hoverButton != null ? _hoverButton.Panel : null;
            UnderRay = _hoverButton != null;
            if (_hoverButton == null) UnderRayDistance = float.PositiveInfinity;
            float progress = 0f;
            if (_hoverButton != null && _hoverButton.Enabled && _hoverButton.Show)
            {
                if (hand.Pinching)
                {
                    if (_holdStart < 0.0) _holdStart = now;
                    progress = Mathf.Clamp01((float)((now - _holdStart) / Mathf.Max(0.01f, controller.ConfirmSeconds)));
                    if (progress >= 1f)
                    {
                        ArButton button = _hoverButton;
                        _holdStart = -1.0;
                        progress = 0f;
                        button.Press?.Invoke();
                        Pressed?.Invoke(button.Panel, button.Name);
                    }
                }
                else _holdStart = -1.0;
            }
            foreach (ArPanel panel in _order)
                foreach (ArButton button in panel.Buttons)
                {
                    button.SetHover(!blocked && button == _hoverButton);
                    if (button == _hoverButton) button.Progress(progress);
                    button.Paint();
                }
        }

        // ---- where the panels stand (tracking space) ----

        void PlacePanels(SpatialInputFrame frame, SpatialBattlefieldController controller, ArSnapshot s)
        {
            HeadPoseState head = frame.Head;
            float k = Mathf.Clamp(controller.Space.Scale / Mathf.Max(0.0001f, controller.InitialScale), 0.5f, 2f);
            float scale = Mathf.Max(0.0001f, controller.Space.Scale);
            Bounds b = BattlefieldSpace.LocalBounds;
            // The console: before the battlefield's near edge (the core's side), a little under its floor, tilted to the player.
            // At the plaza's level (the battlefield's origin height), 4 cm under it and 12 cm before its near edge.
            Vector3 near = _space.LocalToWorld(new Vector3(0f, -0.04f / scale, b.min.z - 0.12f / scale));
            _console.Place(near, head, k, 30f);
            // The rift panel: above the console.
            _rift.Place(near + Vector3.up * 0.30f * k, head, k, 12f);
            // The context panel: over the pad that was picked, lifted towards the player.
            if (_contextTarget.HasValue && _contextTarget.Value.IsPad)
            {
                Vector3 pad = _space.LocalToWorld(SpatialTarget.Pad(_contextTarget.Value.Index));
                Vector3 toHead = head.Position - pad; toHead.y = 0f;
                Vector3 side = toHead.sqrMagnitude > 0.001f ? toHead.normalized : Vector3.back;
                _context.Place(pad + Vector3.up * 0.15f * k + side * 0.03f, head, k, 15f);
            }
            // The modal panel stands where it opened and turns to the player; the placement orders sit low before the eyes.
            if (_modal.Visible) _modal.Place(_modalAt, head, k, 8f);
            // The placement orders: centred and low while the battlefield follows the ray (nothing else is shown then);
            // up and to the right once it is placed, so that they never stand between the eyes and the console.
            bool preview = controller.State == PlacementState.PlacementPreview || controller.State == PlacementState.WaitingForTracking
                || controller.State == PlacementState.TrackingLost;
            Vector3 forward = head.Rotation * Vector3.forward; forward.y = 0f;
            forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            // Up and to the LEFT once it is placed: the console's orders are at its right end, and the two must not overlap in the view.
            _placement.Place(preview ? head.Position + forward * 0.7f + Vector3.down * 0.16f
                : head.Position + forward * 0.75f - right * 0.40f + Vector3.up * 0.12f, head, k, 10f);
        }

        // ---- the console: GlobalHUD, BuildPalette, BattleControl, the hint ----

        void BuildConsole()
        {
            _console.Back(ArTheme.Ink);
            _hudWave = _console.Text("hudWave", 0.8f, 12.5f, 13f, 2.4f, 1.5f, ArTheme.Paper, TextAlignmentOptions.Left);
            _hudCore = _console.Text("hudCore", 15f, 12.5f, 12f, 2.4f, 1.5f, ArTheme.Paper, TextAlignmentOptions.Left);
            _hudCry = _console.Text("hudCry", 28f, 12.5f, 10f, 2.4f, 1.5f, ArTheme.Paper, TextAlignmentOptions.Left);
            _hudRift = _console.Text("hudRift", 39f, 12.5f, 9f, 2.4f, 1.5f, ArTheme.Paper, TextAlignmentOptions.Left);
            _coreBar = _console.Bar("coreBar", 15f, 11.9f, 12f, 0.35f, ArTheme.Jade);
            _riftBar = _console.Bar("riftBar", 39f, 11.9f, 9f, 0.35f, ArTheme.Bronze);
            _start = _console.Button("start", "开始潮汐", 49.5f, 12.4f, 10f, 2.9f, ArTheme.Bronze, () => _battle.ArBeginWave());
            _pause = _console.Button("pause", "暂停", 49.5f, 9.2f, 10f, 2.4f, ArTheme.InkLight, () => _battle.ArSetPaused(!Snapshot.Paused));
            _restart = _console.Button("restart", "重新开始", 49.5f, 6.4f, 10f, 2.4f, ArTheme.InkLight, () => { ClearSelection(); _battle.ArRestart(); });
            _card[0] = _console.Card("card0", 0.5f);
            _card[1] = _console.Card("card1", 15.2f);
            _card[2] = _console.Card("card2", 29.9f);
            _hint = _console.Text("hint", 0.8f, 0.3f, 58.4f, 3.6f, 1.3f, ArTheme.Jade, TextAlignmentOptions.Left);
            _console.Line(0f, 11.4f, 60f, 0.1f, ArTheme.BronzeDim);
            _console.Line(0f, 5.3f, 60f, 0.1f, ArTheme.BronzeDim);
        }

        void DrawConsole(ArSnapshot s)
        {
            if (!_console.Visible) return;
            _hudWave.text = s.BossActive ? "决战 · 断界将 " + Mathf.CeilToInt(s.BossHp01 * 100f) + "%"
                : s.BossPending ? "决战将至 · " + s.WaveCount + " / " + s.WaveCount
                : "第 " + Mathf.Max(1, s.Wave) + " / " + s.WaveCount + " 潮" + (s.Phase == RunPhase.Wave ? " · 进行中" : " · 整备");
            _hudCore.text = "界核 " + s.CoreHp;
            _coreBar.fillAmount = Mathf.Clamp01((float)s.CoreHp / Mathf.Max(1, s.CoreMaxHp));
            _hudCry.text = "晶石 " + s.Crystals;
            _hudRift.text = "裂隙 " + s.RiftEnergy + " / " + s.RiftEnergyMax;
            _riftBar.fillAmount = s.LinkActive ? Mathf.Clamp01(s.LinkLeft / Mathf.Max(0.01f, s.RiftDuration)) : (float)s.RiftEnergy / Mathf.Max(1, s.RiftEnergyMax);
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
                _card[i].Chosen = s.SelectedGuard == i && s.Phase == RunPhase.Prep && s.PendingSlot < 0;
                _card[i].Press = () => CardPressed(i);
            }
            _hint.text = Hint(s);
        }

        void CardPressed(int type)
        {
            ArSnapshot s = Snapshot;
            if (s == null) return;
            // A card chooses the guard: the next pad that is picked gets it. Pressing the chosen card again lets the choice go.
            if (s.SelectedGuard == type && s.PendingSlot < 0) { if (s.RiftEntry < 0 && s.RiftExit < 0) _battle.ArCancel(); return; }
            _battle.ArSelectGuard(type);
        }

        string Hint(ArSnapshot s)
        {
            if (s.Toast != null) return s.Toast;
            if (s.Paused) return "已暂停 · 指向“继续”并捏合";
            if (s.LinkCooldownLeft > 0f && !s.LinkActive) return "裂隙冷却 " + Mathf.CeilToInt(s.LinkCooldownLeft) + " 秒";
            if (s.Phase == RunPhase.Prep && s.Wave == 0 && NoGuards(s))
                return "指向守卫卡片捏合选择 · 指向塔位捏合部署 · 双手捏合可移动战场 · 然后开始潮汐";
            if (s.Phase == RunPhase.Prep && NoGuards(s) && s.Crystals < 35) return "晶石不足 · 开始下一潮赢回晶石";
            if (s.Phase == RunPhase.Prep) return "整备 · 补塔或开启裂隙 · 然后开始潮汐";
            if (s.Phase == RunPhase.Wave) return s.LinkActive ? "裂隙已开 · 敌人正被改道" : "指向门捏合可开启裂隙，把敌人改道";
            return " ";
        }

        static bool NoGuards(ArSnapshot s)
        {
            foreach (var slot in s.Slots) if (slot.Occupied) return false;
            return true;
        }

        // ---- the context panel: the pad that was picked ----

        void BuildContext()
        {
            _context.Back(ArTheme.Ink);
            _ctxTitle = _context.Text("ctxTitle", 0.6f, 12.3f, 18f, 2.2f, 1.5f, ArTheme.Gold, TextAlignmentOptions.Left);
            _ctxBar = _context.Bar("ctxBar", 0.6f, 11.7f, 24.8f, 0.3f, ArTheme.Jade);
            _ctxText = _context.Text("ctxText", 0.6f, 9.0f, 24.8f, 2.4f, 1.25f, ArTheme.Paper, TextAlignmentOptions.Left);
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
                _ctxText.text = "捏合一张卡片，把守卫部署在这里";
            }
            _ctxBar.fillAmount = info.Occupied ? info.Hp01 : info.Unlocked ? 1f : 0f;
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
            _riftTitle = _rift.Text("riftTitle", 0.6f, 12.3f, 22f, 2.2f, 1.5f, ArTheme.Gold, TextAlignmentOptions.Left);
            for (int i = 0; i < 3; i++)
            {
                _riftRow[i] = _rift.Text("riftRow" + i, 0.6f, 9.5f - i * 3.5f, 21.2f, 3.1f, 1.3f, ArTheme.Paper, TextAlignmentOptions.Left);
                _riftGo[i] = _rift.Button("riftGo" + i, "开启", 22.2f, 9.8f - i * 3.5f, 9.2f, 2.6f, ArTheme.Bronze, OpenRift(i));
            }
            _riftText = _rift.Text("riftText", 0.6f, 0.2f, 30.8f, 2.4f, 1.1f, ArTheme.Jade, TextAlignmentOptions.Left);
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
                _riftRow[i].text = (picked ? "▶ " : "") + r.EntryName + " → " + r.ExitName + (r.Ready ? "" : "   <size=85%>" + r.Why + "</size>");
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
            _modalTitle = _modal.Text("modalTitle", 0.6f, 18.6f, 52.8f, 2.6f, 1.7f, ArTheme.Gold, TextAlignmentOptions.Left);
            _modalText = _modal.Text("modalText", 0.6f, 15.9f, 52.8f, 2.4f, 1.3f, ArTheme.Paper, TextAlignmentOptions.Left);
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                _choose[i] = _modal.Button("choose" + i, " ", 0.6f + i * 17.6f, 4.4f, 17f, 10.8f, ArTheme.InkLight, () => Choose(index));
                _chooseText[i] = _modal.Text("chooseText" + i, 1.2f + i * 17.6f, 4.8f, 15.8f, 10f, 1.2f, ArTheme.Paper, TextAlignmentOptions.TopLeft);
            }
            _skip = _modal.Button("skip", "跳过强化", 0.6f, 0.6f, 16f, 3.2f, ArTheme.InkLight, () => _battle.ArSkipUpgrade());
            _again = _modal.Button("again", "再玩一次", 19f, 0.6f, 34.4f, 3.2f, ArTheme.Bronze, () => { ClearSelection(); _battle.ArRestart(); });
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
                : "三选一 · 指向卡片并捏合确认";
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

        // ---- the placement orders ----

        void BuildPlacement()
        {
            _placement.Back(ArTheme.Ink);
            _placeText = _placement.Text("placeText", 0.6f, 3.6f, 51f, 3.0f, 1.3f, ArTheme.Paper, TextAlignmentOptions.Left);
            _placeConfirm = _placement.Button("placeConfirm", "确认放置", 0.6f, 0.4f, 12f, 2.8f, ArTheme.Bronze, () => Controller.Confirm());
            _placeAgain = _placement.Button("placeAgain", "重新放置", 13.4f, 0.4f, 12f, 2.8f, ArTheme.InkLight, () => { ClearSelection(); Controller.Replace(); });
            _placeScale = _placement.Button("placeScale", "恢复尺度", 26.2f, 0.4f, 12f, 2.8f, ArTheme.InkLight, () => Controller.ResetScale());
            _placeCancel = _placement.Button("placeCancel", "收起", 39f, 0.4f, 12.4f, 2.8f, ArTheme.InkLight, () => _placementHidden = true);
        }

        void DrawPlacement(ArSnapshot s, SpatialBattlefieldController controller, bool headTracked)
        {
            if (!_placement.Visible) return;
            bool preview = controller.State == PlacementState.PlacementPreview || controller.State == PlacementState.WaitingForTracking
                || controller.State == PlacementState.TrackingLost;
            _placeText.text = !headTracked ? "追踪丢失 · 把手收回视野，稍等片刻"
                : preview ? "看向桌面 · 战场跟着你的指向 · 指向“确认放置”并捏合" : "双手捏合可移动、放大或旋转战场 · “恢复尺度”回到初始大小";
            _placeConfirm.Show = preview;
            _placeAgain.Show = !preview;
            _placeScale.Show = !preview;
            _placeCancel.Show = !preview;
        }

        // ---- what the battlefield's picks become ----

        /// <summary>A pad or a gate was picked by the controller: the pad's panel, or the rift panel on that gate, opens.</summary>
        public void Pick(SpatialTarget target)
        {
            if (target.IsPad) { _contextTarget = target; _riftTarget = null; _riftForced = false; }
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

        void ClearSelection()
        {
            if (_battle != null) _battle.ArCancel();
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
            foreach (string p in new[] { "Console", "Context", "Rift", "Modal", "Placement" })
                if (p == panel) return Panel(p)?.Button(name);
            return null;
        }

        public ArPanel Panel(string name) => name == "Console" ? _console : name == "Context" ? _context : name == "Rift" ? _rift
            : name == "Modal" ? _modal : name == "Placement" ? _placement : null;
    }
}
