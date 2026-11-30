"""Mixes the sound track of a run again outside the Player (2026-11-29, the Polish Phase).

    D:\\miniconda\\python.exe Tools\\py\\sound_mix.py <Evidence\\Folder> [--wav <out.wav>] [--video <film.mp4>]

<Folder>\\Sound\\events.txt is what a launch with -bsSound dump and a shot folder wrote: every sound the run played
(when, which take, how loud, from where) and its beds (the wind, the music, the core's hum, an open link), with the
clips as WAV next to it. The mix is made here from those: the same clips, the same levels and pans, the same fades.
It is NOT a recording of what the sound card played: it is the run's sound track rebuilt from its own list, for a
film and for measuring the mix (peaks, loudness over time) without listening. The Player pans with its own law and
stretches a clip for pitch its own way; the two are close, not the same.

With --video, a film made from the run's frames (Tools\\py\\frames_to_video.py) gets the mix for its sound: the
first frame's game time lines up with the start of the track.
"""
import glob
import json
import os
import sys
import wave

import numpy as np
from scipy.io import wavfile

RATE = 48000


def read(path):
    sr, x = wavfile.read(path)
    x = x.astype(np.float32) / 32768.0
    if x.ndim == 2:
        x = x.mean(axis=1)
    return x, sr


def resample(x, sr_to, sr_from, pitch):
    """a clip at another pitch: read at another speed (linear interpolation between samples)"""
    step = sr_from / (sr_to * pitch)
    n = int(x.size / step)
    idx = np.arange(n) * step
    i0 = np.floor(idx).astype(np.int64)
    i1 = np.minimum(i0 + 1, x.size - 1)
    f = (idx - i0).astype(np.float32)
    return (x[i0] * (1 - f) + x[i1] * f).astype(np.float32)


def pan_gains(pan):
    a = (pan + 1.0) * 0.5 * np.pi * 0.5
    return np.cos(a), np.sin(a)


def main():
    args = sys.argv[1:]
    folder = args[0]
    out_wav, video = None, None
    if '--wav' in args:
        out_wav = args[args.index('--wav') + 1]
    if '--video' in args:
        video = args[args.index('--video') + 1]
    sound = os.path.join(folder, 'Sound')
    events_path = os.path.join(sound, 'events.txt')
    if not os.path.exists(events_path):
        raise SystemExit('no events.txt in ' + sound)
    loops, duck, listener = {}, (0.45, 3.5), 0.9
    beds, sounds = [], []
    for line in open(events_path, encoding='utf-8'):
        line = line.strip()
        if not line or line.startswith('label:'):
            continue
        if line.startswith('# loop '):
            _, _, name, level = line.split()
            loops[name] = float(level)
        elif line.startswith('# duck '):
            duck = (float(line.split()[2]), float(line.split()[3]))
        elif line.startswith('# listener '):
            listener = float(line.split()[2])
        elif line.startswith('#'):
            continue
        else:
            parts = line.split()
            if len(parts) == 3:
                beds.append((float(parts[0]), parts[1], float(parts[2])))
            elif len(parts) == 6:
                sounds.append((float(parts[0]), parts[1], parts[2], float(parts[3]), float(parts[4]), float(parts[5])))
    clips = {}

    def clip(name):
        if name not in clips:
            clips[name] = read(os.path.join(sound, name + '.wav'))
        return clips[name]

    last = max([s[0] for s in sounds] + [b[0] for b in beds] + [0.0])
    # how long the beds run after the last event: until the run's end (the result) and a little after
    end = last + 4.0
    n = int(end * RATE)
    left = np.zeros(n, np.float32)
    right = np.zeros(n, np.float32)

    # ---- the beds: a level for each loop over time, from the list of what the run asked for, with the fades
    want = {name: np.zeros(n, np.float32) for name in loops}
    state = {'bed': 0.0, 'hum': 0.35, 'link': 0.0, 'wind': 0.0}

    def target(name):
        if name == 'wind_loop':
            return state['wind']
        if name == 'core_hum':
            return state['hum']
        if name == 'rift_loop':
            return state['link']
        if name == 'music_calm':
            return 1.0 if state['bed'] == 0.0 else 0.0
        if name == 'music_wave':
            return 1.0 if state['bed'] == 1.0 else 0.0
        if name == 'music_boss':
            return 1.0 if state['bed'] == 2.0 else 0.0
        return 0.0

    events = sorted(beds, key=lambda b: b[0])
    at = 0
    for i in range(0, n, RATE // 20):           # the run's asks, sampled every 50 ms
        t = i / RATE
        while at < len(events) and events[at][0] <= t:
            what, level = events[at][1], events[at][2]
            if what in state:
                state[what] = level
            at += 1
        for name in loops:
            want[name][i:i + RATE // 20] = target(name)
    for name, level in loops.items():
        x, sr = clip(name)
        x = resample(x, RATE, sr, 1.0) if sr != RATE else x
        have = np.zeros(n, np.float32)
        h = 0.0
        step = 1.0 / 20.0
        for i in range(0, n, RATE // 20):
            w = want[name][i]
            speed = 1.2 if w > h else 0.6
            h += max(-speed * step, min(speed * step, w - h))
            have[i:i + RATE // 20] = h
        ducked = np.ones(n, np.float32)
        if name.startswith('music_') or name == 'wind_loop':
            for ts, sname, _, _, _, _ in sounds:
                if sname in ('victory', 'defeat', 'boss_come', 'boss_break'):
                    a, b = int(ts * RATE), int((ts + duck[1]) * RATE)
                    ducked[a:min(b, n)] *= duck[0]
        gain = have * ducked * level * listener
        # the loop, repeated: its own length, from the first moment it is wanted
        reps = int(np.ceil(n / x.size)) + 1
        bed = np.tile(x, reps)[:n] if reps > 1 else x[:n]
        left += bed * gain
        right += bed * gain

    # ---- the sounds
    for ts, name, cname, level, pitch, pan in sounds:
        x, sr = clip(cname)
        y = resample(x, RATE, sr, pitch) if (sr != RATE or abs(pitch - 1.0) > 1e-3) else x
        i0 = int(ts * RATE)
        i1 = min(n, i0 + y.size)
        if i1 <= i0:
            continue
        gl, gr = pan_gains(pan)
        left[i0:i1] += y[:i1 - i0] * (level * gl * listener)
        right[i0:i1] += y[:i1 - i0] * (level * gr * listener)

    peak = float(max(np.abs(left).max(), np.abs(right).max()))
    rms = float(np.sqrt(np.mean((left ** 2 + right ** 2) * 0.5)))
    # loudness over time: RMS per second, in dBFS
    secs = n // RATE
    per_s = [20 * np.log10(np.sqrt(np.mean(left[i * RATE:(i + 1) * RATE] ** 2 + right[i * RATE:(i + 1) * RATE] ** 2) * 0.5) + 1e-9) for i in range(secs)]
    counts = {}
    for s in sounds:
        counts[s[1]] = counts.get(s[1], 0) + 1
    report = ['label: [AUTO] the sound track of a scripted run, mixed again from Sound/events.txt and the clips; not a capture of the sound card. NOBODY HAS LISTENED TO IT.',
              'sounds %d, clips %d, length %.1f s' % (len(sounds), len(clips), n / RATE),
              'peak %.1f dBFS, rms %.1f dBFS, loudest second %.1f dBFS, quietest second %.1f dBFS' % (20 * np.log10(peak + 1e-9), 20 * np.log10(rms + 1e-9), max(per_s), min(per_s)),
              'clipped samples (above 1.0): %d' % int(((np.abs(left) > 1) | (np.abs(right) > 1)).sum()),
              'per second dBFS: ' + ' '.join('%d' % v for v in per_s),
              'counts: ' + ' '.join('%s=%d' % kv for kv in sorted(counts.items()))]
    print('\n'.join(report))
    if out_wav:
        stereo = np.stack([left, right], axis=1)
        wavfile.write(out_wav, RATE, np.clip(stereo, -1, 1).astype(np.float32))
        with open(os.path.splitext(out_wav)[0] + '.txt', 'w', encoding='utf-8') as fh:
            fh.write('\n'.join(report) + '\n')
        print('written', out_wav)
    if video:
        # the frames' first game time: the track starts there (the mix's time is the game's)
        frames_txt = os.path.join(folder, 'frames', 'frames.txt')
        offset = 0.0
        if os.path.exists(frames_txt):
            with open(frames_txt, encoding='utf-8') as fh:
                first = fh.readline()
                for line in fh:
                    parts = line.strip().split(',')
                    if len(parts) >= 3:
                        try:
                            offset = float(parts[2])
                        except ValueError:
                            pass
                    break
        import imageio_ffmpeg
        ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
        import subprocess
        temp = os.path.join(os.environ.get('TEMP', '.'), 'bs_research', 'mix_for_video.wav')
        os.makedirs(os.path.dirname(temp), exist_ok=True)
        wavfile.write(temp, RATE, np.clip(np.stack([left, right], axis=1), -1, 1).astype(np.float32))
        out = os.path.splitext(video)[0] + '_sound.mp4'
        # The film's first picture is at `offset` of the game's clock: the track is cut to start there (the sounds list
        # is on the game's clock too, Time.time).
        cmd = [ffmpeg, '-y', '-i', video, '-i', temp, '-filter:a', 'atrim=start=%.3f,asetpts=PTS-STARTPTS' % offset,
               '-c:v', 'copy', '-c:a', 'aac', '-b:a', '192k', '-shortest', '-movflags', '+faststart', out]
        r = subprocess.run(cmd, capture_output=True, text=True)
        print('ffmpeg exit', r.returncode, 'offset', offset, '->', out)
        if r.returncode != 0:
            print(r.stderr[-1500:])
        else:
            with open(os.path.splitext(out)[0] + '.json', 'w', encoding='utf-8') as fh:
                json.dump({'label': '[AUTO] the scripted run\'s frames with its sound track mixed again outside the Player from Sound/events.txt (not a capture of the sound card); nobody has listened to it',
                           'video': os.path.basename(video), 'offset_s': offset, 'peak_dbfs': 20 * np.log10(peak + 1e-9), 'rms_dbfs': 20 * np.log10(rms + 1e-9)}, fh, ensure_ascii=False, indent=2)


if __name__ == '__main__':
    main()
