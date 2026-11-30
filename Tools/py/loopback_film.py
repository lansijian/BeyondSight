"""The film of a recorded run with the sound the Player really sent to the sound card (2026-11-30, the Polish Phase).

    D:\\miniconda\\python.exe Tools\\py\\loopback_film.py <Evidence\\RunFolder> <Evidence\\CaptureFolder> [--fps N] [--crf 18] [--sheet M]

<RunFolder> is a launch with -bsRecord <fps>, -bsSound log and a shot folder: frames\\f000001.jpg ... with frames.txt
(real time and game time of each) and Sound\\events.txt (every sound the run played, on the game's clock). For a film
that ends with the result panel the launch wants -bsRecordTail 10 and a last capture at "result@end+9" or so (the
panel is drawn 2.2 s after 断界将 has come down; by default the recording stops three seconds after the result).
<CaptureFolder> is what Tools\\audio\\loopback.exe wrote next to the Player: loopback.raw, loopback_packets.txt and
loopback_meta.txt - what left the mix of the desktop's sound output (WASAPI loopback), packet by packet with the
moment of each on the performance counter.

What is done here:
  1. loopback.wav: the packets on an exact time line (a hole where nothing was delivered is silence).
  2. Where the capture's clock meets the game's: the starts of the sounds in the capture (the rises of its level) are
     compared with the list of sounds (a train of marks at the game time of each, as heavy as its level); the offset
     with the best agreement is found over the whole run and then over each quarter of it. loopback_align.txt says it.
     The Player's output latency is part of the offset: in the film a sound begins at the moment of its event.
  3. <RunFolder>\\<name>_sound.mp4: the pictures on the game's own clock, N places a second of game time, each place
     showing the last picture kept up to that moment (the same grid as frames_to_video.py --game); after the result
     the game's clock stands still, and those pictures are placed by their real time. H.264, with the capture's sound
     from the first picture's moment; and a sidecar .json. Nothing that exists is written again.
  4. --sheet M: <RunFolder>\\sheet.jpg, every M-th place with its game time, for a look without playing the film.

Evidence made by scripts: the scripted player's run as the Player rendered it, and the sound as the Player sent it.
Not a person playing; nobody has listened to it unless a note says so.
"""
import csv
import json
import os
import subprocess
import sys

import numpy
from PIL import Image, ImageDraw
import cv2

QPC_HZ = 10000000.0          # the performance counter counts in 100 ns


def read_capture(folder):
    meta = {}
    with open(os.path.join(folder, 'loopback_meta.txt'), encoding='utf-8') as fh:
        for line in fh:
            for part in line.split():
                if '=' in part:
                    k, v = part.split('=', 1)
                    meta[k] = v
    sr, ch, block = int(meta['sampleRate']), int(meta['channels']), int(meta['blockAlign'])
    sub, bits = meta.get('subFormat', ''), int(meta['bits'])
    raw = numpy.fromfile(os.path.join(folder, 'loopback.raw'), dtype='uint8')
    if sub.startswith('00000003') and bits == 32:
        samples = raw.view('<f4').reshape(-1, ch).astype('float64')
    elif sub.startswith('00000001') and bits == 16:
        samples = raw.view('<i2').reshape(-1, ch).astype('float64') / 32768.0
    elif sub.startswith('00000001') and bits == 32:
        samples = raw.view('<i4').reshape(-1, ch).astype('float64') / 2147483648.0
    else:
        raise SystemExit('a sample format not handled: sub %s, %s bits' % (sub, bits))
    first = int(meta['firstQpc'])
    last_end = int(meta['lastQpcEnd'])
    # The packets are placed one after the other: a capture stream is continuous (a ring buffer read in order), and
    # the stamps on the packets are times of delivery, with a jitter of up to a millisecond in ten (Q187: 187-226 ticks
    # a frame where 208.3 is exact). Placing each packet at its stamp - the first version of this tool - cut holes of
    # up to 41 samples and made overlaps of up to 50 in every packet: 12 percent of that recording was holes, a buzz
    # at the pace of the packets. A hole is made only where the stamps say that nothing was delivered for a while
    # (more than 5 ms between one packet's end and the next one's stamp).
    n = int(round((last_end - first) / QPC_HZ * sr)) + 4 * sr
    out = numpy.zeros((n, ch))
    placed, holes, behind, hole_samples = 0, 0, 0, 0
    cursor = 0                       # the sample after the last packet placed
    prev_end = None
    with open(os.path.join(folder, 'loopback_packets.txt'), encoding='utf-8') as fh:
        for line in fh:
            qpc, frames, offset, flags = line.split()
            qpc, frames, offset = int(qpc), int(frames), int(offset)
            if prev_end is not None and qpc - prev_end > 50000:
                hole = min(int(round((qpc - prev_end) / QPC_HZ * sr)), n - cursor)
                if hole > 0:
                    hole_samples += hole
                    holes += 1
                    cursor += hole
            if cursor + frames > n:
                frames = n - cursor
            if frames <= 0:
                behind += 1
                continue
            out[cursor:cursor + frames] = samples[offset // block: offset // block + frames]
            cursor += frames
            prev_end = qpc + frames * 10000000 // sr
            placed += 1
    return sr, out[:cursor], {'packets': placed, 'holes': holes, 'hole_samples': hole_samples, 'not_fitting': behind, 'meta': meta}


def write_wav(path, sr, x):
    import scipy.io.wavfile as wavfile
    wavfile.write(path, sr, numpy.clip(x, -1.0, 1.0).astype('float32'))


def onset(x, sr, bin_s=0.002):
    """The rises of the level, a value every bin_s seconds (a sound that begins shows as a mark)."""
    mono = x.mean(axis=1) if x.ndim == 2 else x
    hop = int(round(sr * bin_s))
    n = mono.size // hop
    env = numpy.sqrt((mono[:n * hop].reshape(n, hop) ** 2).mean(axis=1))
    return numpy.maximum(0.0, numpy.diff(env)), bin_s


def read_sounds(run_folder):
    path = os.path.join(run_folder, 'Sound', 'events.txt')
    times, levels, names = [], [], []
    in_sounds = False
    with open(path, encoding='utf-8') as fh:
        for line in fh:
            if line.startswith('#'):
                in_sounds = line.startswith('# sounds')
                continue
            p = line.split()
            if in_sounds and len(p) >= 4:
                times.append(float(p[0]))
                names.append(p[1])
                levels.append(float(p[3]))
    return numpy.array(times), numpy.array(levels), names


def best_offset(marks_t, marks_w, on, bin_s, search):
    """capture time = game time + offset. The offset (seconds) at which the marks meet the rises best."""
    n = on.size
    train = numpy.zeros(n + int(search[1] / bin_s) + 2)
    idx = numpy.round(marks_t / bin_s).astype('int64')
    ok = (idx >= 0) & (idx < train.size)
    numpy.add.at(train, idx[ok], marks_w[ok])
    size = 1
    while size < train.size + n:
        size *= 2
    c = numpy.fft.irfft(numpy.conj(numpy.fft.rfft(train, size)) * numpy.fft.rfft(on, size), size)
    k0, k1 = int(search[0] / bin_s), int(search[1] / bin_s)
    ks = numpy.arange(k0, k1)                       # a negative lag is found at the end of the wrapped array
    vals = numpy.take(c, ks, mode='wrap')
    k = ks[int(numpy.argmax(vals))]
    return int(k), c


def lag_seconds(k, bin_s):
    return k * bin_s


def main():
    args = sys.argv[1:]
    if len(args) < 2:
        print(__doc__)
        return 2
    run_folder, cap_folder = args[0], args[1]
    fps, crf, sheet_every = 15.0, 18, 0
    suffix, film_name = '', None
    no_film = '--no-film' in args          # only the capture as a WAV and its alignment (step 1 and 2)
    gain_db = -2.0                         # the track is lowered by this before the AAC (the first film without it decoded to 1.055: over full scale)
    for a in args[2:]:
        if a.startswith('--fps='):
            fps = float(a.split('=', 1)[1])
        if a.startswith('--crf='):
            crf = int(a.split('=', 1)[1])
        if a.startswith('--sheet='):
            sheet_every = int(a.split('=', 1)[1])
        if a.startswith('--suffix='):          # added to the names of the files written here (a folder is write-once)
            suffix = a.split('=', 1)[1]
        if a.startswith('--film='):            # the film's name (without .mp4); <run>_sound<suffix>.mp4 by default
            film_name = a.split('=', 1)[1]
        if a.startswith('--gain_db='):         # how far the track is lowered before it is compressed; 0: not at all
            gain_db = float(a.split('=', 1)[1])

    # ---- 1. the capture on its time line
    sr, audio, info = read_capture(cap_folder)
    seconds = audio.shape[0] / sr
    wav_path = os.path.join(cap_folder, 'loopback' + suffix + '.wav')
    if not os.path.exists(wav_path):
        write_wav(wav_path, sr, audio)
    peak = float(numpy.abs(audio).max())
    rms = float(numpy.sqrt((audio ** 2).mean()))
    print('capture: %.1f s, %d Hz, %d channels, packets %d placed one after the other (holes %d, %.2f s; not fitting %d); peak %.3f (%.1f dBFS), rms %.4f (%.1f dBFS)'
          % (seconds, sr, audio.shape[1], info['packets'], info['holes'], info['hole_samples'] / sr, info['not_fitting'], peak, 20 * numpy.log10(max(peak, 1e-9)),
             rms, 20 * numpy.log10(max(rms, 1e-9))))

    # ---- 2. where the capture's clock meets the game's
    times, levels, names = read_sounds(run_folder)
    on, bin_s = onset(audio, sr)
    k_best, c = best_offset(times, levels, on, bin_s, (-2.0, 60.0))
    offset = lag_seconds(k_best, bin_s)
    near = numpy.abs(numpy.arange(c.size) - k_best) * bin_s > 0.5
    others = c[near]
    ratio = float(c.max() / max(numpy.percentile(others, 99.9), 1e-12))
    quarters = []
    span = times.max() - times.min()
    for q in range(4):
        lo, hi = times.min() + span * q / 4, times.min() + span * (q + 1) / 4
        m = (times >= lo) & (times < hi + (1e-9 if q == 3 else 0))
        if m.sum() < 5:
            continue
        k_q, _ = best_offset(times[m], levels[m], on, bin_s, (offset - 3.0, offset + 3.0))
        quarters.append(lag_seconds(k_q, bin_s))
    drift = (quarters[-1] - quarters[0]) if len(quarters) == 4 else 0.0
    lines = ['label: [AUTO] where the loopback capture\'s clock meets the game\'s clock. Own work.',
             'sounds in the list: %d (%.2f - %.2f s of the game)' % (len(times), times.min(), times.max()),
             'offset: a sound of the game time t begins in the capture at t + %.3f s (the best agreement over the whole run)' % offset,
             'the best agreement is %.0f times the 99.9th percentile of the agreements farther than half a second from it' % ratio,
             'by quarters of the run: ' + ', '.join('%.3f' % v for v in quarters) + ' s (a steady clock: alike; the game\'s clock is one of fixed steps)',
             'drift between the first and the last quarter: %.3f s' % drift,
             'capture: %.1f s, peak %.3f, rms %.4f' % (seconds, peak, rms)]
    align_path = os.path.join(cap_folder, 'loopback_align' + suffix + '.txt')
    if not os.path.exists(align_path):
        with open(align_path, 'w', encoding='utf-8') as fh:
            fh.write('\n'.join(lines) + '\n')
    for l in lines:
        print('  ' + l)

    # ---- 3. the film
    if no_film:
        return 0
    frames_dir = os.path.join(run_folder, 'frames')
    rows = list(csv.DictReader(open(os.path.join(frames_dir, 'frames.txt'), encoding='utf-8')))
    pictures = []
    for r in rows:
        p = os.path.join(frames_dir, 'f%06d.jpg' % int(r['frame']))
        if os.path.exists(p):
            pictures.append((p, float(r['real_s']), float(r['game_s'])))
    name = os.path.basename(os.path.normpath(run_folder))
    out_path = os.path.join(run_folder, (film_name if film_name else name + '_sound' + suffix) + '.mp4')
    if os.path.exists(out_path):
        print('exists, not written again:', out_path)
        return 3
    show = []
    j = 0
    # After the result the game's clock stands still and the pictures all carry the same game time: those (the fall of
    # 断界将, the result panel) are placed by their real time instead, a place every 1/fps, as they were kept.
    frozen = [i for i, p in enumerate(pictures) if abs(p[2] - pictures[-1][2]) < 1e-6]
    first_frozen = frozen[0]
    game_pictures = pictures[:first_frozen + 1]
    g = game_pictures[0][2]
    while g <= game_pictures[-1][2] + 1e-6:
        while j + 1 < len(game_pictures) and game_pictures[j + 1][2] <= g:
            j += 1
        show.append((game_pictures[j][0], g))
        g += 1.0 / fps
    last_game_place = len(show) - 1
    nxt = pictures[first_frozen][1] + 1.0 / fps
    current = pictures[first_frozen][0]
    extra = 0
    for p, real_s, game_s in pictures[first_frozen + 1:]:
        while real_s >= nxt:
            show.append((current, None))
            extra += 1
            nxt += 1.0 / fps
        current = p
    while nxt <= pictures[-1][1]:
        show.append((current, None))
        extra += 1
        nxt += 1.0 / fps
    seconds_after_result = pictures[-1][1] - pictures[first_frozen][1]

    def load(path):
        img = cv2.imdecode(numpy.fromfile(path, dtype='uint8'), cv2.IMREAD_COLOR)
        if img is None:
            raise SystemExit('could not read ' + path)
        return img

    first = load(pictures[0][0])
    h0, w0 = first.shape[:2]
    import imageio_ffmpeg
    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    temp_wav = os.path.join(cap_folder, 'loopback_for_film' + suffix + '.wav')
    start = pictures[0][2] + offset
    need = (len(show) / fps + 0.5) * sr
    a0 = int(round(start * sr))
    piece = numpy.zeros((int(need), audio.shape[1]))
    n0 = min(piece.shape[0], max(0, audio.shape[0] - a0))
    if n0 > 0:
        piece[:n0] = audio[a0:a0 + n0]
    # Lowered before it is compressed (2026-11-30): the first film, at the Player's own level, decoded from the AAC at
    # 1.055 - over full scale (Q187_looprec_final.mp4). Two decibels down it stays under it (0.813).
    piece *= 10.0 ** (gain_db / 20.0)
    fade = int(0.02 * sr)
    piece[:fade] *= numpy.linspace(0, 1, fade)[:, None]
    piece[-fade:] *= numpy.linspace(1, 0, fade)[:, None]
    if not os.path.exists(temp_wav):
        write_wav(temp_wav, sr, piece)
    film_peak = float(numpy.abs(piece).max())
    film_rms = float(numpy.sqrt((piece ** 2).mean()))
    cmd = [ffmpeg, '-y', '-loglevel', 'error', '-f', 'rawvideo', '-pix_fmt', 'bgr24', '-s', '%dx%d' % (w0, h0), '-r', '%f' % fps, '-i', '-',
           '-i', temp_wav, '-map', '0:v', '-map', '1:a', '-c:v', 'libx264', '-preset', 'medium', '-crf', str(crf), '-pix_fmt', 'yuv420p',
           '-c:a', 'aac', '-b:a', '256k', '-shortest', '-movflags', '+faststart', out_path]
    proc = subprocess.Popen(cmd, stdin=subprocess.PIPE)
    last_path, last_img = None, None
    picked = []
    for i, (p, g_s) in enumerate(show):
        if p != last_path:
            last_img = first if p == pictures[0][0] else load(p)
            last_path = p
        try:
            proc.stdin.write(last_img.tobytes())
        except OSError:
            break
        if sheet_every > 0 and i % sheet_every == 0:
            picked.append((cv2.resize(last_img, (640, int(640 * h0 / w0)), interpolation=cv2.INTER_AREA), g_s, i))
    proc.stdin.close()
    code = proc.wait()
    if code != 0:
        print('ffmpeg exit', code)
        return 4
    meta = {
        'film': os.path.basename(out_path),
        'label': 'AUTO',
        'label_meaning': 'the scripted player\'s run, recorded by the Player itself (-bsRecord) and shown on the game\'s own clock at a constant '
                         'pace; the sound is what the Player sent to the sound card, captured by WASAPI loopback next to it. Not a person playing; '
                         'nobody has listened to it unless a note says so.',
        'pictures_kept': len(show),
        'pictures_listed': len(rows),
        'kept_a_second_of_game_time': round((len(pictures) - 1) / max(pictures[-1][2] - pictures[0][2], 1e-6), 2),
        'game_seconds': round(pictures[-1][2] - pictures[0][2], 3),
        'seconds_after_the_result_at_the_end_of_the_film': round(seconds_after_result, 2),
        'game_s_of_the_first_picture': pictures[0][2],
        'frames_per_second_of_the_film': fps,
        'picture_size': [w0, h0],
        'sound': 'loopback capture %d Hz, the packets placed one after the other; the capture\'s %.3f s is the game\'s 0; lowered by %.1f dB before the AAC (the film\'s track peaks at %.3f, rms %.4f; the Player\'s own output peaked at %.3f)' % (sr, offset, -gain_db, film_peak, film_rms, peak),
        'sound_peak': round(peak, 3), 'sound_rms': round(rms, 4),
        'sounds_in_the_list': len(times),
        'film_bytes': os.path.getsize(out_path),
    }
    with open(os.path.splitext(out_path)[0] + '.json', 'w', encoding='utf-8') as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)
    print(json.dumps(meta, ensure_ascii=False))
    if sheet_every > 0 and picked:
        tw, th = picked[0][0].shape[1], picked[0][0].shape[0]
        cols = 4
        rows_n = (len(picked) + cols - 1) // cols
        sheet = Image.new('RGB', (cols * tw + (cols - 1) * 6, rows_n * th + (rows_n - 1) * 6), (30, 30, 30))
        for i, (img, t_s, place) in enumerate(picked):
            im = Image.fromarray(cv2.cvtColor(img, cv2.COLOR_BGR2RGB))
            d = ImageDraw.Draw(im)
            d.rectangle((0, 0, 96, 16), fill=(0, 0, 0))
            label = '%.1fs' % t_s if t_s is not None else 'after the result +%.1fs' % ((place - last_game_place) / fps)
            d.text((4, 2), label, fill=(255, 220, 120))
            r, c = divmod(i, cols)
            sheet.paste(im, (c * (tw + 6), r * (th + 6)))
        sheet_path = os.path.join(run_folder, 'sheet.jpg')
        if not os.path.exists(sheet_path):
            sheet.save(sheet_path, quality=85)
            print('sheet', sheet.size, sheet_path)
    return 0


if __name__ == '__main__':
    sys.exit(main())
