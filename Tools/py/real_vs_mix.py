"""What the sound card played against the mix rebuilt from the run's list (2026-11-30, the Polish Phase).

    D:\\miniconda\\python.exe Tools\\py\\real_vs_mix.py <Evidence\\CaptureFolder> <mix.wav> [--offset S] [--out name.jpg]

<CaptureFolder>\\loopback.wav is the capture of the desktop's sound output during the run (loopback_to_wav inside
Tools\\py\\loopback_film.py), <mix.wav> the same run's track rebuilt outside the Player (Tools\\py\\sound_mix.py --wav).
--offset S: the capture's S seconds is the game's 0 (loopback_align<suffix>.txt). --suffix S: read the capture files
loopback_film.py wrote with that suffix (the packets placed one after the other; the first version of that tool, without a
suffix, placed them by their stamps and left holes in every packet - do not use those). Written: a picture with the capture's
spectrum over the run, the level of the two tracks every half second of the game, and their difference; and a few
numbers. The Player pans with its own law and stretches clips for pitch its own way, so the two are close, not the
same; what is looked for is whether the sound card's track follows the mix (the beds, the stingers, the quiet
moments) and stays under full scale. Nobody has listened.
"""
import os
import sys

import numpy
from scipy.io import wavfile
from scipy import signal
from PIL import Image, ImageDraw


def db(x):
    return 20 * numpy.log10(numpy.maximum(x, 1e-6))


def level(x, sr, hop_s):
    hop = int(sr * hop_s)
    n = x.shape[0] // hop
    return numpy.sqrt((x[:n * hop].reshape(n, hop, -1) ** 2).mean(axis=(1, 2)))


def main():
    args = sys.argv[1:]
    cap_folder, mix_path = args[0], args[1]
    offset, out_name, suffix = None, None, ''
    for i, a in enumerate(args[2:]):
        if a == '--offset':
            offset = float(args[3 + i])
        if a == '--out':
            out_name = args[3 + i]
        if a == '--suffix':          # the files loopback_film.py wrote with that suffix (the packets placed one after the other)
            suffix = args[3 + i]
        if a.startswith('--suffix='):
            suffix = a.split('=', 1)[1]
    if out_name is None:
        out_name = 'real_vs_mix' + suffix + '.jpg'
    if offset is None:
        with open(os.path.join(cap_folder, 'loopback_align' + suffix + '.txt'), encoding='utf-8') as fh:
            for line in fh:
                if line.startswith('offset:'):
                    offset = float(line.split('t +')[1].split()[0])
    sr_r, real = wavfile.read(os.path.join(cap_folder, 'loopback' + suffix + '.wav'))
    sr_m, mix = wavfile.read(mix_path)
    real = real.astype('float64') / (32768.0 if real.dtype.kind == 'i' else 1.0)
    mix = mix.astype('float64') / (32768.0 if mix.dtype.kind == 'i' else 1.0)
    if real.ndim == 1:
        real = real[:, None]
    if mix.ndim == 1:
        mix = mix[:, None]
    assert sr_r == sr_m, 'sample rates differ: %d %d' % (sr_r, sr_m)
    n = min(mix.shape[0], real.shape[0] - int(round(offset * sr_r)))
    real_g = real[int(round(offset * sr_r)):int(round(offset * sr_r)) + n]     # on the game's clock
    mix_g = mix[:n]
    hop = 0.5
    lr, lm = level(real_g, sr_r, hop), level(mix_g, sr_m, hop)
    t = numpy.arange(lr.size) * hop + hop / 2
    corr = float(numpy.corrcoef(db(lr), db(lm))[0, 1])
    diff = db(lr) - db(lm)
    peak_r, peak_m = float(numpy.abs(real_g).max()), float(numpy.abs(mix_g).max())

    # ---- the picture
    W, H1, H2 = 1400, 330, 260
    im = Image.new('RGB', (W, H1 + H2 + 130), (24, 26, 30))
    d = ImageDraw.Draw(im)
    # 1. the capture's spectrum over the run (the game's clock), to 12 kHz
    f, tt, sxx = signal.spectrogram(real_g.mean(axis=1), sr_r, nperseg=2048, noverlap=1536)
    keep = f <= 12000
    z = 10 * numpy.log10(numpy.maximum(sxx[keep], 1e-14))
    z = numpy.clip((z - (z.max() - 75)) / 75, 0, 1)
    spec = (numpy.stack([z, z ** 1.6, 0.35 + 0.65 * z ** 3], axis=2) * 255).astype('uint8')
    im.paste(Image.fromarray(spec[::-1]).resize((W, H1), Image.BILINEAR), (0, 0))
    # 2. the two levels and their difference
    def curve(vals, y0, h, lo, hi, colour):
        pts = [(int(x / t[-1] * (W - 1)), int(y0 + h - (min(max(v, lo), hi) - lo) / (hi - lo) * h)) for x, v in zip(t, vals)]
        d.line(pts, fill=colour, width=2)
    d.text((6, H1 + 4), 'level every half second of the game, dBFS: cyan = what the sound card played (loopback capture), amber = the mix rebuilt from the list', fill=(230, 230, 230))
    curve(db(lm), H1 + 20, H2 - 20, -60, 0, (240, 190, 90))
    curve(db(lr), H1 + 20, H2 - 20, -60, 0, (90, 230, 230))
    for y in (-60, -40, -20, 0):
        yy = int(H1 + 20 + (H2 - 20) - (y + 60) / 60 * (H2 - 20))
        d.line((0, yy, W, yy), fill=(60, 64, 70))
        d.text((W - 40, yy - 11), str(y), fill=(160, 160, 160))
    d.line([(int(x / t[-1] * (W - 1)), int(H1 + H2 + 65 - min(max(v, -12), 12) / 12 * 60)) for x, v in zip(t, diff)], fill=(235, 235, 235), width=1)
    d.text((6, H1 + H2 + 2), 'their difference (sound card - mix), dB: +12 at the top, 0 in the middle, -12 at the bottom', fill=(230, 230, 230))
    d.text((6, H1 + H2 + 76), 'sound card: peak %.3f (%.1f dBFS), rms %.4f (%.1f dBFS);   mix: peak %.3f (%.1f dBFS), rms %.4f (%.1f dBFS);   the two level curves agree with a correlation of %.2f;' % (
        peak_r, db(peak_r), float(numpy.sqrt((real_g ** 2).mean())), db(float(numpy.sqrt((real_g ** 2).mean()))), peak_m, db(peak_m), float(numpy.sqrt((mix_g ** 2).mean())), db(float(numpy.sqrt((mix_g ** 2).mean()))), corr), fill=(230, 230, 230))
    d.text((6, H1 + H2 + 92), 'difference (sound card - mix): middle %.1f dB, half of the half-seconds between %.1f and %.1f dB;   offset of the capture %.3f s;   [AUTO] measured, not listened to' % (
        float(numpy.median(diff)), float(numpy.percentile(diff, 25)), float(numpy.percentile(diff, 75)), offset), fill=(230, 230, 230))
    out = os.path.join(cap_folder, out_name)
    if os.path.exists(out):
        print('exists, not written again:', out)
        return 3
    im.save(out, quality=90)
    print(out, im.size)
    print('sound card peak %.3f rms %.4f; mix peak %.3f rms %.4f; correlation %.3f; difference middle %.1f dB (25-75: %.1f .. %.1f)' % (
        peak_r, float(numpy.sqrt((real_g ** 2).mean())), peak_m, float(numpy.sqrt((mix_g ** 2).mean())), corr, float(numpy.median(diff)), float(numpy.percentile(diff, 25)), float(numpy.percentile(diff, 75))))
    return 0


if __name__ == '__main__':
    sys.exit(main())
