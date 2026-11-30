"""Makes the game's Chinese font: a subset of Noto Sans SC (SIL Open Font License 1.1) with every character
the game's sources use, renamed because it is a modified version (the licence's condition for one).

    python Tools/py/make_game_font.py [--source "<Noto Sans SC>.otf"] [--ofl OFL.txt]

Reads every .cs under UnityProject/Assets/_Game (text outside // comments and the HUD charset), writes
  UnityProject/Assets/_Game/Resources/Fonts/BSGameSans.otf
  UnityProject/Assets/_Game/Resources/Fonts/OFL.txt (copied from --ofl)
Why: the PC HUD takes a system font; a system font may not be shipped, and a device has none to give.
"""
import argparse, os, re, sys
from fontTools import subset
from fontTools.ttLib import TTFont

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
GAME = os.path.join(ROOT, 'UnityProject', 'Assets', '_Game')
OUT_DIR = os.path.join(GAME, 'Resources', 'Fonts')
OUT_FONT = os.path.join(OUT_DIR, 'BSGameSans.otf')
OUT_OFL = os.path.join(OUT_DIR, 'OFL.txt')
FAMILY = 'BS Game Sans'

COMMENT = re.compile(r'//[^\n]*')


def charset():
    chars = set(chr(c) for c in range(0x20, 0x7F))
    chars.update('　、。〃々〈〉《》「」『』【】〔〕・ー―‐‑–—‘’“”！＃＄％＆（）＊＋，－．／：；＜＝＞？＠［］＾＿｀｛｜｝～×÷·•→←↑↓°±≈≥≤−①②③④⑤⑥⑦⑧⑨⑩')
    for dp, dn, fn in os.walk(GAME):
        for f in fn:
            if not f.endswith('.cs'):
                continue
            text = open(os.path.join(dp, f), encoding='utf-8-sig', errors='replace').read()
            body = COMMENT.sub('', text)
            chars.update(ch for ch in body if ord(ch) >= 0x80)
    return ''.join(sorted(chars))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--source', default=r'C:\Windows\Fonts\Noto Sans SC (TrueType).otf')
    ap.add_argument('--ofl', required=True, help='the SIL Open Font License 1.1 text file')
    a = ap.parse_args()
    chars = charset()
    cjk = sum(1 for ch in chars if ord(ch) >= 0x2E80)
    print('characters: %d (CJK %d)' % (len(chars), cjk))
    os.makedirs(OUT_DIR, exist_ok=True)
    options = subset.Options()
    options.layout_features = []
    options.name_IDs = ['*']
    options.notdef_outline = True
    font = subset.load_font(a.source, options)
    subsetter = subset.Subsetter(options=options)
    subsetter.populate(text=chars)
    subsetter.subset(font)
    # A modified version does not keep the original's name.
    name = font['name']
    renamed = {1: FAMILY, 4: FAMILY, 6: FAMILY.replace(' ', '') + '-Regular', 16: FAMILY}
    for rec in name.names:
        if rec.nameID in renamed:
            rec.string = renamed[rec.nameID]
    subset.save_font(font, OUT_FONT, options)
    font.close()
    open(OUT_OFL, 'w', encoding='utf-8', newline='\n').write(open(a.ofl, encoding='utf-8').read())
    check = TTFont(OUT_FONT, lazy=True)
    cmap = check.getBestCmap()
    missing = sorted(ch for ch in chars if ord(ch) not in cmap and not ch.isspace())
    print('written: %s (%d bytes), glyphs %d, name %s' % (OUT_FONT, os.path.getsize(OUT_FONT), len(check.getGlyphOrder()), check['name'].getDebugName(1)))
    print('characters the font has no glyph for: %d %s' % (len(missing), ''.join(missing)[:80]))
    sys.exit(1 if missing else 0)


if __name__ == '__main__':
    main()
