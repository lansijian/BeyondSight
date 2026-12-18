// The rift chart (2026-11-27): the links a wave allows, as a player reads them.
//
// The rules roll one chart per wave (GameState.RollChart, RulesConfig.riftChartMode): each outer gate leads to one
// inner gate on another lane, known from the prep before the wave. Until then the four fixed pairs of the GDD were
// written on screen as "L1 → M2", the gates carried the same codes, and the only way to open a link was to click
// an entry, click an exit and press R. Here the chart is a panel with one row a link, in words ("左外门 → 中内门"),
// with what each link would do right now: how many units are about to reach its entry, and whether the fire that
// waits at its exit is more than the fire they would meet by staying on their lane. The same lines are drawn on
// the field, in the colour of the entry's lane, and the gates are named. A row is clicked to pick its link and
// clicked again to open it.
//
// The fire figures come from Fire (below): a reading of the guards on the field, the same the simulator's "sensible"
// policy uses (Tools\sim\Strategies.cs, Coverage). The scripted player takes -bsAutoRift smart|best to play it.
using BeyondSight.Core.Rules;
using UnityEngine;

namespace BeyondSight.Battle
{
    public sealed partial class BattleController
    {
        // ---------------------------------------------------------------- names

        // The rules and the logs keep L1..R2 (they are the GDD's names and every table is keyed by them).
        static readonly string[] GateTitles = { "左外门", "左内门", "中外门", "中内门", "右外门", "右内门" };
        static readonly string[] LaneTitles = { "左路", "中路", "右路" };
        static readonly Color[] LaneInk = { HudSkin.Srgb(0.98f, 0.60f, 0.46f), HudSkin.Srgb(0.99f, 0.86f, 0.46f), HudSkin.Srgb(0.58f, 0.93f, 0.66f) };

        static string GateTitle(int node) => node >= 0 && node < GateTitles.Length ? GateTitles[node] : "-";
        static string LinkAction(int a, int b) => Battlefield.IsExit(a) ? "回流" : Battlefield.IsExit(b) ? "伏击" : "聚敌";
        static string LinkTitle(int entry, int exit) => GateTitle(entry) + " → " + GateTitle(exit);
        static Color LaneColor(int lane) => LaneInk[lane >= 0 && lane < 3 ? lane : 1];

        // ---------------------------------------------------------------- the fire that waits along a lane

        // Fire met by a unit walking from a point of a lane to the core: every live guard's damage a second over
        // the stretch of path inside its range, and the core's own bolt inside its range. Summed from each sample
        // to the end of the lane (a suffix sum), so that one lookup answers "what waits from here on". Rebuilt when
        // a guard is placed, lost or moved: the signature is what stands on the pads. A reading for the interface and
        // the scripted player; the rules settle every hit on their own.
        const float FireStep = 0.25f;                 // rules units between two samples
        float[][] _fireRest;                          // [lane][k]: fire from k * FireStep to the core
        int[] _fireOf;                                // type + 1 of the guard on each pad, 0 for none or dead
        int _fireWave = -1;                           // the core's bolt is read with the same numbers as long as these hold
        bool _fireCore;
        float _fireCoreRange, _fireCoreDps;

        void RefreshFire()
        {
            var s = _state;
            var guards = s.Guards;
            if (_fireOf == null || _fireOf.Length != guards.Length) _fireOf = new int[guards.Length];
            bool same = _fireRest != null && _fireCore == s.Config.coreAttackEnabled && _fireCoreRange == s.Config.coreRange && _fireCoreDps == s.Config.coreDamage / s.Config.coreAttackIntervalS;
            for (int i = 0; same && i < guards.Length; i++)
                same = _fireOf[i] == (guards[i] != null && guards[i].alive ? guards[i].type + 1 : 0);
            if (same && _fireWave == s.WaveIndex) return;
            _fireWave = s.WaveIndex;
            for (int i = 0; i < guards.Length; i++) _fireOf[i] = guards[i] != null && guards[i].alive ? guards[i].type + 1 : 0;
            _fireCore = s.Config.coreAttackEnabled; _fireCoreRange = s.Config.coreRange; _fireCoreDps = s.Config.coreDamage / s.Config.coreAttackIntervalS;
            int lanes = Battlefield.Lanes.Length;
            if (_fireRest == null || _fireRest.Length != lanes) _fireRest = new float[lanes][];
            for (int l = 0; l < lanes; l++)
            {
                var lane = Battlefield.Lanes[l];
                int n = Mathf.CeilToInt(lane.totalLength / FireStep) + 1;
                if (_fireRest[l] == null || _fireRest[l].Length != n + 1) _fireRest[l] = new float[n + 1];
                var rest = _fireRest[l];
                rest[n] = 0f;
                for (int k = n - 1; k >= 0; k--)
                {
                    Vec2 p = lane.PointAt(k * FireStep);
                    float fire = 0f;
                    for (int g = 0; g < guards.Length; g++)
                    {
                        if (_fireOf[g] == 0) continue;
                        var gd = s.Config.guards[guards[g].type];
                        if (Vec2.Distance(p, Battlefield.Slots[g].pos) <= gd.range) fire += gd.damage / gd.attackIntervalS;
                    }
                    if (_fireCore && Vec2.Distance(p, Battlefield.CorePos) <= _fireCoreRange) fire += _fireCoreDps;
                    rest[k] = rest[k + 1] + fire * FireStep;
                }
            }
        }

        /// <summary>Fire met from arc position fromS on this lane to the core (damage a second x units of path).</summary>
        float FireRest(int lane, float fromS)
        {
            RefreshFire();
            var table = _fireRest[lane];
            float k = Mathf.Max(0f, fromS) / FireStep;
            int i = Mathf.Min((int)k, table.Length - 2);
            return table[i] + (table[i + 1] - table[i]) * (k - i);
        }

        /// <summary>
        /// Units that will reach this entry within the link's lifetime: on its lane, inside a walk of one duration,
        /// and walking (a unit fighting a guard does not cross anything until that guard is gone).
        /// </summary>
        int Approaching(int entry)
        {
            var node = Battlefield.Nodes[entry];
            var foes = _state.Enemies;
            int n = 0;
            for (int i = 0; i < foes.Count; i++)
            {
                var e = foes[i];
                if (!_state.CanTravel(e, entry) || e.lane != node.lane || e.charging || e.engagedSlot >= 0) continue;
                if (e.traveled >= node.s || e.traveled < node.s - _state.Config.enemies[e.type].speed * _state.Config.riftDurationS) continue;
                n++;
            }
            return n;
        }

        /// <summary>
        /// What the link would do to the units about to reach its entry, in life: the fire they would meet from the
        /// exit on, less the fire they would meet by staying, each divided by the unit's walking speed. Positive:
        /// the exit is a kill zone and the lane they are on is not. Negative: they would skip fire and step out
        /// into less of it. No unit approaching: 0.
        /// </summary>
        float LinkGain(int entry, int exit)
        {
            var a = Battlefield.Nodes[entry]; var b = Battlefield.Nodes[exit];
            var foes = _state.Enemies;
            float gain = 0f;
            for (int i = 0; i < foes.Count; i++)
            {
                var e = foes[i];
                if (!_state.CanTravel(e, entry) || e.lane != a.lane || e.charging || e.engagedSlot >= 0) continue;
                float speed = _state.Config.enemies[e.type].speed;
                if (e.traveled >= a.s || e.traveled < a.s - speed * _state.Config.riftDurationS) continue;
                if (Battlefield.IsExit(exit) && _state.Config.riftChartMode == RiftChartMode.Tactical)
                    gain += _state.Config.ambushHoldS * (FireRest(b.lane, b.s) - FireRest(b.lane, b.s + 1f));
                gain += (FireRest(b.lane, b.s) - FireRest(a.lane, a.s)) / Mathf.Max(0.05f, speed);
            }
            return gain;
        }

        // ---------------------------------------------------------------- the chart panel

        Memo _mRiftTitle, _mRiftFoot;
        readonly Memo[] _mRows = new Memo[9];
        int _rows;
        const float GainGood = 20f, GainBad = -20f;   // life, over the units approaching: above it a link reads "有利", below "不利"

        void DrawRiftStatus()
        {
            _riftRect = new Rect();
            if (_state.Result != RunResult.Running) return;
            var s = _state;
            Font f = _font;
            float k = HudSkin.S;
            bool wave = s.Phase == RunPhase.Wave;
            int links = s.LinkCount;
            if (links > _mRows.Length) links = _mRows.Length;
            _rows = links;

            // The rows end at 38 + (links - 1) * 27 + 24; under them what the next wave sends (22), then the
            // cooldown bar and a line of explanation. (The wave's enemies moved here from the top bar on
            // 2026-11-27, when the middle of that bar was given back to the main hall.)
            var r = new Rect(16f * k, HudTop + 12f * k, 344f * k, (95f + links * 27f) * k);
            HudSkin.Panel(r, HudSkin.Glass);

            // Title, and the energy as pips at the right of the same row. The fight with 断界将 has a chart of its own.
            bool bossChart = s.BossActive || s.BossPending;
            if (_mRiftTitle.Stale(wave ? 1 : 0, s.ChartWave, (s.Config.riftChartMode == RiftChartMode.Fixed ? 1 : 0) + (bossChart ? 2 : 0)))
                _mRiftTitle.Text = s.Config.riftChartMode == RiftChartMode.Fixed ? "可联结的裂隙" : bossChart ? "决战的裂隙" : wave ? "本潮的裂隙" : "下一潮的裂隙";
            HudSkin.Label(new Rect(r.x + 14f * k, r.y + 9f * k, 170f * k, 24f * k), _mRiftTitle.Text, f, 15f, HudSkin.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            int max = s.Config.riftEnergyMax;
            for (int i = 0; i < max; i++)
            {
                var p = new Rect(r.xMax - 14f * k - (max - i) * 19f * k, r.y + 15f * k, 14f * k, 10f * k);
                HudSkin.Shape(p, i < s.RiftEnergy ? HudSkin.Jade : HudSkin.Srgb(0f, 0f, 0f, 0.38f));
            }

            // One row a link (drawn again 2026-11-29): the entry's lane as a bar of its colour at the left, the two gates'
            // names in ivory with a gold arrow between and the exit's lane as a dot, and what the link would do at the
            // right, on a chip of its verdict's colour. The row that is picked is lifted and framed in gold; the one that
            // is open is washed with jade. Rows that are nothing right now sit back (a third of the glass).
            bool open = s.LinkActive, ready = !open && s.Time >= s.LinkReadyAt && s.RiftEnergy >= s.Config.riftCost;
            for (int i = 0; i < links; i++)
            {
                s.GetLink(i, out int entry, out int exit);
                if (entry < 0) break;
                bool active = open && s.ActiveEntry == entry && s.ActiveExit == exit;
                bool picked = !open && s.RiftEntryPreview == entry && s.RiftExitPreview == exit;
                var row = new Rect(r.x + 9f * k, r.y + (38f + i * 27f) * k, r.width - 18f * k, 24f * k);
                if (i < _rowRects.Length) _rowRects[i] = row;       // for the field: the link under the mouse is drawn bright (DrawLinkPreview)
                // What the link would do now.
                int secs = active ? Mathf.CeilToInt(Mathf.Max(0f, s.LinkActiveUntil - s.Time))
                                  : !open && wave && s.Time < s.LinkReadyAt ? Mathf.CeilToInt(s.LinkReadyAt - s.Time) : 0;
                int n = wave && !active ? Approaching(entry) : 0;
                int verdict = 0;
                if (n > 0) { float g = LinkGain(entry, exit); verdict = g > GainGood ? 1 : g < GainBad ? -1 : 0; }
                // 断界将's escorts are its shield: carried off its lane they are none, whatever the fire at the exit.
                if (wave && !active && EscortsApproaching(entry) > 0) verdict = 2;
                int state = !wave ? 0 : active ? 1 : open ? 2 : s.Time < s.LinkReadyAt ? 3 : s.RiftEnergy < s.LinkCost(entry) ? 4 : n > 0 ? 5 : 6;
                bool lively = active || picked || (state == 5 && verdict >= 1) || (state == 6 && wave);

                // The row's ground.
                Color ground = active ? new Color(HudSkin.Jade.r, HudSkin.Jade.g, HudSkin.Jade.b, 0.22f)
                                 : picked ? HudSkin.GlassLight
                                 : lively ? HudSkin.Srgb(0.05f, 0.14f, 0.16f, 0.55f) : HudSkin.Srgb(0.03f, 0.08f, 0.09f, 0.28f);
                HudSkin.Shape(row, ground);
                if (picked) HudDraw.Frame(row, HudSkin.Amber, 1.5f);
                // The entry's lane, a bar of its colour; the exit's, a dot.
                var entryNode = Battlefield.Nodes[entry]; var exitNode = Battlefield.Nodes[exit];
                HudSkin.Shape(new Rect(row.x + 4f * k, row.y + 5f * k, 4f * k, row.height - 10f * k), LaneColor(entryNode.lane));
                HudSkin.Shape(new Rect(row.x + 14f * k, row.y + 7f * k, 10f * k, 10f * k), LaneColor(exitNode.lane));
                Color nameInk = lively ? HudSkin.Ivory : HudSkin.InkDim;
                HudSkin.Label(new Rect(row.x + 30f * k, row.y + 1f * k, 196f * k, row.height - 2f * k), LinkAction(entry,exit) + " " + s.LinkCost(entry) + "   " + LinkTitle(entry,exit), f, 14f, nameInk, TextAnchor.MiddleLeft);

                if (_mRows[i].Stale(((long)state << 24) | ((long)(verdict + 1) << 16) | (long)(n << 8) | (uint)secs, picked ? 1 : 0))
                {
                    string made;
                    switch (state)
                    {
                        case 1: made = "开启中 " + secs + " 秒"; break;
                        case 2: made = "另一条开着"; break;
                        case 3: made = "冷却 " + secs + " 秒"; break;
                        case 4: made = "裂能不足"; break;
                        case 5: made = n + " 个接近  " + (verdict == 2 ? "破护盾" : verdict > 0 ? "有利" : verdict < 0 ? "不利" : "相当"); break;
                        case 6: made = picked ? "按 R 开启" : wave ? "无敌人接近" : ""; break;
                        default: made = "潮汐中可开启"; break;
                    }
                    _mRows[i].Text = made;
                }
                Color sc = state == 1 ? HudSkin.Jade : state == 3 || state == 4 ? HudSkin.Amber
                         : state == 5 ? (verdict >= 1 ? HudSkin.Good : verdict < 0 ? HudSkin.Danger : HudSkin.InkDim)
                         : state == 6 && picked ? HudSkin.Jade : HudSkin.InkMuted;
                // The chip is solid, in the colour of what it says, with ivory words on it: a red wash under red words
                // (the first drawing, Q175) could be read only by leaning in.
                bool chip = state == 1 || state == 5 || (state == 6 && picked);
                var tr = new Rect(row.xMax - 150f * k, row.y + 1f * k, 144f * k, row.height - 2f * k);
                if (chip && _mRows[i].Text.Length > 0)
                {
                    Vector2 tw = HudSkin.Size(_mRows[i].Text, f, 12.5f, FontStyle.Bold);
                    var cr = new Rect(tr.xMax - tw.x - 14f * k, row.y + 2.5f * k, tw.x + 14f * k, row.height - 5f * k);
                    HudSkin.Pill(cr, sc);
                    HudSkin.Label(cr, _mRows[i].Text, f, 12.5f, HudSkin.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
                }
                else HudSkin.Label(tr, _mRows[i].Text, f, 12.5f, sc, TextAnchor.MiddleRight);
                // Click a row to pick its link; click it again to open it.
                if (HudSkin.Click(row))
                {
                    if (picked) TryActivateRift();
                    else { Send(CommandType.SelectRiftEntry, entry); Send(CommandType.SelectRiftExit, exit); }
                }
            }

            // Under the links: what the next wave sends. In a preparation the panel is about the wave that is
            // coming ("下一潮的裂隙"), so the enemies of that wave belong under its links; during a wave the line is
            // about the wave after the one on. (BattleController.DrawNextWave: read from the rules' wave table.)
            DrawNextWave(new Rect(r.x + 14f * k, r.y + (39f + links * 27f) * k, r.width - 28f * k, 20f * k));

            // Under that: the cooldown as a bar that fills, and what to do. (The bar sat on the line of text
            // in the first build, Q103: it is now 6 pixels above it.)
            bool cool = wave && !open && s.Time < s.LinkReadyAt;
            var bar = new Rect(r.x + 14f * k, r.yMax - 33f * k, r.width - 28f * k, 4f * k);
            HudSkin.Shape(bar, HudSkin.Srgb(0f, 0f, 0f, 0.38f));
            float fill = open || !cool ? 1f : Mathf.Clamp01(1f - (s.LinkReadyAt - s.Time) / s.Config.riftCooldownS);
            HudSkin.Shape(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * fill), bar.height), open ? HudSkin.Jade : cool ? HudSkin.Amber : HudSkin.Good);
            int left = cool ? Mathf.CeilToInt(s.LinkReadyAt - s.Time) : 0;
            if (_mRiftFoot.Stale(wave ? 1 : 0, open ? 1 : 0, cool ? 1 : 0, open ? Mathf.CeilToInt(s.LinkActiveUntil - s.Time) : left))
                _mRiftFoot.Text = !wave ? "外门伏击定身 · 聚敌配震弩 · 内门回流每敌一次"
                                      : open ? "通道开启中 " + Mathf.CeilToInt(Mathf.Max(0f, s.LinkActiveUntil - s.Time)) + " 秒"
                                              : cool ? "冷却 " + left + " 秒    持续 " + s.Config.riftDurationS + " 秒"
                                                     : "点击预览，再点或按 R 开启 · 数字为裂能 · 冷却 " + s.Config.riftCooldownS + " 秒";
            // (InkMuted until 2026-11-27: the line could hardly be read on the panel's glass, Evidence/Q105_prep.)
            HudSkin.Label(new Rect(r.x + 14f * k, r.yMax - 23f * k, r.width - 28f * k, 18f * k), _mRiftFoot.Text, f, 12f, HudSkin.InkDim);
            _riftRect = r;
        }

        // ---------------------------------------------------------------- on the field

        // The colour of a link that is nothing in particular: pale jade-white. Until 2026-11-30 every link of the chart
        // was drawn in the colour of its entry's lane, so three dashed lines in red, yellow and green lay over the
        // field all through a wave, all saying the same thing. The lanes are named on the gates and in the panel;
        // what the lines should say is which link matters now.
        static readonly Color LinkInk = HudSkin.Srgb(0.80f, 0.90f, 0.86f);
        readonly Rect[] _rowRects = new Rect[9];       // last frame's rows of the chart panel (DrawRiftStatus)
        int _hoverRow = -1;                            // the row of the chart the mouse is on
        // What the link that is open (or was) has done: how many units it has let out, when the last one came, and
        // where (2026-11-30). Said under the exit's name for a moment after each arrival, and once more when the link
        // has closed with three or more to its name.
        int _linkCarried, _lastExit = -1;
        float _lastArriveAt = -10f;

        // The links the wave allows, drawn from entry to exit, in an order of what they are worth (2026-11-30):
        //   picked (both its gates chosen)      amber, thick
        //   one of its gates chosen             pale, a little less: these are the ways the chosen gate can still go
        //   the row the mouse is on in the panel jade, thick: the panel and the field point at the same link
        //   in a wave, units walking up to its entry, and the trade a good one   jade-green; a bad trade  amber, thin
        //   in a wave, nothing coming            almost nothing
        //   in a preparation                    all three alike, quiet: that is when the chart is studied
        //   while another link is open           the rest step back, so that the ribbon reads alone
        // One that is picked but not allowed (the exit belongs to another entry this wave) is red. While a link is
        // open the ribbon takes over (RiftLinkView); without it the line is jade.
        void DrawLinkPreview()
        {
            if (_state.Result != RunResult.Running) return;
            bool ribbon = _link != null && _link.CanDraw;
            var s = _state;
            _hoverRow = -1;
            Vector2 mouse = Event.current.mousePosition;
            for (int i = 0; i < _rows && i < _rowRects.Length; i++)
                if (_rowRects[i].width > 0f && _rowRects[i].Contains(mouse)) { _hoverRow = i; break; }
            if (!s.LinkActive || !ribbon)
            {
                bool wave = s.Phase == RunPhase.Wave, choosing = s.RiftEntryPreview >= 0 || s.RiftExitPreview >= 0;
                for (int i = 0; i < _rows; i++)
                {
                    s.GetLink(i, out int a, out int b);
                    if (a < 0) break;
                    if (_rows > 4 && _hoverRow != i && s.RiftEntryPreview != a) continue;
                    bool picked = !s.LinkActive && s.RiftEntryPreview == a && s.RiftExitPreview == b;
                    bool touched = !s.LinkActive && !picked && (s.RiftEntryPreview == a || s.RiftExitPreview == b);
                    bool over = !s.LinkActive && i == _hoverRow;
                    Color ink = LinkInk; float alpha = 0.34f, width = 3f; bool arrow = false;
                    if (picked) { ink = HudSkin.Amber; alpha = 0.95f; width = 5f; arrow = true; }
                    else if (touched) { alpha = 0.80f; width = 3.5f; }
                    else if (over) { ink = HudSkin.Jade; alpha = 0.95f; width = 4.5f; arrow = true; }
                    else if (s.LinkActive) { alpha = 0.10f; width = 2.5f; }
                    else if (choosing) { alpha = 0.14f; width = 2.5f; }
                    else if (wave)
                    {
                        // What the link would do now (the panel's row says the same in words: DrawRiftStatus).
                        int n = Approaching(a), verdict = 0;
                        if (n > 0) { float g = LinkGain(a, b); verdict = g > GainGood ? 1 : g < GainBad ? -1 : 0; }
                        if (EscortsApproaching(a) > 0) verdict = 2;
                        if (n == 0) { alpha = 0.12f; width = 2.5f; }
                        else if (verdict >= 1) { ink = HudSkin.Good; alpha = 0.90f; width = 4.5f; arrow = true; }
                        // A bad trade is not shouted at: amber is the colour of what is picked. It is only quieter.
                        else if (verdict < 0) { alpha = 0.38f; width = 2.5f; }
                        else alpha = 0.50f;
                    }
                    DrawLinkLine(a, b, new Color(ink.r, ink.g, ink.b, alpha), width, arrow);
                }
            }
            if (!s.LinkActive && s.RiftEntryPreview >= 0 && s.RiftExitPreview >= 0 && !s.IsLinkAllowed(s.RiftEntryPreview, s.RiftExitPreview))
                DrawLinkLine(s.RiftEntryPreview, s.RiftExitPreview, HudSkin.Srgb(1f, 0.40f, 0.35f, 0.95f), 5f, true);
            if (s.LinkActive && !ribbon) DrawLinkLine(s.ActiveEntry, s.ActiveExit, HudSkin.Srgb(0.45f, 0.95f, 0.90f, 0.9f), 5f, true);
        }

        // A dashed line from one gate's label towards the other's, with an arrowhead at the exit when `arrow` (the
        // links that matter), and with only the dashes otherwise (REF03's link preview, quieter).
        void DrawLinkLine(int from, int to, Color c, float width, bool arrow = true)
        {
            Vector3 sf = _cam.WorldToScreenPoint(NodeWorld(from)), st = _cam.WorldToScreenPoint(NodeWorld(to));
            if (sf.z < 0f || st.z < 0f) return;
            var a = new Vector2(sf.x, Screen.height - sf.y);
            var b = new Vector2(st.x, Screen.height - st.y);
            Vector2 d = (b - a).normalized;
            float len = Vector2.Distance(a, b);
            if (len < 60f) return;
            float k = HudSkin.S;
            for (float t = 24f * k; t < len - 38f * k; t += 26f * k)            // dashes, stopping short of the exit label
                HudDraw.ScreenLine(a + d * t, a + d * Mathf.Min(t + 14f * k, len - 38f * k), width, c);
            if (!arrow) return;
            Vector2 side = new Vector2(-d.y, d.x);
            Vector2 tip = a + d * (len - 14f * k);                             // arrowhead pointing at the exit
            HudDraw.ScreenLine(tip, tip - d * 14f * k + side * 9f * k, width, c);
            HudDraw.ScreenLine(tip, tip - d * 14f * k - side * 9f * k, width, c);
        }

        // Every gate's name, in the colour of its lane, and its role when it is picked or linked. Shown in the prep
        // too: the chart of the next wave is known then, and the names are how a player talks about it.
        void DrawRiftLabels()
        {
            if (_state.Result != RunResult.Running) return;
            float k = HudSkin.S;
            for (int n = 0; n < Battlefield.Nodes.Length; n++)
            {
                Vector3 anchor = NodeWorld(n);
                // 断界将 is taller than a gate's frame: while it stands in one, that gate's name is lifted clear of it
                // (it hung across the Boss's head and chest for its first seconds: Evidence/Q114_bossa/boss.png).
                var bossRig = BossRig;
                if (bossRig != null && !bossRig.Hidden && !bossRig.DeathStarted && bossRig.go != null)
                {
                    Vector3 away = bossRig.Position - GateFoot(n);
                    away.y = 0f;
                    if (away.magnitude < 5.5f * bossRig.scale) anchor += Vector3.up * 4.5f;
                }
                Vector3 sp = _cam.WorldToScreenPoint(anchor);
                if (sp.z < 0f) continue;
                bool entry = _state.RiftEntryPreview == n, exit = _state.RiftExitPreview == n;
                bool linked = _state.LinkActive && (_state.ActiveEntry == n || _state.ActiveExit == n);
                int role = entry ? 1 : exit ? 2 : linked ? (_state.ActiveEntry == n ? 3 : 4) : 0;
                if (_mTags[n].Stale(role))
                    _mTags[n].Text = role == 0 ? GateTitle(n)
                        : role == 1 ? "① 入口  " + GateTitle(n) : role == 2 ? "② 出口  " + GateTitle(n)
                        : role == 3 ? "通道入口  " + GateTitle(n) : "通道出口  " + GateTitle(n);
                string tag = _mTags[n].Text;
                bool hot = role != 0;
                // In a wave a gate that is nothing of the moment keeps a quiet name: a small pill at half strength,
                // no frame (2026-11-29). Six bright framed labels over the field, all day, were six things to read
                // before anything had happened. In the preparation they stay bright: that is when the chart is studied.
                bool quiet = !hot && _state.Phase == RunPhase.Wave;
                Color lane = LaneColor(Battlefield.Nodes[n].lane);
                Color state = linked ? HudSkin.Jade : HudSkin.Amber;
                // (2026-11-30) A quiet name is smaller still: at the battle camera one of these pills was wider than two
                // enemies side by side (Evidence/Q184_ui_game/w2), and the enemies are what the wave is about.
                float px = quiet ? 12f : 13.5f;
                Vector2 size = HudSkin.Size(tag, _font, px);
                var r = new Rect(sp.x - (size.x + (quiet ? 12f : 20f) * k) * 0.5f, Screen.height - sp.y - (quiet ? 10f : 12f) * k, size.x + (quiet ? 12f : 20f) * k, (quiet ? 20f : 24f) * k);
                // A seal whose rim is the colour that matters now (the lane's; amber and jade for the gates of the link
                // being made). Not the panel's frame: its corner hooks are 26 pixels as drawn, and covered a label
                // this small (Evidence/Q173_ui_idle, the names over the gates).
                if (quiet) HudSkin.Shape(r, HudSkin.Srgb(0.05f, 0.13f, 0.15f, 0.52f));
                else HudSkin.Token(r, HudSkin.GlassDeep, hot ? state : new Color(lane.r, lane.g, lane.b, 0.95f));
                HudSkin.Label(new Rect(r.x, r.y + 1f * k, r.width, r.height - 2f * k), tag, _font, px, hot ? state : quiet ? HudSkin.InkDim : HudSkin.Ivory, TextAnchor.MiddleCenter);
            }
            // Under the exit's name, for a moment after each arrival: how many units the link has let out there.
            if (_linkCarried > 0 && Time.time - _lastArriveAt < 2.2f && _lastExit >= 0 && _lastExit < Battlefield.Nodes.Length)
            {
                Vector3 cs = _cam.WorldToScreenPoint(NodeWorld(_lastExit));
                if (cs.z > 0f)
                {
                    string text = "已送走 " + _linkCarried;
                    Vector2 ts = HudSkin.Size(text, _font, 12.5f, FontStyle.Bold);
                    var cr = new Rect(cs.x - ts.x * 0.5f - 10f * k, Screen.height - cs.y + 13f * k, ts.x + 20f * k, 21f * k);
                    HudSkin.Pill(cr, HudSkin.Good);
                    HudSkin.Label(cr, text, _font, 12.5f, HudSkin.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
                }
            }
            _small.normal.textColor = new Color(0.92f, 0.96f, 0.93f);
        }

        // ---------------------------------------------------------------- the scripted player's rift policy

        // -bsAutoRift smart: the link with the largest gain for the units approaching (LinkGain), opened only when
        // that gain is positive: the simulator's "sensible" policy. best: the entry most units are walking up to.
        // Without the argument the script opens the first link the wave allows whenever the rules let it, as it
        // always opened L1 > M2.
        string _autoRift = "";

        int PickAutoLink()
        {
            if (_autoRift != "smart" && _autoRift != "best") return 0;
            int pick = -1, bestCount = 0;
            float bestGain = 0.0001f;
            for (int i = 0; i < _state.LinkCount; i++)
            {
                _state.GetLink(i, out int a, out int b);
                if (a < 0 || _state.LinkCost(a) > _state.RiftEnergy) continue;
                int n = Approaching(a);
                if (n < 1) continue;
                if (_autoRift == "best") { if (n > bestCount) { bestCount = n; pick = i; } }
                else { float g = LinkGain(a, b); if (g > bestGain) { bestGain = g; pick = i; } }
            }
            return pick;
        }

        /// <summary>
        /// A unit on this entry's lane that is walking (not fighting a guard) and is within 0.15 to 0.55 units of the
        /// entry, so that it crosses in under half a second: the moment to open a link for the camera.
        /// </summary>
        bool UnitNearsEntry(int node)
        {
            var gate = Battlefield.Nodes[node];
            foreach (var e in _state.Enemies)
                if (e.lane == gate.lane && !e.charging && e.traveled >= gate.s - 0.55f && e.traveled <= gate.s - 0.15f) return true;
            return false;
        }

        /// <summary>
        /// The link whose entry 断界将's escorts are walking up to (they keep its pace behind it on its lane), so that
        /// it can be opened before they pass: on another lane they are no shield of its. The first fight in the real
        /// Player (Evidence/Q113_bossb) kept the shield for twelve seconds because the gain alone never asked for the
        /// link: the lane the escorts were on was the better kill zone. -1 when there is none. The simulator's
        /// "sensible" policy does the same (Tools\sim\Strategies.cs, EscortsAtTheGate).
        /// </summary>
        /// <summary>
        /// How many of 断界将's escorts are walking up to this entry: on its lane, behind it, near enough to pass
        /// while a link is open.
        /// </summary>
        int EscortsApproaching(int entry)
        {
            var gate = Battlefield.Nodes[entry];
            var boss = _state.BossUnit;
            if (!Battlefield.IsEntry(entry) || boss == null || boss.lane != gate.lane) return 0;
            float reach = _state.Config.enemies[boss.type].speed * _state.Config.riftDurationS * 0.9f;
            int n = 0;
            for (int i = 0; i < _state.Enemies.Count; i++)
            {
                var e = _state.Enemies[i];
                if (!e.alive || !e.escort || e.lane != gate.lane || e.traveled >= gate.s || e.traveled < gate.s - reach) continue;
                n++;
            }
            return n;
        }

        int LinkForEscorts()
        {
            if (!_state.BossActive) return -1;
            for (int i = 0; i < _state.LinkCount; i++)
            {
                _state.GetLink(i, out int a, out int b);
                if (a >= 0 && EscortsApproaching(a) > 0) return i;
            }
            return -1;
        }

        // The links of a wave were rolled (GameState.RollChart: at the start of a run, and at every prep for the wave
        // to come). The panel and the lines on the field read the chart from the rules, so they change by themselves;
        // after the first wave the player is told that the next chart is not the last one.
        void OnRiftChart(string payload)
        {
            if (_state.Phase == RunPhase.Prep && _state.WaveIndex >= 1) Toast("下一潮的裂隙已重排：先按它布好火力");
        }
    }
}
