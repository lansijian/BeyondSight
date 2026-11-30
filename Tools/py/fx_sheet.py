"""Contact sheets of burst captures (ShotRunner -bsBurst): selected frames, one crop, with game-time offsets.

    python Tools\\py\\fx_sheet.py <Evidence\\Folder> <out.jpg> [indices] [box=x0,y0,x1,y1] [cols=N] [scale=S] [w=W]

 Folder    an evidence folder made by the burst capture (fx0.png, fx0_b02.png, ... each with a .json)
 out.jpg   the sheet (put it under Evidence\\art\\<name>\\)
 indices  frame numbers, 1-based (1 is fx0.png, 2 is fx0_b02.png); default 1-8
 box      crop in pixels of the 1600x900 capture; default the whole frame
 cols     frames per row; default 4
 scale    zoom of the crop; default 1
 w        tile width in pixels; when given it overrides scale
Each tile is labelled with its frame number and its game-time offset from the first frame, read from the
capture's own metadata (game_time_s). [AUTO] captures from a machine launch; not a human play session.
"""
import json
import os
import sys

from PIL import Image, ImageDraw


def main(argv):
    folder, out = argv[0], argv[1]
    opts = dict(a.split('=', 1) for a in argv[2:] if '=' in a)
    rest = [a for a in argv[2:] if '=' not in a]
    idx = [int(v) for v in (rest[0] if rest else opts.get('indices', '1,2,3,4,5,6,7,8')).split(',')]
    box = tuple(int(v) for v in opts.get('box', '0,0,1600,900').split(','))
    cols = int(opts.get('cols', 4))
    scale = float(opts.get('scale', 1))
    prefix = opts.get('prefix', 'fx0')

    frames, times = [], []
    for i in idx:
        name = prefix if i == 1 else '%s_b%02d' % (prefix, i)
        frames.append(Image.open(os.path.join(folder, name + '.png')).convert('RGB'))
        with open(os.path.join(folder, name + '.json'), encoding='utf-8') as f:
            times.append(json.load(f)['game_time_s'])
    w = int(opts['w']) if 'w' in opts else int((box[2] - box[0]) * scale)
    h = int(w * (box[3] - box[1]) / (box[2] - box[0]))
    rows = (len(idx) + cols - 1) // cols
    sheet = Image.new('RGB', (w * cols + 6 * (cols - 1), h * rows + 6 * (rows - 1)), (20, 20, 20))
    d = ImageDraw.Draw(sheet)
    for k, (im, t) in enumerate(zip(frames, times)):
        x, y = (k % cols) * (w + 6), (k // cols) * (h + 6)
        sheet.paste(im.crop(box).resize((w, h), Image.LANCZOS), (x, y))
        d.rectangle([x, y, x + 120, y + 14], fill=(0, 0, 0))
        d.text((x + 3, y + 2), 'f%d  +%.0f ms' % (idx[k], (t - times[0]) * 1000), fill=(255, 255, 255))
    os.makedirs(os.path.dirname(out), exist_ok=True)
    sheet.save(out, quality=92)
    print(out)
    print('game time of the frames (s):', ' '.join('%.3f' % t for t in times))


if __name__ == '__main__':
    main(sys.argv[1:])
