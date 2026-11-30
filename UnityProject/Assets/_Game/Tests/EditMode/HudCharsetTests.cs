// The interface asks its dynamic font for every character it can show the moment a text size first appears
// (HudSkin.Prepare), so that no glyph is first drawn in the middle of a battle: a glyph added rebuilds the font's
// texture and every label is laid out again, 4.5-7 ms a frame for the two frames of every wave start
// (Evidence/Phases01_Q79dev, Docs/VERIFICATION_LOG.md 9.36). The characters are generated from the sources by
// Tools\py\hud_charset.py, and this test scans the same sources with the same rule and fails when the generated
// file is older than they are. It reads the file from disk and needs no reference to the runtime assembly.
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace BeyondSight.Tests
{
    public class HudCharsetTests
    {
        // Every character above U+007E in the runtime sources, outside comments (one asked for and never shown costs
        // atlas space; one shown and never asked for costs a frame). Not characters of a text: control, format (a
        // byte order mark among them) and the space and line separators.
        static bool Wanted(char c) => c > 0x7E && !char.IsSurrogate(c) && !IsNotText(char.GetUnicodeCategory(c));

        static bool IsNotText(System.Globalization.UnicodeCategory category) =>
            category == System.Globalization.UnicodeCategory.Control || category == System.Globalization.UnicodeCategory.Format ||
            category == System.Globalization.UnicodeCategory.LineSeparator || category == System.Globalization.UnicodeCategory.ParagraphSeparator ||
            category == System.Globalization.UnicodeCategory.SpaceSeparator;

        // The characters of a C# source that are not in a comment. Strings and character literals are kept whole,
        // so that a slash inside one of them does not open a comment. The same rule as in hud_charset.py.
        static IEnumerable<char> OutsideComments(string text)
        {
            const int Code = 0, Line = 1, Block = 2, String = 3, Verbatim = 4, Char = 5;
            int mode = Code;
            int i = 0, n = text.Length;
            while (i < n)
            {
                char c = text[i];
                char d = i + 1 < n ? text[i + 1] : '\0';
                if (mode == Code)
                {
                    if (c == '/' && d == '/') { mode = Line; i += 2; }
                    else if (c == '/' && d == '*') { mode = Block; i += 2; }
                    else if (c == '@' && d == '"') { mode = Verbatim; i += 2; }
                    else if (c == '"') { mode = String; i++; }
                    else if (c == '\'') { mode = Char; i++; }
                    else { yield return c; i++; }
                }
                else if (mode == Line)
                {
                    if (c == '\n') mode = Code;
                    i++;
                }
                else if (mode == Block)
                {
                    if (c == '*' && d == '/') { mode = Code; i += 2; }
                    else i++;
                }
                else if (mode == Verbatim)
                {
                    yield return c;
                    if (c == '"')
                    {
                        if (d == '"') i += 2;      // two quotes are one quote inside a verbatim string
                        else { mode = Code; i++; }
                    }
                    else i++;
                }
                else
                {
                    // A string or a character literal: a backslash skips the next character.
                    yield return c;
                    if (c == '\\') { yield return d; i += 2; }
                    else
                    {
                        if ((mode == String && c == '"') || (mode == Char && c == '\'')) mode = Code;
                        i++;
                    }
                }
            }
        }

        static SortedSet<char> Scan()
        {
            var found = new SortedSet<char>();
            string root = Path.Combine(UnityEngine.Application.dataPath, "_Game", "Runtime");
            foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file) == "HudCharset.cs") continue;
                foreach (char c in OutsideComments(File.ReadAllText(file, System.Text.Encoding.UTF8)))
                    if (Wanted(c)) found.Add(c);
            }
            return found;
        }

        [Test]
        public void HudCharset_IsEveryNonAsciiCharacterOfTheRuntimeSources()
        {
            string file = Path.Combine(UnityEngine.Application.dataPath, "_Game", "Runtime", "Battle", "HudCharset.cs");
            Assert.IsTrue(File.Exists(file), "HudCharset.cs is missing: run Tools\\py\\hud_charset.py");
            var match = Regex.Match(File.ReadAllText(file, System.Text.Encoding.UTF8), "public const string Source = \"(.*?)\";", RegexOptions.Singleline);
            Assert.IsTrue(match.Success, "HudCharset.cs has no 'Source' line: it is generated, run Tools\\py\\hud_charset.py");
            var written = new List<char>(match.Groups[1].Value);
            var scanned = new List<char>(Scan());
            Assert.AreEqual(scanned, written,
                "HudCharset.cs is older than the sources ({0} characters written, {1} found): run Tools\\py\\hud_charset.py", written.Count, scanned.Count);
            Assert.IsTrue(written.Count > 100, "the interface shows Chinese text; {0} characters is too few to be all of them", written.Count);
        }
    }
}
