// Upgrade choice panel: REF05's "强化选择" screen, between waves (2026-11-26 as a prototype; wired to the rules on
// 2026-11-27; drawn again in the interface's skin on 2026-11-29, the Polish Phase). After each cleared wave the rules
// roll three upgrades the player does not hold (GameState.UpgradeOffers, rolled from the run's seed and the wave,
// filtered by the guards on the field); this panel shows them as cards, and a confirmed pick is the command
// ChooseUpgrade, which the rules settle and log. The player may take one or none and begin the next wave either way.
// Names and texts of the cards are the GDD's (UpgradeCatalog); what a card does is in the rules, not here. It never
// writes GameState itself.
//
// The cards are of the skin (HudTheme, HudSkin): ink-teal silk in a bronze frame, a seal (medallion) in the colour of
// the card's direction holding what the card is about (the tower's own picture, the rift gate's, the core's), the
// direction as a chip, the name in ivory, and the words with their numbers in gold. They rise in when the panel
// opens (not in a run with a shot folder, and not with "reduce motion" on: a card caught by a screenshot gate on its
// first frame must be there), lift under the mouse, and the one selected stands in a gold frame with a halo.
// The rules are told at once when a card is confirmed; what the player is shown afterwards (the banner of the card
// taken) is the controller's, so that nothing of this panel holds the rules up.
using System.Collections.Generic;
using System.Text;
using BeyondSight.Core.Rules;
using UnityEngine;
using RuleEvent = BeyondSight.Core.Rules.EventType;      // (EventType alone is also UnityEngine's)

namespace BeyondSight.Battle
{
    public sealed class UpgradePanel
    {
        public bool Enabled;                          // RulesConfig.upgradesEnabled (BattleController reads it)
        public bool IsOpen => _offers != null;
        /// <summary>The cards on offer while the panel is open (the spatial interface draws its own of them).</summary>
        public IReadOnlyList<UpgradeCard> Offers => _offers;
        public int OpenedAfterWave { get; private set; }
        /// <summary>How a confirmed pick reaches the rules: the controller's Send(CommandType.ChooseUpgrade, id). True when taken.</summary>
        public System.Func<int, bool> Choose;
        /// <summary>Called when the rules have taken a card (the controller plays a sound on it and shows the card taken).</summary>
        public System.Action Taken;
        /// <summary>The card the rules took last, and when (unscaled time): for the banner the controller shows after this panel has gone.</summary>
        public UpgradeCard LastTaken { get; private set; }
        public float LastTakenAt { get; private set; }

        List<UpgradeCard> _offers;
        string[] _words;                              // each offered card's words, with their numbers marked (made when the panel opens)
        int _selected;
        float _openedAt;                              // unscaled time the panel opened: the cards rise from it

        // A text with what it was last made from (the controller's Memo is its own; this is the panel's).
        struct Line
        {
            long _a, _b, _c;
            string _text;
            public bool Stale(long a, long b = 0, long c = 0)
            {
                if (_text != null && a == _a && b == _b && c == _c) return false;
                _a = a; _b = b; _c = c;
                return true;
            }
            public string Text { get { return _text; } set { _text = value; } }
        }
        Line _wave, _cry, _held;

        // What the wave that has just ended brought and cost (2026-11-30), counted from the rules' event log when the
        // panel opens: the result of the plan, on the screen that rewards it. Until Q193 the line under the title said
        // only "第 N 潮结束 · 带走一项，或者不带", and whether the plan had worked was said nowhere before the end of the run.
        public struct Tally
        {
            public int Kills, Sent, CoreLost, GuardsLost;
        }
        Tally _tally;

        // From the rules' log, in its order: the wave's start and its clearing are the wave-th of their kind (a wave
        // may be begun while a choice is still open, so the panel's own clock is not asked). Between the two: the
        // kills, the units a rift carried off, the life the core lost (the balance in each CoreHit's payload; the core
        // is never healed by the rules) and the guards destroyed. Nothing here is estimated, and nothing is written.
        public static Tally TallyOfWave(GameState s, int wave)
        {
            var t = new Tally();
            var ev = s.Log.Events;
            int started = 0, core = s.Config.coreHp, coreBefore = s.Config.coreHp;
            bool inside = false;
            for (int i = 0; i < ev.Count; i++)
            {
                var e = ev[i];
                switch (e.type)
                {
                    case RuleEvent.WaveStarted:
                        started++;
                        if (started == wave) { inside = true; coreBefore = core; }
                        break;
                    case RuleEvent.WaveCleared:
                        if (inside) { inside = false; t.CoreLost = coreBefore - core; }
                        break;
                    case RuleEvent.EnemyKilled: if (inside) t.Kills++; break;
                    case RuleEvent.RiftRedirected: if (inside) t.Sent++; break;
                    case RuleEvent.GuardDestroyed: if (inside) t.GuardsLost++; break;
                    case RuleEvent.CoreHit:
                        {
                            int left = ReadInt(e.payload, "core=");
                            if (left >= 0) core = left;
                            break;
                        }
                }
            }
            if (inside) t.CoreLost = coreBefore - core;      // the clearing is not in the log yet (it always is, today)
            if (t.CoreLost < 0) t.CoreLost = 0;
            return t;
        }

        // The whole number that follows `key` in a rule's payload, or -1.
        static int ReadInt(string p, string key)
        {
            if (string.IsNullOrEmpty(p)) return -1;
            int at = p.IndexOf(key, System.StringComparison.Ordinal);
            if (at < 0) return -1;
            int v = 0, n = 0;
            for (int i = at + key.Length; i < p.Length && char.IsDigit(p[i]); i++) { v = v * 10 + (p[i] - '0'); n++; }
            return n > 0 ? v : -1;
        }

        static readonly KeyCode[] Digits = { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3 };

        public void Reset()
        {
            _offers = null;
        }

        // Opens on the prep that follows a cleared wave (BattleController calls it on WaveCleared): the cards are
        // the offers the rules hold for this prep, in their order.
        public void Open(GameState s)
        {
            OpenedAfterWave = s.WaveIndex;
            _tally = TallyOfWave(s, OpenedAfterWave);
            _offers = new List<UpgradeCard>();
            // -bsUpgOffers "1,2,3;4,5,6;…" (evidence only, Q155): the cards to show after wave 1, after wave 2, … whatever
            // the rules rolled, so that every card's picture can be looked at in a run or two. The rules are not told:
            // the scripted player takes nothing from a panel shown this way (Forced, BattleController.AutoStep).
            Forced = false;
            string forced = BeyondSight.Boot.ShotRunner.Arg("-bsUpgOffers");
            if (!string.IsNullOrEmpty(forced))
            {
                string[] groups = forced.Split(';');
                string group = groups[Mathf.Clamp(s.WaveIndex, 1, groups.Length) - 1];
                foreach (string part in group.Split(','))
                {
                    if (!int.TryParse(part.Trim(), out int wanted)) continue;
                    foreach (UpgradeCard c in UpgradeCatalog.All) if (c.id == wanted) { _offers.Add(c); break; }
                }
                if (_offers.Count > 0) Forced = true;
            }
            if (!Forced)
                foreach (int id in s.UpgradeOffers)
                {
                    if (id <= 0) continue;
                    foreach (UpgradeCard c in UpgradeCatalog.All) if (c.id == id) { _offers.Add(c); break; }
                }
            _selected = _offers.Count > 0 ? 0 : -1;
            _words = new string[_offers.Count];
            for (int i = 0; i < _offers.Count; i++) _words[i] = Emphasis(Body(_offers[i], s));
            _openedAt = Time.unscaledTime;
            Debug.Log("[UPGRADE] the choice after wave " + s.WaveIndex + " is open: " + Names(_offers) + (Forced ? " (shown by -bsUpgOffers; the rules did not roll these)" : ""));
            if (_offers.Count == 0) _offers = null;    // nothing the player may take: no panel
        }

        /// <summary>True while the open panel shows the cards of -bsUpgOffers, which the rules did not roll.</summary>
        public bool Forced { get; private set; }

        // ---------------------------------------------------------------- the cards' words

        // The card's words: a copy of the skin's style of the body size (the skin's own style must not be changed),
        // made again when the window's height changes the scale.
        GUIStyle _body, _small;
        int _bodySize, _smallSize;

        GUIStyle Body(Font font, Color ink)
        {
            int size = HudSkin.SizeOf(13.5f);
            if (_body == null || _bodySize != size || _body.font != font)
            {
                _body = new GUIStyle(HudSkin.Text(font, 13.5f, ink, TextAnchor.UpperLeft)) { wordWrap = true, richText = true, clipping = TextClipping.Clip };
                _bodySize = size;
            }
            _body.font = font; _body.fontSize = size; _body.normal.textColor = ink;
            return _body;
        }

        // The same words a size smaller, for a card whose words do not fit the card at the body size.
        GUIStyle Small(Font font, Color ink)
        {
            int size = HudSkin.SizeOf(12f);
            if (_small == null || _smallSize != size || _small.font != font)
            {
                _small = new GUIStyle(HudSkin.Text(font, 12f, ink, TextAnchor.UpperLeft)) { wordWrap = true, richText = true, clipping = TextClipping.Clip };
                _smallSize = size;
            }
            _small.font = font; _small.fontSize = size; _small.normal.textColor = ink;
            return _small;
        }

        static readonly GUIContent Words = new GUIContent();

        static string Body(UpgradeCard c, GameState s) => c.live != null ? c.live(s) : c.text;

        // The style the words `text` are drawn in: the body size when they fit `area`, the smaller size when they do not.
        GUIStyle StyleFor(string text, Font font, Color ink, Vector2 area)
        {
            Words.text = text;
            GUIStyle body = Body(font, ink);
            if (body.CalcHeight(Words, area.x) <= area.y) return body;
            return Small(font, ink);
        }

        // The numbers of a card's words in gold. The catalog's cards 1-12 say so in their own text; the cards 13-26
        // are written at run time from the rules' numbers and are marked here. Inside a tag, or already coloured, a
        // number is left alone. Bold (what two of the run-time texts used) becomes the same gold, so that a card
        // has one way of pointing at what matters.
        internal static string Emphasis(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var sb = new StringBuilder(text.Length + 48);
            int depth = 0;                                  // colour tags the text is inside
            for (int i = 0; i < text.Length; )
            {
                char c = text[i];
                if (c == '<')
                {
                    int end = text.IndexOf('>', i);
                    if (end < 0) { sb.Append(text, i, text.Length - i); break; }
                    string tag = text.Substring(i, end - i + 1);
                    if (tag.StartsWith("<color", System.StringComparison.Ordinal)) depth++;
                    else if (tag == "</color>") depth--;
                    else if (tag == "<b>") tag = "<color=#f2c860>";
                    else if (tag == "</b>") tag = "</color>";
                    sb.Append(tag);
                    i = end + 1;
                }
                else if (depth == 0 && c >= '0' && c <= '9')
                {
                    int j = i;
                    while (j < text.Length && ((text[j] >= '0' && text[j] <= '9') || text[j] == '.')) j++;
                    if (j < text.Length && text[j] == '%') j++;
                    sb.Append("<color=#f2c860>").Append(text, i, j - i).Append("</color>");
                    i = j;
                }
                else { sb.Append(c); i++; }
            }
            // "260 → 390" is one figure and is not broken over two lines (Q174: the arrow was left at the end of a line).
            return sb.ToString().Replace(" → ", "→");
        }

        // Drawn on the two frames on which the result and the pause panel are drawn off the screen
        // (BattleController.OnGUI shifts the whole interface thousands of pixels away): every card's words in both
        // styles the panel can draw them with, so that no glyph of a card is made and no picture is loaded on the
        // frame the panel opens with. The coordinates are the caller's shifted ones.
        public void Warm(Font font, GameState s)
        {
            float k = HudSkin.S;
            // The medallions' pictures are loaded here too, so that the panel does not load them on the frame it opens with.
            foreach (string key in AllTowers) HudSkin.UpgradePicture(key);
            HudSkin.UpgradePicture("gate");
            HudSkin.UpgradePicture("core");
            var area = new Vector2(244f * k, 128f * k);
            for (int i = 0; i < UpgradeCatalog.All.Length; i++)
            {
                UpgradeCard c = UpgradeCatalog.All[i];
                var row = new Rect(300f * k + (i % 4) * 300f * k, 150f * k + (i / 4) * 150f * k, 250f * k, 150f * k);
                Words.text = Emphasis(Body(c, s));
                GUI.Label(new Rect(row.x + 18f * k, row.y + 18f * k, area.x, area.y), Words, Body(font, HudSkin.InkDim));
                GUI.Label(new Rect(row.x + 18f * k, row.y + 18f * k, area.x, area.y), Words, Small(font, HudSkin.InkDim));   // the other size too
            }
            DrawCard(new Rect(0f, 2000f * k, 280f * k, 340f * k), UpgradeCatalog.All[0], Emphasis(Body(UpgradeCatalog.All[0], s)), 0, false, 1f, font, s, true);
            DrawCard(new Rect(300f * k, 2000f * k, 280f * k, 340f * k), UpgradeCatalog.All[8], Emphasis(Body(UpgradeCatalog.All[8], s)), 1, true, 1f, font, s, true);
            HudSkin.Label(new Rect(0f, 2600f * k, 400f * k, 24f * k), "第 4 / 4 潮        晶石 398", font, 13f, HudSkin.Ivory);
            HudSkin.Label(new Rect(0f, 2640f * k, 600f * k, 48f * k), "强化选择", font, 30f, HudSkin.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            // The line of the wave's result, in both of its shapes (every glyph made here, none on the frame it opens with).
            DrawTally(new Rect(0f, 2690f * k, 968f * k, 26f * k), font, 3, new Tally { Kills = 41, Sent = 9, CoreLost = 4, GuardsLost = 1 });
            DrawTally(new Rect(0f, 2730f * k, 968f * k, 26f * k), font, 2, new Tally { Kills = 38, Sent = 12, CoreLost = 0, GuardsLost = 0 });
            HudSkin.Label(new Rect(0f, 3100f * k, 900f * k, 18f * k), "点击卡片或按 1 – 3 选择，回车确认；不选也可以开始下一潮。", font, 12f, HudSkin.InkMuted, TextAnchor.MiddleCenter);
            GUI.enabled = false;
            HudSkin.Button(new Rect(0f, 3150f * k, 220f * k, 44f * k), "暂不强化", font, 15f, false, false, "Esc");
            HudSkin.Button(new Rect(240f * k, 3150f * k, 220f * k, 44f * k), "确认强化", font, 15f, true, false, "Enter");
            GUI.enabled = true;
            DrawHeld(new Rect(0f, 3300f * k, 968f * k, 26f * k), s, font, true);
        }

        public void HandleKeys()
        {
            if (!IsOpen) return;
            for (int i = 0; i < Digits.Length && i < _offers.Count; i++)
                if (BattleInput.GetKeyDown(Digits[i])) _selected = i;
            if (BattleInput.GetKeyDown(KeyCode.Return) || BattleInput.GetKeyDown(KeyCode.KeypadEnter)) Confirm();
            if (BattleInput.GetKeyDown(KeyCode.Escape)) Skip();
        }

        // The scripted player takes the middle card, the one REF05 highlights.
        public void AutoPick()
        {
            _selected = Mathf.Min(1, _offers.Count - 1);
            Confirm();
        }

        /// <summary>Takes the card at an index the way a click on it does (the spatial interface). True when it was taken.</summary>
        public bool Take(int index)
        {
            if (!IsOpen || index < 0 || index >= _offers.Count) return false;
            _selected = index;
            Confirm();
            return !IsOpen;
        }

        void Confirm()
        {
            if (!IsOpen || _selected < 0 || _selected >= _offers.Count) return;
            UpgradeCard c = _offers[_selected];
            if (Choose != null && !Choose(c.id)) return;     // the rules refused: the panel stays, their reason is toasted
            Debug.Log("[UPGRADE] taken after wave " + OpenedAfterWave + ": U" + c.id.ToString("00") + " " + c.name);
            LastTaken = c; LastTakenAt = Time.unscaledTime;
            if (Taken != null) Taken();
            _offers = null;
        }

        void Skip()
        {
            if (!IsOpen) return;
            Debug.Log("[UPGRADE] nothing taken after wave " + OpenedAfterWave);
            _offers = null;
        }

        /// <summary>Closes the open panel without a card: for one shown by -bsUpgOffers, which the rules did not roll.</summary>
        public void TakeNothing() => Skip();

        // ---------------------------------------------------------------- the panel

        // The cards come in over this many seconds, one after another (the stagger between them is a third of it).
        const float EnterS = 0.45f;

        public void Draw(Font font, GameState s)
        {
            if (!IsOpen) return;
            float k = HudSkin.S;
            // A run with a shot folder catches this panel on its first frame: the cards are in place at once there,
            // and with "reduce motion" on.
            bool still = BeyondSight.Boot.ShotRunner.Requested || (BeyondSight.Boot.DisplaySetup.Data != null && BeyondSight.Boot.DisplaySetup.Data.reduceMotion);
            float since = still || _openedAt <= 0f ? EnterS + 1f : Time.unscaledTime - _openedAt;
            float enter = still ? 1f : Ease(since / 0.30f);

            // REF05: the battlefield stays visible but dimmed behind the panel.
            HudDraw.Fill(new Rect(0f, 0f, Screen.width, Screen.height), HudSkin.Srgb(0.02f, 0.05f, 0.06f, 0.62f * enter));

            float pw = 968f * k, ph = 572f * k;
            var panel = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);
            if (!still) panel.y += (1f - enter) * 14f * k;
            HudSkin.Panel(panel, HudSkin.Glass);

            // The header, as REF05 has it: the title over the cards, the wave and the crystals at its right.
            HudSkin.Label(new Rect(panel.x, panel.y + 18f * k, panel.width, 46f * k), "强化选择", font, 30f, HudSkin.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            // Two small diamonds either side of the title, as on the reference's headings.
            Vector2 tw = HudSkin.Size("强化选择", font, 30f, FontStyle.Bold);
            float cx = panel.center.x, dy = panel.y + 41f * k;
            HudSkin.Draw(HudSkin.Icon.Diamond, new Rect(cx - tw.x * 0.5f - 34f * k, dy - 4f * k, 8f * k, 8f * k), HudSkin.Gold);
            HudSkin.Draw(HudSkin.Icon.Diamond, new Rect(cx + tw.x * 0.5f + 26f * k, dy - 4f * k, 8f * k, 8f * k), HudSkin.Gold);
            // (Until Q193 a line of one ink stood here: "第 N 潮结束 · 带走一项，或者不带". What to do is on the buttons.)
            DrawTally(new Rect(panel.x, panel.y + 64f * k, panel.width, 28f * k), font, OpenedAfterWave, _tally);

            // Top right: the wave and the crystals as two seals.
            var waveR = new Rect(panel.xMax - 250f * k, panel.y + 18f * k, 104f * k, 30f * k);
            var cryR = new Rect(panel.xMax - 136f * k, panel.y + 18f * k, 108f * k, 30f * k);
            if (_wave.Stale(s.WaveIndex, s.Config.waves.Length)) _wave.Text = "第 " + s.WaveIndex + " / " + s.Config.waves.Length + " 潮";
            HudSkin.Token(waveR, HudSkin.GlassDeep, HudSkin.Bronze);
            HudSkin.Label(new Rect(waveR.x + 10f * k, waveR.y, waveR.width - 20f * k, waveR.height), _wave.Text, font, 13f, HudSkin.Ivory, TextAnchor.MiddleCenter);
            if (_cry.Stale(s.Crystals)) _cry.Text = s.Crystals.ToString();
            HudSkin.Token(cryR, HudSkin.GlassDeep, HudSkin.Bronze);
            HudSkin.Draw(HudSkin.Icon.Crystal, new Rect(cryR.x + 9f * k, cryR.y + 7f * k, 16f * k, 16f * k), HudSkin.Jade);
            HudSkin.Label(new Rect(cryR.x + 30f * k, cryR.y, cryR.width - 38f * k, cryR.height), _cry.Text, font, 15f, HudSkin.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);

            // Top left: how many of the run's upgrades are held.
            int held = 0;
            for (int id = 1; id < GameState.UpgradeNames.Length; id++) if (s.HasUpgrade(id)) held++;
            if (_held.Stale(held)) _held.Text = held == 0 ? "尚未获得强化" : "已获得 " + held + " 项强化";
            HudSkin.Label(new Rect(panel.x + 28f * k, panel.y + 18f * k, 220f * k, 30f * k), _held.Text, font, 13f, HudSkin.InkDim);

            // The cards.
            float cw = 280f * k, ch = 340f * k, gap = 28f * k;
            float x0 = panel.x + (panel.width - (cw * 3f + gap * 2f)) * 0.5f, y0 = panel.y + 104f * k;
            for (int i = 0; i < _offers.Count; i++)
            {
                UpgradeCard c = _offers[i];
                var card = new Rect(x0 + i * (cw + gap), y0, cw, ch);
                float at = still ? 1f : Ease((since - EnterS * 0.33f * i) / EnterS);
                DrawCard(card, c, _words[i], i, i == _selected, at, font, s, false);
            }

            // The seals of what the run already holds, under the cards.
            DrawHeld(new Rect(panel.x + 36f * k, panel.y + 456f * k, panel.width - 72f * k, 26f * k), s, font, false);

            // The two ways on.
            float bw = 220f * k;
            var skip = new Rect(panel.center.x - bw - 10f * k, panel.yMax - 80f * k, bw, 44f * k);
            var button = new Rect(panel.center.x + 10f * k, panel.yMax - 80f * k, bw, 44f * k);
            if (HudSkin.Button(skip, "暂不强化", font, 15f, false, true, "Esc")) Skip();
            if (HudSkin.Button(button, "确认强化", font, 15f, true, _selected >= 0, "Enter")) Confirm();
            HudSkin.Label(new Rect(panel.x + 16f * k, panel.yMax - 30f * k, panel.width - 32f * k, 18f * k),
                "点击卡片或按 1 – 3 选择，回车确认；不选也可以开始下一潮。", font, 12f, HudSkin.InkMuted, TextAnchor.MiddleCenter);
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return 1f - (1f - t) * (1f - t) * (1f - t); }

        // The line under the title (2026-11-30): how the wave went, each part in the colour of the skin that means it -
        // "第 2 潮 · 守住   击杀 41   裂隙送走 9   界核 −4   守卫损毁 1". A wave in which nothing was lost reads "毫发未损"
        // in jade, and the core's part "界核无损"; the guards' part is left out when no guard was lost. All of it is
        // TallyOfWave's, from the rules' log. `wave` is 0 only for the invisible first drawing, which passes a sample.
        void DrawTally(Rect r, Font font, int wave, Tally t)
        {
            bool clean = t.CoreLost == 0 && t.GuardsLost == 0;
            var texts = new List<string>();
            var inks = new List<Color>();
            texts.Add("第 " + wave + " 潮 · " + (clean ? "毫发未损" : "守住")); inks.Add(clean ? HudSkin.Jade : HudSkin.Gold);
            texts.Add("击杀 " + t.Kills); inks.Add(HudSkin.Ivory);
            texts.Add("裂隙送走 " + t.Sent); inks.Add(HudSkin.Jade);
            texts.Add(t.CoreLost > 0 ? "界核 −" + t.CoreLost : "界核无损"); inks.Add(t.CoreLost > 0 ? HudSkin.Danger : HudSkin.Ivory);
            if (t.GuardsLost > 0) { texts.Add("守卫损毁 " + t.GuardsLost); inks.Add(HudSkin.Danger); }
            const string gap = "      ";
            float gapW = HudSkin.Size(gap, font, 13.5f).x, total = gapW * (texts.Count - 1);
            for (int i = 0; i < texts.Count; i++) total += HudSkin.Size(texts[i], font, 13.5f).x;
            float x = r.center.x - total * 0.5f;
            for (int i = 0; i < texts.Count; i++)
            {
                float w = HudSkin.Size(texts[i], font, 13.5f).x;
                HudSkin.Label(new Rect(x, r.y, w + 2f, r.height), texts[i], font, 13.5f, inks[i], TextAnchor.MiddleLeft);
                x += w + gapW;
            }
        }

        // One card. `at` is how far it has come in (0 to 1: it rises 22 pixels and fades in); `warm`: drawn off the
        // screen on the opening frame, and cannot be pressed.
        void DrawCard(Rect card, UpgradeCard c, string words, int i, bool sel, float at, Font font, GameState s, bool warm)
        {
            float k = HudSkin.S;
            card.y += (1f - at) * 22f * k;
            float hov = warm ? 0f : HudWidgets.Hover("upgrade" + i, card, at > 0.9f);
            if (hov > 0f) card.y -= 3f * hov * k;
            // Everything of the card is drawn at `at`: the skin's shapes, pictures and labels take it from HudSkin.Fade.
            float fadeWas = HudSkin.Fade;
            HudSkin.Fade = fadeWas * at;

            // The selected card stands in a halo of gold, breathing slowly (still with "reduce motion").
            if (sel)
            {
                bool still = BeyondSight.Boot.DisplaySetup.Data != null && BeyondSight.Boot.DisplaySetup.Data.reduceMotion;
                float breathe = still ? 0.5f : 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.6f);
                HudTheme.Stretch(HudTheme.Glow, new Rect(card.x - 18f * k, card.y - 18f * k, card.width + 36f * k, card.height + 36f * k),
                    new Color(HudSkin.Gold.r, HudSkin.Gold.g, HudSkin.Gold.b, 0.20f + 0.10f * breathe));
            }
            string school = GameState.UpgradeFamily(c.id);
            Color schoolColor = SchoolColor(school);
            Color glass = sel ? HudSkin.GlassLight : hov > 0f ? Color.Lerp(HudSkin.Glass, HudSkin.GlassLight, hov * 0.6f) : HudSkin.Glass;
            HudSkin.Panel(card, glass, sel ? (Color?)HudSkin.Gold : null);

            // The key that chooses the card, a seal at the top left; and when it is chosen, the tick at the top right.
            var key = new Rect(card.x + 12f * k, card.y + 12f * k, 24f * k, 24f * k);
            HudSkin.Token(key, HudSkin.GlassDeep, sel ? HudSkin.Gold : HudSkin.Bronze);
            HudSkin.Label(key, (i + 1).ToString(), font, 13f, HudSkin.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            if (sel)
            {
                var tick = new Rect(card.xMax - 36f * k, card.y + 12f * k, 24f * k, 24f * k);
                HudSkin.Token(tick, HudSkin.JadeFillHot, HudSkin.Gold);
                HudSkin.Draw(HudSkin.Icon.Check, new Rect(tick.x + 5f * k, tick.y + 5f * k, tick.width - 10f * k, tick.height - 10f * k), HudSkin.Ivory);
            }

            // The medallion: a seal in the colour of the card's direction. In it, the thing the card is about, drawn
            // from its own model (2026-11-28): the tower for a tower's cards, the rift gate for the rift's, the core
            // machine for the core's, two or three small ones for a card that joins them. Until then the medallion
            // held the direction's first character, and a card had nothing that showed what it was for. The "U" number
            // is how the log names a card, not the player. -bsUpgPics0: the character again.
            var m = new Rect(card.x + (card.width - 100f * k) * 0.5f, card.y + 20f * k, 100f * k, 100f * k);
            HudSkin.Token(m, Color.Lerp(HudSkin.GlassDeep, schoolColor, 0.20f), schoolColor);
            var centre = new Vector2(m.center.x, m.center.y);
            Matrix4x4 saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, centre);
            var diamond = new Rect(centre.x - 28f * k, centre.y - 28f * k, 56f * k, 56f * k);
            HudDraw.Fill(diamond, new Color(schoolColor.r, schoolColor.g, schoolColor.b, 0.14f));
            HudDraw.Frame(diamond, new Color(schoolColor.r, schoolColor.g, schoolColor.b, 0.55f), 2f * k);
            GUI.matrix = saved;
            if (BeyondSight.Boot.ShotRunner.Has("-bsUpgPics0") || !MedallionPictures(m, PicturesOf(c.id), k))
                HudSkin.Label(m, school.Substring(0, 1), font, 28f, schoolColor, TextAnchor.MiddleCenter, FontStyle.Bold);

            // The direction as a chip, and the name.
            Vector2 sw = HudSkin.Size(school, font, 12.5f, FontStyle.Bold);
            var chip = new Rect(card.center.x - sw.x * 0.5f - 11f * k, card.y + 128f * k, sw.x + 22f * k, 20f * k);
            HudSkin.Shape(chip, new Color(schoolColor.r, schoolColor.g, schoolColor.b, 0.16f));
            HudSkin.Label(chip, school, font, 12.5f, schoolColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            HudSkin.Label(new Rect(card.x + 10f * k, card.y + 152f * k, card.width - 20f * k, 32f * k), c.name, font, 21f, sel ? HudSkin.Gold : HudSkin.Ivory, TextAnchor.MiddleCenter, FontStyle.Bold);

            // A gold rule with a diamond at its middle, then the words. Under them, when the card can only be had
            // with something on the field, what that is (UpgradeCard.needs): the words then have 96 pixels, else 128.
            float ly = card.y + 192f * k;
            Color rule = new Color(HudSkin.Gold.r, HudSkin.Gold.g, HudSkin.Gold.b, 0.38f);
            HudDraw.Fill(new Rect(card.x + 44f * k, ly, card.width * 0.5f - 54f * k, 1f * k), rule);
            HudDraw.Fill(new Rect(card.center.x + 10f * k, ly, card.width * 0.5f - 54f * k, 1f * k), rule);
            HudSkin.Draw(HudSkin.Icon.Diamond, new Rect(card.center.x - 3f * k, ly - 2.5f * k, 6f * k, 6f * k), HudSkin.Gold);
            bool needs = !string.IsNullOrEmpty(c.needs);
            var area = new Vector2(card.width - 36f * k, (needs ? 96f : 128f) * k);
            Words.text = words;
            GUIStyle style = StyleFor(words, font, HudSkin.InkDim, area);
            // Short words stand a little under the rule, not at the top of a space that is made for the longest card
            // (Q174: three lines and then half a card of nothing).
            float used = style.CalcHeight(Words, area.x);
            float top = card.y + 204f * k + Mathf.Max(0f, (area.y - used) * 0.4f);
            GUI.Label(new Rect(card.x + 18f * k, top, area.x, area.y - (top - card.y - 204f * k)), Words, style);
            if (needs)
            {
                HudDraw.Fill(new Rect(card.x + 44f * k, card.y + 306f * k, card.width - 88f * k, 1f * k), new Color(HudSkin.Bronze.r, HudSkin.Bronze.g, HudSkin.Bronze.b, 0.55f));
                HudSkin.Label(new Rect(card.x + 12f * k, card.y + 310f * k, card.width - 24f * k, 22f * k), c.needs, font, 12f, HudSkin.InkMuted, TextAnchor.MiddleCenter);
            }

            HudSkin.Fade = fadeWas;
            if (!warm && at > 0.9f && HudSkin.Click(card)) _selected = i;   // a press and a release on the card
        }

        // What the run holds, as seals: each card taken, its direction's colour as a bar and its name in ivory.
        void DrawHeld(Rect r, GameState s, Font font, bool warm)
        {
            float k = HudSkin.S;
            // The row is centred: its width is known once every seal has been measured. (Drawn off the screen on the
            // opening frame with three sample names, so that no name is first laid out when a card is taken.)
            var names = new List<string>(); var colours = new List<Color>();
            if (warm) { for (int id = 1; id <= 3; id++) { names.Add(GameState.UpgradeNames[id]); colours.Add(SchoolColor(GameState.UpgradeFamily(id))); } }
            else for (int id = 1; id < GameState.UpgradeNames.Length; id++) if (s.HasUpgrade(id)) { names.Add(GameState.UpgradeNames[id]); colours.Add(SchoolColor(GameState.UpgradeFamily(id))); }
            if (names.Count == 0) return;             // nothing held yet: the header says so, the row stays empty
            float width = 0f;
            var widths = new List<float>();
            for (int i = 0; i < names.Count; i++) { float w = HudSkin.Size(names[i], font, 12f).x + 30f * k; widths.Add(w); width += w + 6f * k; }
            float x = r.center.x - width * 0.5f;
            for (int i = 0; i < names.Count; i++)
            {
                var seal = new Rect(x, r.y, widths[i], r.height);
                HudSkin.Shape(seal, HudSkin.Srgb(0.04f, 0.11f, 0.125f, 0.72f));
                HudSkin.Shape(new Rect(seal.x + 5f * k, seal.y + 6f * k, 4f * k, seal.height - 12f * k), colours[i]);
                HudSkin.Label(new Rect(seal.x + 15f * k, seal.y, seal.width - 20f * k, seal.height), names[i], font, 12f, HudSkin.InkDim, TextAnchor.MiddleLeft);
                x += widths[i] + 6f * k;
            }
        }

        // What a card is about, as the keys of its pictures: the three towers' thumbnails (bolt, piercer, frost), the
        // rift gate's (gate) and the core machine's (core). By the card's number, since that is what the rules settle.
        static readonly string[] Bolt = { "bolt" }, Pierce = { "piercer" }, Frost = { "frost" }, Gate = { "gate" }, Core = { "core" };
        static readonly string[] BoltFrost = { "bolt", "frost" }, FrostPierce = { "frost", "piercer" }, GateCore = { "gate", "core" };
        static readonly string[] AllTowers = { "bolt", "piercer", "frost" };

        internal static string[] PicturesOf(int id)
        {
            switch (id)
            {
                case 1:                                   // 霜触导电: the piercer's marks, the frost tower's slow
                case 6: return FrostPierce;               // 落雷余波
                case 2:                                   // 破甲回声
                case 11: return Pierce;                   // 破阵标记
                case 3: return BoltFrost;                 // 寒震
                case 4: return Gate;                      // 门后伏击
                case 5: return Frost;                     // 凝霜余径
                case 7: return Bolt;                      // 蓄势炮
                case 8:                                   // 守卫换防
                case 12:                                  // 共鸣接力
                case 26: return AllTowers;                // 固基
                case 9: return GateCore;                  // 紧急封门
                case 10:                                  // 要冲
                case 22:                                  // 长联
                case 23: return Gate;                     // 余波
                case 24:                                  // 怒击
                case 25: return Core;                     // 护罩
            }
            if (id >= 13 && id <= 15) return Bolt;        // 震弩
            if (id >= 16 && id <= 18) return Pierce;      // 贯甲弩
            if (id >= 19 && id <= 21) return Frost;       // 掌霜仪
            return null;
        }

        // The pictures in a medallion `m`: one at 80 px, two at 58 px side by side, three at 46 px in a row (`k` is the
        // interface's scale). False when none of them could be loaded.
        internal static bool MedallionPictures(Rect m, string[] keys, float k)
        {
            if (keys == null || keys.Length == 0) return false;
            float size = (keys.Length == 1 ? 80f : keys.Length == 2 ? 58f : 46f) * k;
            float step = (keys.Length == 1 ? 0f : keys.Length == 2 ? 42f : 28f) * k;
            float x = m.x + (m.width - size - step * (keys.Length - 1)) * 0.5f;
            // One sits low, as on a plinth; two or three stand in the middle of the diamond (Q153: at the bottom they left
            // its upper half empty, Evidence/art/HudThumbsUpg/medallions_twelve_cards.jpg).
            float y = keys.Length == 1 ? m.yMax - size - 9f * k : m.y + (m.height - size) * 0.5f;
            bool any = false;
            for (int i = 0; i < keys.Length; i++)
                any |= HudSkin.Picture(new Rect(x + step * i, y, size, size), HudSkin.UpgradePicture(keys[i]));
            return any;
        }

        // The colour of a card's direction, written as it should look (HudSkin.Srgb makes the linear value of it).
        internal static Color SchoolColor(string school)
        {
            switch (school)
            {
                case "冰雷流": return HudSkin.Srgb(0.50f, 0.90f, 0.98f);
                case "穿透流": return HudSkin.Gold;
                case "改道伏击":
                case "改道续航": return HudSkin.Srgb(0.48f, 0.95f, 0.72f);
                case "伏击流": return HudSkin.Srgb(0.98f, 0.70f, 0.36f);
                case "保命": return HudSkin.Srgb(0.62f, 0.96f, 0.60f);
                case "混合流": return HudSkin.Srgb(0.78f, 0.68f, 0.98f);
                // 13-26: the tower or the thing the card is for
                case "震弩": return HudSkin.Srgb(0.98f, 0.70f, 0.36f);
                case "贯甲弩": return HudSkin.Gold;
                case "掌霜仪": return HudSkin.Srgb(0.50f, 0.90f, 0.98f);
                case "裂隙": return HudSkin.Srgb(0.48f, 0.95f, 0.72f);
                case "界核": return HudSkin.Srgb(0.62f, 0.96f, 0.60f);
                case "配合": return HudSkin.Srgb(0.78f, 0.68f, 0.98f);
                case "守卫": return HudSkin.Srgb(0.85f, 0.64f, 0.45f);
                default: return HudSkin.Srgb(0.85f, 0.64f, 0.45f);   // 经济 / 调整
            }
        }

        static string Names(List<UpgradeCard> cards)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < cards.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append('U').Append(cards[i].id.ToString("00")).Append(' ').Append(cards[i].name);
            }
            return sb.ToString();
        }
    }
}
