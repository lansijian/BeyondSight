"""Report and picture of the clips a Player run wrote (BattleSound with -bsShotDir: Sound/<name>.wav, 16-bit mono).

    python Tools\\py\\sound_report.py <Evidence\\Folder> <out.jpg>

Prints, for every clip: seconds, peak and RMS in dBFS, the spectral centroid (where the energy sits, in kHz) and
the zero-crossing rate (a rough brightness). Draws the waveform and a spectrogram of each, one row per clip.

This is measurement, not listening: it shows levels, lengths, where the energy sits and that nothing clicks at the
start or the end. Whether the sounds are any good only a person can say.
"""
import os
import struct
import sys
import wave

import numpy as np
from PIL import Image, ImageDraw


def read_wav(path):
    with wave.open(path, "rb") as w:
        assert w.getsampwidth() == 2 and w.getnchannels() == 1, path
        sr = w.getframerate()
        raw = w.readframes(w.getnframes())
    x = np.frombuffer(raw, dtype="<i2").astype(np.float64) / 32768.0
    return sr, x


def db(v):
    return 20 * np.log10(max(float(v), 1e-9))


def main(argv):
    folder, out = argv[0], argv[1]
    sound = os.path.join(folder, "Sound")
    names = sorted(f for f in os.listdir(sound) if f.endswith(".wav"))
    rows, tiles = [], []
    for name in names:
        sr, x = read_wav(os.path.join(sound, name))
        n = len(x)
        win = 1024
        frames = max(1, 1 + (n - win) // (win // 2))
        spec = np.zeros((win // 2 + 1, frames))
        for i in range(frames):
            seg = x[i * (win // 2): i * (win // 2) + win]
            if len(seg) < win:
                seg = np.pad(seg, (0, win - len(seg)))
            spec[:, i] = np.abs(np.fft.rfft(seg * np.hanning(win))) ** 2
        freqs = np.fft.rfftfreq(win, 1.0 / sr)
        centroid = float((spec.sum(axis=1) * freqs).sum() / max(spec.sum(), 1e-12)) / 1000.0
        zcr = float(np.mean(np.abs(np.diff(np.sign(x))) > 0) * sr / 2 / max(n - 1, 1))
        peak = float(np.max(np.abs(x)))
        rms = float(np.sqrt(np.mean(x ** 2)))
        # Clicks: a clip must start and end at rest. The first sample and the last two milliseconds are what matter;
        # a percussive sound is loud a few milliseconds in, which is the sound, not a click.
        first = float(abs(x[0]))
        early = float(np.max(np.abs(x[: max(1, int(0.0001 * sr))])))       # the first tenth of a millisecond
        last = float(np.max(np.abs(x[-max(1, int(0.002 * sr)):])))         # the last two milliseconds
        zcr = float(np.sum(np.abs(np.diff(np.sign(x))) > 0) / (2.0 * n / sr))
        seam = float(abs(x[0] - x[-1]))                                      # only matters for a loop
        rows.append((name, n / sr, db(peak), db(rms), centroid, zcr, first, early, last, seam))
        # picture: waveform (top) and spectrogram, 0-8 kHz, log amplitude (bottom)
        w, h1, h2 = 900, 70, 150
        tile = Image.new("RGB", (w, h1 + h2), (16, 18, 22))
        px = tile.load()
        for col in range(w):
            seg = x[col * n // w: max(col * n // w + 1, (col + 1) * n // w)]
            a = float(np.max(seg)) if len(seg) else 0.0
            b = float(np.min(seg)) if len(seg) else 0.0
            r0 = max(0, int((0.5 - a / 2) * h1))
            r1 = min(h1 - 1, int((0.5 - b / 2) * h1))
            for r in range(r0, r1 + 1):
                px[col, r] = (120, 230, 210)
        top = np.log10(spec + 1e-10)
        top = np.clip((top - top.max() + 5.0) / 5.0, 0, 1)
        keep = freqs <= 8000
        for col in range(w):
            f = int(col * (frames - 1) / (w - 1))
            for r in range(h2):
                fr = int((1 - r / h2) * (keep.sum() - 1))
                v = float(top[np.nonzero(keep)[0][fr], f])
                if 0 <= col < w:
                    px[col, h1 + h2 - 1 - r] = (int(30 + 225 * min(1.0, v * 1.4)), int(20 + 200 * v * v), int(40 + 120 * v))
        d = ImageDraw.Draw(tile)
        d.line([(0, h1), (w, h1)], fill=(70, 70, 70))
        d.text((4, 2), "%s  %.2f s  peak %.1f dBFS  rms %.1f dBFS  centroid %.2f kHz" % (name, n / sr, db(peak), db(rms), centroid), fill=(240, 240, 240))
        tiles.append(tile)
    sheet = Image.new("RGB", (900, sum(t.height + 4 for t in tiles) + 4), (8, 8, 8))
    y = 4
    for t in tiles:
        sheet.paste(t, (0, y))
        y += t.height + 4
    os.makedirs(os.path.dirname(out), exist_ok=True)
    sheet.save(out, quality=88)
    print("%-14s %6s %8s %7s %9s %6s | %9s %9s %9s %9s" % ("clip", "s", "peak dB", "rms dB", "centroid", "zcr/s", "first", "0.1ms", "last 2ms", "seam"))
    for name, sec, pk, rm, c, z, f0, e0, l2, sm in rows:
        print("%-14s %6.2f %8.1f %7.1f %6.2f kHz %6.0f | %9.5f %9.5f %9.5f %9.5f" % (name[:-4], sec, pk, rm, c, z, f0, e0, l2, sm))
    print("first / 0.1ms / last 2ms are amplitudes from 0 to 1: a clip that starts or ends at rest has small numbers there.")
    print("seam = |first sample - last sample|: the step where a loop joins (wind_loop); it should be as small as its neighbouring samples.")
    print("wrote", out, sheet.size)


if __name__ == "__main__":
    main(sys.argv[1:])
