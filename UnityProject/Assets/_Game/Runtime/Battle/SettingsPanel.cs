// The settings panel (2026-11-29, the Polish Phase): how the game is shown and how loud it is.
//
// Opened with the gear at the right end of the top bar and from the pause panel. While it is open the battle stands
// still (BattleController.Update), and Esc or "返回" closes it. What is changed takes effect at once and is saved
// (DisplaySetup, GameSettings), so that the next start opens the way it was left.
//
// Three pages: 显示 (mode, display, size, quality, reduced motion), 声音 (five volumes), 操作 (the keys).
// Everything on it is drawn with the skin's own shapes: the list of sizes too, which scrolls with the wheel over it
// and has a bar of its own (the interface framework's scroll view came in the default skin's grey, with a bar of
// its own at the bottom: Evidence/Q165_settings).
// An evidence launch manages nothing unless it has -bsDisplay; the panel can still be opened there (-bsSettingsAt
// <seconds>, -bsSettingsTab <n>) to be captured.
using BeyondSight.Boot;
using UnityEngine;

namespace BeyondSight.Battle
{
    public sealed class SettingsPanel
    {
        public bool IsOpen;
        public int Tab;                       // 0 显示, 1 声音, 2 操作
        /// <summary>The panel as it was last drawn: while it is open, the mouse is let to nothing outside it.</summary>
        public Rect Box;

        public SettingsPanel() { DisplaySetup.Changed += () => _drag = null; }

        static readonly string[] Tabs = { "显示", "声音", "操作" };
        static readonly string[] Modes = { "无边框全屏", "窗口" };
        static readonly string[] QualityNames = { "极低", "低", "中", "高", "很高", "极高" };
        static readonly string[] VolumeNames = { "总音量", "战斗音效", "界面音效", "环境音", "音乐" };

        // The volumes as the sliders hold them while one is being dragged; they are saved when the drag ends.
        float[] _drag;
        bool _soundDrag;
        // The sizes and the displays, read once and read again when the display changes (Screen.resolutions is a new
        // array every time it is asked for).
        System.Collections.Generic.List<DisplaySetup.Size> _sizes;
        int _sizesOfWidth, _sizesOfHeight;
        string[] _displayLabels;
        float _listScroll;                    // of the list of sizes, pixels

        public void Open(int tab = 0) { IsOpen = true; Tab = tab; _drag = null; _listScroll = 0f; _sizes = null; }
        public void Close() { IsOpen = false; _drag = null; }

        /// <summary>Esc closes. Returns true when the key was used.</summary>
        public bool HandleKeys()
        {
            if (Event.current.type != EventType.KeyDown || Event.current.keyCode != KeyCode.Escape) return false;
            Event.current.Use();
            Close();
            return true;
        }

        // Reference pixels (scaled by HudSkin.S): the panel, its left column of pages, a row of the page.
        const float W = 860f, H = 612f, TabW = 168f, RowH = 58f, ListH = 150f;

        public void Draw(Font f, bool managed)
        {
            float s = HudSkin.S;
            var r = new Rect(Screen.width * 0.5f - W * 0.5f * s, Screen.height * 0.5f - H * 0.5f * s, W * s, H * s);
            Box = r;
            HudDraw.Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.50f));
            HudSkin.Panel(r, HudSkin.GlassDeep);
            HudSkin.CornerMarks(r, 12f * s);
            HudSkin.Label(new Rect(r.x, r.y + 18f * s, r.width, 42f * s), "设置", f, 28f, HudSkin.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            HudDraw.Fill(new Rect(r.x + 24f * s, r.y + 70f * s, r.width - 48f * s, 1f), HudSkin.Bronze);

            // Pages, down the left.
            for (int i = 0; i < Tabs.Length; i++)
            {
                var b = new Rect(r.x + 18f * s, r.y + (90f + i * 46f) * s, TabW * s, 38f * s);
                bool on = i == Tab;
                float hov = HudWidgets.Hover("tab" + i, b);
                HudSkin.Shape(b, on ? HudSkin.Gold : Color.Lerp(HudSkin.Bronze, HudSkin.Jade, hov));
                HudSkin.Shape(new Rect(b.x + 1.5f, b.y + 1.5f, b.width - 3f, b.height - 3f), on ? HudSkin.JadeFill : Color.Lerp(HudSkin.Glass, HudSkin.GlassLight, hov));
                HudSkin.Label(b, Tabs[i], f, 16f, on ? HudSkin.Ink : HudSkin.InkDim, TextAnchor.MiddleCenter, on ? FontStyle.Bold : FontStyle.Normal);
                if (HudSkin.Click(b)) { Tab = i; _listScroll = 0f; }
            }
            if (!managed)
                HudSkin.Label(new Rect(r.x + 18f * s, r.y + (90f + Tabs.Length * 46f + 10f) * s, TabW * s, 60f * s), "这次启动不带设置\n（取证运行）", f, 12f, HudSkin.Amber, TextAnchor.MiddleCenter);

            // The page, above the line of its hint and the buttons.
            var page = new Rect(r.x + (TabW + 40f) * s, r.y + 84f * s, r.width - (TabW + 64f) * s, H * s - 84f * s - 84f * s);
            float y = page.y;
            var d = DisplaySetup.Managing ? DisplaySetup.Data : new SettingsData();
            string hint = "";
            if (Tab == 0) DrawDisplay(f, s, page, d, managed, ref y, out hint);
            else if (Tab == 1) DrawSound(f, s, page, d, managed, ref y, out hint);
            else DrawKeys(f, s, page, ref y, out hint);
            if (hint != "") HudSkin.Label(new Rect(page.x, r.yMax - 72f * s, page.width, 20f * s), hint, f, 12f, HudSkin.InkMuted);

            // Back, and everything as a first launch has it.
            var back = new Rect(r.xMax - 24f * s - 150f * s, r.yMax - 48f * s, 150f * s, 36f * s);
            var reset = new Rect(back.x - 12f * s - 150f * s, back.y, 150f * s, 36f * s);
            if (HudSkin.Button(back, "返回", f, 16f, true, true, "Esc")) Close();
            if (managed && HudSkin.Button(reset, "恢复默认", f, 16f, false, true)) { DisplaySetup.ResetDefaults(); _sizes = null; }
        }

        void Caption(Font f, float s, Rect row, string text)
        {
            HudSkin.Label(new Rect(row.x, row.y, 96f * s, row.height), text, f, 14f, HudSkin.InkDim);
        }

        void DrawDisplay(Font f, float s, Rect page, SettingsData d, bool managed, ref float y, out string hint)
        {
            float x = page.x + 108f * s, w = page.width - 108f * s;
            var row = new Rect(page.x, y, page.width, RowH * s);
            Caption(f, s, row, "显示模式");
            int mode = HudWidgets.Segment(new Rect(x, y + 10f * s, w, 36f * s), f, 14f, Modes, d.mode);
            if (managed && mode >= 0 && mode != d.mode) { DisplaySetup.SetMode((DisplaySetup.Mode)mode); _listScroll = 0f; }
            y += RowH * s;

            // The displays, when there is more than one.
            var displays = DisplaySetup.Monitors();
            if (displays.Count > 1)
            {
                row = new Rect(page.x, y, page.width, RowH * s);
                Caption(f, s, row, "显示器");
                int on = -1;
                var main = DisplaySetup.Display;
                if (_displayLabels == null || _displayLabels.Length != displays.Count) _displayLabels = new string[displays.Count];
                for (int i = 0; i < displays.Count; i++)
                {
                    _displayLabels[i] = "显示器 " + (i + 1) + "   " + displays[i].width + "×" + displays[i].height;
                    if (displays[i].width == main.width && displays[i].height == main.height) on = i;
                }
                int pick = HudWidgets.Segment(new Rect(x, y + 10f * s, w, 36f * s), f, 13f, _displayLabels, on);
                if (managed && pick >= 0 && pick != on) DisplaySetup.MoveToDisplay(pick);
                y += RowH * s;
            }

            // The size: a list for the modes that have one, the desktop's for the others.
            row = new Rect(page.x, y, page.width, RowH * s);
            Caption(f, s, row, "分辨率");
            bool sized = d.mode == (int)DisplaySetup.Mode.Window;
            if (!sized)
            {
                var info = DisplaySetup.Display;
                HudSkin.Label(new Rect(x, y + 10f * s, w, 36f * s), "跟随桌面的 " + info.width + "×" + info.height + "（" + info.refreshRate.value.ToString("0.##") + " 赫兹）", f, 14f, HudSkin.Ink);
                y += RowH * s;
            }
            else
            {
                DrawSizes(f, s, new Rect(x, y, w, ListH * s), d, managed);
                y += ListH * s + 8f * s;
            }

            row = new Rect(page.x, y, page.width, RowH * s);
            Caption(f, s, row, "画质");
            int levels = Mathf.Min(QualityNames.Length, DisplaySetup.QualityNames.Length);
            var names = new string[levels];
            for (int i = 0; i < levels; i++) names[i] = QualityNames[i];
            int q = Mathf.Clamp(DisplaySetup.Quality, 0, levels - 1);
            int pickQ = HudWidgets.Segment(new Rect(x, y + 10f * s, w, 36f * s), f, 13f, names, q);
            if (managed && pickQ >= 0 && pickQ != q) DisplaySetup.SetQuality(pickQ);
            y += RowH * s;
            HudSkin.Label(new Rect(x, y - 12f * s, w, 20f * s), "当前：" + QualityNames[q] + "（" + DisplaySetup.QualityNames[q] + "）", f, 12f, HudSkin.InkMuted);
            y += 26f * s;

            if (HudWidgets.Check(new Rect(page.x, y + 6f * s, 20f * s, 26f * s), "减少动态（相机和面板不做缓动）", f, 14f, d.reduceMotion)) DisplaySetup.SetReduceMotion(!d.reduceMotion);
            y += 44f * s;
            hint = "Alt+Enter 或 F11 切换全屏；窗口模式下可以拖动窗口边缘调整大小。";
        }

        // The sizes the display can show that fit on it, largest first; the one in use is marked. Scrolls with the
        // wheel over it; its bar is drawn by the skin.
        void DrawSizes(Font f, float s, Rect list, SettingsData d, bool managed)
        {
            var info = DisplaySetup.Display;
            if (_sizes == null || _sizesOfWidth != info.width || _sizesOfHeight != info.height)
            {
                _sizes = DisplaySetup.Sizes();
                _sizesOfWidth = info.width; _sizesOfHeight = info.height;
            }
            int count = 0;
            for (int i = 0; i < _sizes.Count; i++) if (_sizes[i].width <= info.width && _sizes[i].height <= info.height) count++;
            float rowH = 28f * s, pad = 5f * s, bar = 10f * s;
            float content = count * (rowH + pad) + pad, shown = list.height - 2f * pad;
            _listScroll = Mathf.Clamp(_listScroll, 0f, Mathf.Max(0f, content - shown));

            var e = Event.current;
            if (list.Contains(e.mousePosition) && e.type == EventType.ScrollWheel && content > shown)
            {
                _listScroll = Mathf.Clamp(_listScroll + e.delta.y * 28f * s, 0f, content - shown);
                e.Use();
            }
            HudSkin.Shape(list, HudSkin.Bronze);
            HudSkin.Shape(new Rect(list.x + 1.5f, list.y + 1.5f, list.width - 3f, list.height - 3f), HudSkin.GlassDeep);

            GUI.BeginGroup(list);
            float y = pad - _listScroll;
            for (int i = 0; i < _sizes.Count; i++)
            {
                var z = _sizes[i];
                if (z.width > info.width || z.height > info.height) continue;
                var row = new Rect(pad, y, list.width - 2f * pad - bar, rowH);
                if (y + rowH >= 0f && y <= list.height)
                {
                    bool on = z.width == Screen.width && z.height == Screen.height;
                    bool over = row.Contains(e.mousePosition);
                    if (on || over) HudSkin.Shape(row, on ? HudSkin.JadeFill : HudSkin.GlassLight);
                    HudSkin.Label(new Rect(row.x + 12f * s, row.y, row.width - 120f * s, row.height), z.width + " × " + z.height, f, 14f, on ? HudSkin.Ink : HudSkin.InkDim);
                    HudSkin.Label(new Rect(row.xMax - 110f * s, row.y, 98f * s, row.height), z.hz + " 赫兹", f, 12f, HudSkin.InkMuted, TextAnchor.MiddleRight);
                    if (HudSkin.Click(row) && managed && !on) DisplaySetup.SetWindow(z.width, z.height);
                }
                y += rowH + pad;
            }
            GUI.EndGroup();

            if (content > shown)
            {
                float thumb = Mathf.Max(24f * s, shown * shown / content);
                float at = list.y + pad + (shown - thumb) * (_listScroll / (content - shown));
                HudDraw.Fill(new Rect(list.xMax - bar, list.y + pad, 3f * s, shown), HudSkin.Srgb(0f, 0f, 0f, 0.4f));
                HudDraw.Fill(new Rect(list.xMax - bar, at, 3f * s, thumb), HudSkin.Gold);
            }
        }

        void DrawSound(Font f, float s, Rect page, SettingsData d, bool managed, ref float y, out string hint)
        {
            if (_drag == null) _drag = new[] { d.master, d.battle, d.ui, d.ambient, d.music };
            float x = page.x + 108f * s, w = page.width - 108f * s - 76f * s;
            bool changed = false;
            for (int i = 0; i < VolumeNames.Length; i++)
            {
                var row = new Rect(page.x, y, page.width, RowH * s);
                bool live = true;      // 音乐: a bed of plucked strings over a drone since 2026-11-29 (SoundKit, the Music bus)
                Caption(f, s, row, VolumeNames[i]);
                var track = new Rect(x, row.y + 12f * s, w, 30f * s);
                float v = HudWidgets.Slider(track, _drag[i], live ? HudSkin.Jade : HudSkin.InkMuted);
                if (live && Mathf.Abs(v - _drag[i]) > 1e-4f) { _drag[i] = v; changed = true; }
                HudSkin.Label(new Rect(track.xMax + 8f * s, row.y + 12f * s, 68f * s, 30f * s), Mathf.RoundToInt(_drag[i] * 100f) + "%", f, 15f, live ? HudSkin.Gold : HudSkin.InkMuted, TextAnchor.MiddleRight, FontStyle.Bold);
                y += RowH * s;
            }
            if (changed && managed)
            {
                // Heard at once; saved when the drag is over.
                BattleSound.ApplyVolumes(new SettingsData { master = _drag[0], battle = _drag[1], ui = _drag[2], ambient = _drag[3], music = _drag[4] });
                _soundDrag = true;
            }
            if (_soundDrag && GUIUtility.hotControl == 0)
            {
                _soundDrag = false;
                if (managed) DisplaySetup.SetVolume(_drag[0], _drag[4], _drag[1], _drag[2], _drag[3]);
            }
            hint = "M 键：静音 / 恢复。音乐是自己合成的拨弦和低音，随整备、潮汐和决战变化。";
        }

        void DrawKeys(Font f, float s, Rect page, ref float y, out string hint)
        {
            string[,] keys =
            {
                { "1  2  3", "选塔卡" }, { "滚轮", "拉近、拉远视角" }, { "中键拖动", "移动视角" }, { "右键拖动", "旋转视角" },
                { "W A S D / 方向键", "移动视角" }, { "Q  E", "旋转视角" }, { "F / Home", "回到默认视角" },
                { "拖动 / 点击", "把塔卡放到空塔位" }, { "Enter", "确认部署" }, { "Space", "开始潮汐" },
                { "先点外门、再点内门，R", "开启裂隙" }, { "Esc / 右键", "取消" }, { "P", "暂停" }, { "M", "静音" },
                { "Alt+Enter / F11", "切换全屏" },
            };
            int n = keys.GetLength(0);
            float rowH = 32f * s, colW = page.width * 0.5f;
            for (int i = 0; i < n; i++)
            {
                int col = i >= (n + 1) / 2 ? 1 : 0, rowI = col == 0 ? i : i - (n + 1) / 2;
                var row = new Rect(page.x + col * colW, y + rowI * rowH, colW - 12f * s, rowH);
                HudSkin.Label(new Rect(row.x, row.y, colW * 0.56f, row.height), keys[i, 0], f, 15f, HudSkin.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
                HudSkin.Label(new Rect(row.x + colW * 0.56f, row.y, row.width - colW * 0.56f, row.height), keys[i, 1], f, 14f, HudSkin.InkDim);
            }
            hint = "";
        }
    }
}
