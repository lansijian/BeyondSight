"""Makes a film of a continuous recording of the Player (-bsRecord <fps>, BattleController.RecordFrame, 2026-11-27).

    D:\\miniconda\\python.exe Tools\\py\\frames_to_video.py <Evidence\\FolderWithFrames> [--fps N] [--sheet M] [--scale S]

<folder>\\frames\\f000001.jpg ... are the pictures the Player kept, frames.txt lists each with its real time and its
game time. (The first recording, Video01_Q106, kept PNG data under .jpg names: 1.7 MB a picture. Since Q107 the
Player keeps real JPEGs at half the window's size.) Whatever the format, they are read as they are.

The film is written as <folder>\\<folder name>.mp4 (OpenCV, mp4v), one picture a frame, at the average pace the
pictures were kept, so that it plays at the real speed of the run, every picture reduced by --scale (0.5: a
1600x900 window becomes an 800x450 film). A sidecar .json says what it is.

--sheet M also writes <folder>\\sheet.jpg: every M-th picture in a grid of four columns (a quick look without
playing the film).

The film is evidence made by a script: the scripted player's run, seen as the game renders it. Not a person playing.
"""
import csv
import json
import os
import sys

import cv2
import numpy


def main():
    args = sys.argv[1:]
    folder = args[0]
    fps_arg = None
    sheet_every = 0
    scale = 0.5
    game_fps = None
    for a in args[1:]:
        if a.startswith('--fps='):
            fps_arg = float(a.split('=', 1)[1])
        if a.startswith('--sheet='):
            sheet_every = int(a.split('=', 1)[1])
        if a.startswith('--scale='):
            scale = float(a.split('=', 1)[1])
        if a.startswith('--game='):
            game_fps = float(a.split('=', 1)[1])
    frames_dir = os.path.join(folder, 'frames')
    index = os.path.join(frames_dir, 'frames.txt')
    if not os.path.exists(index):
        print('no frames.txt in', frames_dir)
        return 2
    rows = list(csv.DictReader(open(index, encoding='utf-8')))
    pictures = []
    for r in rows:
        p = os.path.join(frames_dir, 'f%06d.jpg' % int(r['frame']))
        if os.path.exists(p):
            pictures.append((p, float(r['real_s']), float(r['game_s'])))
    if len(pictures) < 2:
        print('only', len(pictures), 'pictures')
        return 2
    span = pictures[-1][1] - pictures[0][1]
    # --game=N (2026-11-30): the film on the game's own clock, N pictures a second of game time, each place showing the
    # last picture kept up to that moment. A recording kept at a pace does not play at one: under the cost of the
    # recording the game ran slower than the clock on the wall (Q179_soundrecb: 262.5 s of game in 265.7 s of real
    # time), and a picture was dropped here and there. On this grid the run is at its true speed throughout, which is
    # what a sound track made from the run's list of sounds (on the game's clock) needs.
    show = pictures
    if game_fps:
        fps = game_fps
        show = []
        j = 0
        g = pictures[0][2]
        while g <= pictures[-1][2] + 1e-6:
            while j + 1 < len(pictures) and pictures[j + 1][2] <= g:
                j += 1
            show.append((pictures[j][0], pictures[j][1], g))
            g += 1.0 / game_fps
    fps = fps if fps_arg or game_fps else ((len(pictures) - 1) / span if span > 0 else 25.0)
    first = cv2.imread(pictures[0][0])
    if first is None:
        print('could not read', pictures[0][0])
        return 2
    h0, w0 = first.shape[:2]
    w, h = max(2, int(w0 * scale) // 2 * 2), max(2, int(h0 * scale) // 2 * 2)
    out_path = os.path.join(folder, os.path.basename(os.path.normpath(folder)) + '.mp4')
    if os.path.exists(out_path):
        print('exists, not written again:', out_path)
        return 3
    writer = cv2.VideoWriter(out_path, cv2.VideoWriter_fourcc(*'mp4v'), fps, (w, h))
    if not writer.isOpened():
        print('could not open the video writer for', out_path)
        return 4

    def shrunk(img):
        if img is None:
            return None
        if img.shape[2] == 4:
            img = cv2.cvtColor(img, cv2.COLOR_BGRA2BGR)
        if img.shape[1] != w0 or img.shape[0] != h0:
            img = cv2.resize(img, (w0, h0))
        return cv2.resize(img, (w, h), interpolation=cv2.INTER_AREA) if (w, h) != (w0, h0) else img

    kept = 0
    sheet = None
    cols, tw, th = 4, w, h
    picked = []
    last_path, last_img = None, None
    for i, (p, real_s, game_s) in enumerate(show):
        if p != last_path:
            img = shrunk(first if p == pictures[0][0] and i == 0 else cv2.imread(p))
            last_path, last_img = p, img
        img = last_img
        if img is None:
            continue
        writer.write(img)
        kept += 1
        if sheet_every > 0 and i % sheet_every == 0:
            picked.append((img.copy(), game_s))
    writer.release()
    meta = {
        'film': os.path.basename(out_path),
        'label': 'AUTO',
        'label_meaning': 'the scripted player\'s run, recorded by the Player itself (-bsRecord)' + (
            ': shown on the game\'s own clock at a constant pace (--game), so that it is at the true speed of the game throughout'
            if game_fps else ': a picture every 1/fps s of real time, played here at the pace it was kept') + '. Not a person playing.',
        'pictures_kept': kept,
        'pictures_listed': len(rows),
        'real_seconds': round(span, 3),
        'game_seconds': round(pictures[-1][2] - pictures[0][2], 3),
        'game_s_of_the_first_picture': pictures[0][2],
        'frames_per_second_of_the_film': round(fps, 3),
        'picture_size': [w0, h0],
        'film_size': [w, h],
        'film_bytes': os.path.getsize(out_path),
    }
    with open(os.path.splitext(out_path)[0] + '.json', 'w', encoding='utf-8') as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)
    print(json.dumps(meta, ensure_ascii=False))
    if sheet_every > 0 and picked:
        rows_n = (len(picked) + cols - 1) // cols
        sheet = numpy.zeros((rows_n * th, cols * tw, 3), dtype='uint8')
        for i, (img, t_s) in enumerate(picked):
            r, c = divmod(i, cols)
            cv2.putText(img, '%.1fs' % t_s, (8, 24), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 0, 0), 3)
            cv2.putText(img, '%.1fs' % t_s, (8, 24), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (255, 255, 255), 1)
            sheet[r * th:(r + 1) * th, c * tw:(c + 1) * tw] = img
        sheet_path = os.path.join(folder, 'sheet.jpg')
        cv2.imwrite(sheet_path, sheet, [cv2.IMWRITE_JPEG_QUALITY, 85])
        print('sheet:', sheet_path, len(picked), 'pictures')
    return 0


if __name__ == '__main__':
    sys.exit(main())
