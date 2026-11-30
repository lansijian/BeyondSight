// Every text size the interface asks for is listed in HudSkin (PxNormal, PxBold) and asked for when the font is
// made, so that no size first appears in the middle of a battle or when a panel opens: asking a dynamic font for
// a size is work (425 glyphs drawn), and the result panel's own size used to be asked for on its first frame,
// 31-48 ms (Docs/VERIFICATION_LOG.md 9.36). This test reads the sources: a HudSkin.Label / Size / Text / Button
// call whose size is a number that is not in the list fails it, and so does a listed size that nothing asks for
// (it would only cost start-up time). It reads the files from disk and needs no reference to the runtime assembly.
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace BeyondSight.Tests
{
    public class HudSkinSizeTests
    {
        sealed class Lists
        {
            public List<float> Normal, Bold, AskedNormal, AskedBold;
            public List<string> Problems = new List<string>();
            public int Calls;
        }

        // The numbers of "PxNormal = { 11f, 12f }" in the source of the interface's skin.
        static List<float> NumbersOf(string source, string name, string file)
        {
            var values = new List<float>();
            var body = Regex.Match(source, name + @"\s*=\s*\{([^}]*)\}");
            Assert.IsTrue(body.Success, file + " has no list '" + name + "' any more");
            foreach (Match m in Regex.Matches(body.Groups[1].Value, @"(\d+(?:\.\d+)?)f"))
                values.Add(float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
            return values;
        }

        // The arguments of a call, split at the commas that are not inside brackets or literals.
        static List<string> SplitArgs(string s)
        {
            var args = new List<string>();
            var current = new StringBuilder();
            int depth = 0, i = 0;
            char quote = '\0';
            while (i < s.Length)
            {
                char c = s[i];
                if (quote != '\0')
                {
                    current.Append(c);
                    if (c == '\\')
                    {
                        if (i + 1 < s.Length) current.Append(s[i + 1]);
                        i += 2;
                        continue;
                    }
                    if (c == quote) quote = '\0';
                }
                else if (c == '"' || c == '\'') { quote = c; current.Append(c); }
                else if (c == '(' || c == '[' || c == '{') { depth++; current.Append(c); }
                else if (c == ')' || c == ']' || c == '}') { depth--; current.Append(c); }
                else if (c == ',' && depth == 0) { args.Add(current.ToString().Trim()); current.Length = 0; }
                else current.Append(c);
                i++;
            }
            if (current.ToString().Trim().Length > 0) args.Add(current.ToString().Trim());
            return args;
        }

        // Every HudSkin.Label / Size / Text / Button call of one source: its size must be listed; what it asks for
        // is remembered, so that listed sizes nothing asks for can be told apart.
        static void Scan(string text, string file, Lists lists)
        {
            foreach (Match m in Regex.Matches(text, @"HudSkin\.(Label|Size|Text|Button)\("))
            {
                int i = m.Index + m.Length, depth = 0, j = i;
                for (; j < text.Length; j++)
                {
                    if (text[j] == '(') depth++;
                    else if (text[j] == ')') { if (depth == 0) break; depth--; }
                }
                var args = SplitArgs(text.Substring(i, j - i));
                string call = m.Groups[1].Value;
                int at = call == "Size" ? 2 : call == "Text" ? 1 : 3;      // Label and Button: rect, text, font, size
                if (args.Count <= at) continue;
                string px = args[at];
                bool isBold = string.Join(" ", args.GetRange(at + 1, args.Count - at - 1)).Contains("FontStyle.Bold");
                var asked = isBold ? lists.AskedBold : lists.AskedNormal;
                lists.Calls++;
                string where = file + ": HudSkin." + call + " with " + px + (isBold ? " bold" : "");
                // A size chosen at run time from a list is not checked here (none since the hint line went, 2026-11-27).
                if ((px == "size" || px == "px") && call != "Button") continue;
                var number = Regex.Match(px, @"^(\d+(?:\.\d+)?)f$");
                if (!number.Success)
                {
                    lists.Problems.Add(where + ", which is not a number: add what it can be to the lists in HudSkin (PxNormal, PxBold)");
                    continue;
                }
                float value = float.Parse(number.Groups[1].Value, CultureInfo.InvariantCulture);
                asked.Add(value);
                if (call == "Button") lists.AskedNormal.Add(value - 2f);      // the key hint of a button: two pixels smaller
                if (!(isBold ? lists.Bold : lists.Normal).Contains(value))
                    lists.Problems.Add(where + ", which is not in HudSkin." + (isBold ? "PxBold" : "PxNormal") +
                                       ": it would first be asked for when this text first appears");
            }
        }

        static void CheckListedSizesAreAskedFor(Lists lists)
        {
            foreach (float v in lists.Normal) if (!lists.AskedNormal.Contains(v)) lists.Problems.Add("HudSkin.PxNormal lists " + v + " and nothing asks for it: it only costs start-up time");
            foreach (float v in lists.Bold) if (!lists.AskedBold.Contains(v)) lists.Problems.Add("HudSkin.PxBold lists " + v + " and nothing asks for it: it only costs start-up time");
        }

        [Test]
        public void TheSearch_SeesACallAndReportsASizeThatIsNotListed()
        {
            // The search itself, on a sample: nothing to report for sizes that are listed, one line for one that is not.
            var lists = new Lists { Normal = new List<float> { 11f, 16f }, Bold = new List<float> { 17f }, AskedNormal = new List<float>(), AskedBold = new List<float>() };
            Scan("HudSkin.Label(r, \"x\", f, 16f, c, TextAnchor.MiddleCenter);\nHudSkin.Label(r, x, f, 17f, c, TextAnchor.MiddleCenter, FontStyle.Bold);", "sample.cs", lists);
            Assert.AreEqual(2, lists.Calls);
            Assert.AreEqual(0, lists.Problems.Count);
            Scan("HudSkin.Size(text, f, 12.25f);", "sample.cs", lists);
            Assert.AreEqual(1, lists.Problems.Count, "a size that is not listed has to be reported");
            StringAssert.Contains("12.25f", lists.Problems[0]);
            StringAssert.Contains("PxNormal", lists.Problems[0]);
        }

        [Test]
        public void EveryTextSizeOfTheInterface_IsAskedForWhenTheFontIsMade()
        {
            string skinFile = Path.Combine(UnityEngine.Application.dataPath, "_Game", "Runtime", "Battle", "HudSkin.cs");
            string skin = File.ReadAllText(skinFile, Encoding.UTF8);
            var lists = new Lists
            {
                Normal = NumbersOf(skin, "PxNormal", "HudSkin.cs"), Bold = NumbersOf(skin, "PxBold", "HudSkin.cs"),
                AskedNormal = new List<float>(), AskedBold = new List<float>()
            };
            // (Until 2026-11-27 the hint line between the cards and the buttons took the first of a list of sizes
            // that fitted, BattleController.HintSizes, and they were read here as asked for. That line is gone.)

            string root = Path.Combine(UnityEngine.Application.dataPath, "_Game", "Runtime");
            foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file) == "HudSkin.cs") continue;     // its own labels take the size they are given
                Scan(File.ReadAllText(file, Encoding.UTF8), Path.GetFileName(file), lists);
            }
            Assert.IsTrue(lists.Calls > 30, "only " + lists.Calls + " text calls found: the sources moved, or the search no longer sees them");
            CheckListedSizesAreAskedFor(lists);
            Assert.AreEqual(0, lists.Problems.Count, string.Join("\n", lists.Problems));
        }
    }
}
