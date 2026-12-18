// The recipes of the battle's sounds, second version (2026-11-29, the Polish Phase). Pure C#: System.Math only, no
// UnityEngine, so that the same code runs in the Player (BattleSound makes the AudioClips) and in a console harness
// outside Unity (Tools\sim\soundkit), which writes every clip to a WAV and a report. Nobody has heard these by ear:
// they are judged by their spectra, their envelopes and their levels, and by the player afterwards.
//
// What changed from the first version (BattleSound.cs, 2026-11-26: a sine or two and filtered noise per sound):
//   - sounds are built in layers, the way the thing itself makes them: a crossbow's shot is the catch letting go, the
//     arm hitting its stop, the string, the air after it;
//   - strings are plucked strings (Karplus-Strong), bells and stones and sheets of metal are their modes (sums of
//     decaying partials that are not in a harmonic row), falling mechanisms clatter (clicks scattered in time);
//   - every sound that repeats has three variants, each with its own noise, not one sound with the pitch bent;
//   - each sound carries a little of the room it is in (a reverb tail baked in: different for a click, a bell, a rift);
//   - the core hums, an open link has a bed of its own, and the island has wind chimes and a music bed (plucked
//     strings over a drone) - loops, stereo.
// All of it is the project's own work: no file, nothing downloaded, nothing paid for.
using System;
using System.Collections.Generic;

namespace BeyondSight.Battle
{
    public static class SoundKit
    {
        /// <summary>A clip as samples at a peak of at most 1: `m` when mono, `l` and `r` when stereo.</summary>
        public sealed class Clip
        {
            public float[] m, l, r;
            public bool Stereo => l != null;
            public int Length => Stereo ? l.Length : m.Length;
            public float Seconds(int sr) => Length / (float)sr;
            public float[] Channel(int c) => Stereo ? (c == 0 ? l : r) : m;
        }

        public static Clip Mono(float[] x) => new Clip { m = x };
        public static Clip Stereo(float[] left, float[] right) => new Clip { l = left, r = right };

        sealed class Rng
        {
            readonly Random r;
            public Rng(int seed) { r = new Random(seed); }
            public float U => (float)(r.NextDouble() * 2.0 - 1.0);                 // -1 .. 1
            public float U01 => (float)r.NextDouble();                             // 0 .. 1
            public float Range(float a, float b) => a + (b - a) * (float)r.NextDouble();
            public int Range(int a, int b) => a + (int)(r.NextDouble() * (b - a + 1));        // a .. b, both ends in
        }

        /// <summary>How many variants each repeating sound has (the others have one).</summary>
        public const int Variants = 3;
        public static readonly HashSet<string> Variant =
            new HashSet<string> { "bolt_fire", "pierce_fire", "frost_fire", "hit_stone", "hit_metal", "hit_ice", "enemy_down", "rift_carry", "rift_arrive", "spear_land", "ui_click", "boss_step", "ui_hover" };

        // ---------------------------------------------------------------- buffers

        static int N(float seconds, int sr) => Math.Max(16, (int)Math.Round(seconds * sr));
        const float Tau = 2f * (float)Math.PI;
        static int _sr = 48000;                 // the rate what is being made now is at (Build and Music set it)

        /// <summary>White noise, eased in over 1 ms and out over 4 ms (a burst that stops mid-sample clicks).</summary>
        static float[] Noise(int n, Rng rng)
        {
            var y = new float[n];
            for (int i = 0; i < n; i++) y[i] = rng.U;
            return Fade(y, 1, 4, _sr);
        }

        /// <summary>A sine with a pitch glide and an exponential decay. (The decay is multiplied up sample by sample: an
        /// exponential for every sample made the bells and gongs the slowest things to make.)</summary>
        static float[] Tone(int sr, float hzFrom, float hzTo, float seconds, float decay, float vibHz = 0f, float vibDepth = 0f)
        {
            int n = N(seconds, sr);
            var y = new float[n];
            float phase = 0f, vib = 0f, env = 1f, fall = (float)Math.Exp(-decay / sr);
            for (int i = 0; i < n; i++)
            {
                float hz = hzFrom + (hzTo - hzFrom) * i / (float)n;
                if (vibHz > 0f) { vib += Tau * vibHz / sr; hz *= 1f + vibDepth * (float)Math.Sin(vib); }
                y[i] = (float)Math.Sin(phase) * env;
                env *= fall;
                phase += Tau * hz / sr;
            }
            return y;
        }

        /// <summary>A tone with harmonics that fall off like a saw's (1/k), for horns and small motors.</summary>
        static float[] Saw(int sr, float hzFrom, float hzTo, float seconds, float decay, int harmonics, float vibHz = 0f, float vibDepth = 0f)
        {
            int n = N(seconds, sr);
            var y = new float[n];
            float phase = 0f, vib = 0f, env = 1f, fall = (float)Math.Exp(-decay / sr);
            for (int i = 0; i < n; i++)
            {
                float hz = hzFrom + (hzTo - hzFrom) * i / (float)n;
                if (vibHz > 0f) { vib += Tau * vibHz / sr; hz *= 1f + vibDepth * (float)Math.Sin(vib); }
                float s = 0f;
                for (int k = 1; k <= harmonics && k * hz < sr * 0.45f; k++) s += (float)Math.Sin(phase * k) / k;
                y[i] = s * env;
                env *= fall;
                phase += Tau * hz / sr;
            }
            return y;
        }

        /// <summary>
        /// A plucked string (Karplus-Strong): a burst of noise in a short delay line, averaged with its neighbour each
        /// time round, which takes off the top and lets the pitch settle. `bright` is how much of the burst is kept
        /// (1 all of it), `damp` how long it rings (0.99 a second or so).
        /// </summary>
        static float[] Pluck(int sr, Rng rng, float hz, float seconds, float bright, float damp)
        {
            int n = N(seconds, sr), period = Math.Max(2, (int)Math.Round(sr / hz));
            var line = new float[period];
            float keep = 0.5f * bright + 0.5f, state = 0f;
            for (int i = 0; i < period; i++) { state += keep * (rng.U - state); line[i] = state; }
            var y = new float[n];
            int p = 0;
            for (int i = 0; i < n; i++)
            {
                int q = p + 1; if (q == period) q = 0;
                float cur = line[p], next = line[q];
                y[i] = cur;
                line[p] = damp * 0.5f * (cur + next);
                p = q;
            }
            return Fade(y, 1, 30, sr);
        }

        /// <summary>Sum of decaying partials: a bell, a stone, a sheet of metal, a block of wood. Each mode is (Hz, loudness, decay).</summary>
        static float[] Modes(int sr, float seconds, float attackMs, params (float hz, float amp, float decay)[] modes)
        {
            int n = N(seconds, sr);
            var y = new float[n];
            foreach (var m in modes)
            {
                if (m.hz >= sr * 0.45f) continue;
                float phase = 0f, env = 1f, fall = (float)Math.Exp(-m.decay / sr);
                for (int i = 0; i < n; i++)
                {
                    y[i] += m.amp * (float)Math.Sin(phase) * env;
                    env *= fall;
                    phase += Tau * m.hz / sr;
                }
            }
            return Fade(y, (int)attackMs, 20, sr);
        }

        /// <summary>A click: noise through a narrow band, gone at once. What a catch, a chip of stone, a ratchet makes.</summary>
        static float[] Click(int sr, Rng rng, float seconds, float hz, float q)
        {
            var x = BandPass(Noise(N(seconds, sr), rng), hz, hz, q, sr);
            return Shape(x, Decay(seconds, 160f, sr));
        }

        // ---------------------------------------------------------------- filters

        /// <summary>One-pole low-pass; the cut-off glides from hzFrom to hzTo. The state carries over, so no start click.</summary>
        static float[] LowPass(float[] x, float hzFrom, float hzTo, int sr)
        {
            var y = new float[x.Length];
            float state = 0f;
            for (int i = 0; i < x.Length; i++)
            {
                float hz = hzFrom + (hzTo - hzFrom) * i / (float)x.Length;
                float a = 1f - (float)Math.Exp(-Tau * hz / sr);
                state += a * (x[i] - state);
                y[i] = state;
            }
            return y;
        }

        static float[] HighPass(float[] x, float hz, int sr)
        {
            var low = LowPass(x, hz, hz, sr);
            var y = new float[x.Length];
            for (int i = 0; i < x.Length; i++) y[i] = x[i] - low[i];
            return y;
        }

        /// <summary>State-variable band-pass with a gliding centre frequency.</summary>
        static float[] BandPass(float[] x, float hzFrom, float hzTo, float q, int sr)
        {
            var y = new float[x.Length];
            float low = 0f, band = 0f;
            for (int i = 0; i < x.Length; i++)
            {
                float hz = hzFrom + (hzTo - hzFrom) * i / (float)x.Length;
                float f = 2f * (float)Math.Sin(Math.PI * Math.Min(hz, sr * 0.45f) / sr);
                float high = x[i] - low - band / q;
                band += f * high;
                low += f * band;
                y[i] = band;
            }
            return y;
        }

        // ---------------------------------------------------------------- envelopes and mixing

        /// <summary>Raises a sound from silence over its first milliseconds and drops it to silence at its end.</summary>
        static float[] Fade(float[] x, int inMs, int outMs, int sr)
        {
            int a = Math.Min(x.Length / 2, inMs * sr / 1000), r = Math.Min(x.Length / 2, outMs * sr / 1000);
            var y = new float[x.Length];
            for (int i = 0; i < x.Length; i++)
            {
                float g = 1f;
                if (a > 0 && i < a) g = i / (float)a;
                if (r > 0 && i >= x.Length - r) g = (x.Length - 1 - i) / (float)r;
                y[i] = x[i] * g;
            }
            return y;
        }

        static float[] Decay(float seconds, float decay, int sr, float attackMs = 0f)
        {
            int n = N(seconds, sr);
            var y = new float[n];
            for (int i = 0; i < n; i++) y[i] = (float)Math.Exp(-decay * i / sr);
            return Fade(y, (int)attackMs, 10, sr);
        }

        /// <summary>An envelope that swells from nothing to 1: the reverse of Decay.</summary>
        static float[] Swell(float seconds, float rate, int sr) => Reverse(Decay(seconds, rate, sr));

        static float[] Shape(float[] x, float[] env)
        {
            var y = new float[env.Length];
            for (int i = 0; i < y.Length; i++) y[i] = (i < x.Length ? x[i] : 0f) * env[i];
            return y;
        }

        static float[] Gain(float[] x, float g)
        {
            var y = new float[x.Length];
            for (int i = 0; i < x.Length; i++) y[i] = x[i] * g;
            return y;
        }

        /// <summary>Lays tracks one after another: each entry is (track, gain, start in seconds).</summary>
        static float[] Lay(int sr, params (float[] track, float gain, float at)[] tracks)
        {
            int length = 0;
            foreach (var t in tracks) length = Math.Max(length, (int)Math.Ceiling(t.at * sr) + t.track.Length);
            var y = new float[length];
            foreach (var t in tracks)
            {
                int start = (int)Math.Round(t.at * sr);
                for (int i = 0; i < t.track.Length && start + i < length; i++) y[start + i] += t.track[i] * t.gain;
            }
            return y;
        }

        /// <summary>Scales a buffer so that its loudest sample is `peak`.</summary>
        public static float[] Peak(float[] x, float peak = 1f)
        {
            float top = 1e-6f;
            for (int i = 0; i < x.Length; i++) top = Math.Max(top, Math.Abs(x[i]));
            return Gain(x, peak / top);
        }

        static float[] Reverse(float[] x)
        {
            var y = new float[x.Length];
            for (int i = 0; i < x.Length; i++) y[x.Length - 1 - i] = x[i];
            return y;
        }

        /// <summary>Soft clipping: rounds the top of a wave off, as a struck thing does. `drive` 2 is a little, 4 a lot.</summary>
        static float[] Sat(float[] x, float drive)
        {
            x = Peak(x, 1f);                    // the driven wave comes out at a peak of 1 whatever went in: Lay's gains set the level
            var y = new float[x.Length];
            float k = 1f / (float)Math.Tanh(drive);
            for (int i = 0; i < x.Length; i++) y[i] = k * (float)Math.Tanh(x[i] * drive);
            return y;
        }

        // ---------------------------------------------------------------- the room

        /// <summary>
        /// A room round a dry sound: four combs with a low-pass in their loops and two allpasses after them (a small
        /// Schroeder reverb), the delays of the right channel a per cent longer than the left's. `wet` is how much of
        /// the room is heard against the dry sound, `size` scales the delays (1 is a hall of stone), `dampHz` where the
        /// room stops hearing high things, `tail` seconds to silence. The dry sound keeps its place; the tail is added.
        /// </summary>
        static float[] Reverb(int sr, float[] dry, float wet, float size, float dampHz, float tail)
        {
            int pre = N(0.012f, sr), n = dry.Length, total = pre + n + N(tail, sr);
            float[] x = new float[total];
            Array.Copy(dry, 0, x, pre, n);
            var room = new float[total];
            int[] delays = { 297, 371, 411, 437 };
            float fb = (float)Math.Pow(10, -3 * 0.04 * size / tail);
            foreach (int d in delays)
            {
                int len = Math.Max(4, (int)(d * size * sr / 10000));
                var line = new float[len];
                int pos = 0;
                float lp = 0f, a = 1f - (float)Math.Exp(-Tau * dampHz / sr);
                for (int i = 0; i < total; i++)
                {
                    float read = line[pos];
                    lp += a * (read - lp);
                    room[i] += read * 0.25f;
                    line[pos] = x[i] + fb * lp;
                    pos = (pos + 1) % len;
                }
            }
            // Two allpasses in series: they smear the tail without colouring it.
            foreach (int ms in new[] { 50, 17 })
            {
                int len = Math.Max(2, (int)(ms * size * sr / 10000)), pos = 0;
                var line = new float[len];
                for (int i = 0; i < total; i++)
                {
                    float buf = line[pos], v = room[i] + 0.7f * buf;
                    line[pos] = v;
                    room[i] = buf - 0.7f * v;
                    pos = (pos + 1) % len;
                }
            }
            float g = 0.5f * wet;
            var y = new float[total];
            for (int i = 0; i < total; i++) y[i] = x[i] * (1f - 0.5f * wet) + room[i] * g * 2.2f;
            return y;
        }

        static Clip Room(float[] dry, int sr, float wet, float size, float dampHz, float tail, int outMs = 40) => Mono(Fade(Peak(Reverb(sr, dry, wet, size, dampHz, tail), 0.92f), 0, outMs, sr));

        /// <summary>Clicks scattered over a stretch of time: chips of stone, parts of a mechanism letting go.</summary>
        static (float[], float) Clatter(int sr, Rng rng, int count, float from, float to, float hzLow, float hzHigh, float loud)
        {
            var tracks = new List<(float[], float, float)>();
            for (int i = 0; i < count; i++)
            {
                float at = rng.Range(from, to);
                float k = 1f - 0.75f * (at - from) / Math.Max(0.001f, to - from);            // quieter as they settle
                tracks.Add((Click(sr, rng, rng.Range(0.006f, 0.016f), rng.Range(hzLow, hzHigh), rng.Range(4f, 9f)), loud * k, at));
            }
            var laid = Lay(sr, tracks.ToArray());
            return (laid, to + 0.03f);
        }

        /// <summary>Lays `extra` (already placed in time) onto `y`, which is made longer if it needs to be.</summary>
        static float[] Over(float[] y, float[] extra)
        {
            int n = Math.Max(y.Length, extra.Length);
            var z = new float[n];
            Array.Copy(y, z, y.Length);
            for (int i = 0; i < extra.Length; i++) z[i] += extra[i];
            return z;
        }

        static float Jitter(Rng rng, float amount) => 1f + amount * rng.U;

        // ---------------------------------------------------------------- the three weapons

        /// <summary>震弩: the catch lets go (a dry clack), the arm hits its stop (a thump), the string (a short bright twang), the pawl's two clicks, air.</summary>
        public static Clip BoltFire(int sr, int v)
        {
            var rng = new Rng(101 + v * 17);
            float f = Jitter(rng, 0.05f);
            float[] y = Lay(sr,
                (Modes(sr, .17f, 1f, (810f, .34f, 24f), (1360f, .18f, 36f)), .55f, .036f),
                (Click(sr, rng, 0.012f, 3300f * f, 1.3f), 0.7f, 0f),
                (Sat(Tone(sr, 124f * f, 56f, 0.13f, 26f), 2.2f), 0.9f, 0f),
                (Pluck(sr, rng, 152f * f, 0.24f, 0.85f, 0.9935f), 0.5f, 0.003f),
                (Shape(LowPass(Noise(N(0.08f, sr), rng), 5200f, 900f, sr), Decay(0.08f, 38f, sr)), 0.35f, 0f),
                (Click(sr, rng, 0.006f, 4300f, 6f), 0.13f, 0.027f),
                (Click(sr, rng, 0.006f, 3700f, 6f), 0.10f, 0.05f));
            return Room(y, sr, 0.10f, 0.8f, 5200f, 0.22f);
        }

        /// <summary>贯甲弩: the great string, the stock kicking back, the bolt tearing the air, a thin whistle.</summary>
        public static Clip PierceFire(int sr, int v)
        {
            var rng = new Rng(211 + v * 17);
            float f = Jitter(rng, 0.04f);
            float[] y = Lay(sr,
                (Tone(sr, 1840f, 450f, .15f, 18f), .27f, .02f),
                (Pluck(sr, rng, 78f * f, 0.42f, 0.55f, 0.9965f), 0.9f, 0f),
                (Pluck(sr, rng, 157f * f, 0.20f, 0.8f, 0.994f), 0.35f, 0f),
                (Sat(Tone(sr, 96f * f, 46f, 0.18f, 22f), 2.4f), 0.9f, 0f),
                (Click(sr, rng, 0.01f, 2600f, 1.2f), 0.5f, 0f),
                (Shape(BandPass(Noise(N(0.17f, sr), rng), 700f, 2700f, 1.2f, sr), Decay(0.17f, 20f, sr, 5f)), 0.55f, 0.006f),
                (Tone(sr, 2700f * f, 2250f * f, 0.06f, 55f), 0.2f, 0.004f));
            return Room(y, sr, 0.12f, 0.9f, 5600f, 0.3f);
        }

        /// <summary>掌霜仪: a snap of ice, a breath of cold air, a glass note.</summary>
        public static Clip FrostFire(int sr, int v)
        {
            var rng = new Rng(311 + v * 17);
            float f = Jitter(rng, 0.05f);
            float[] y = Lay(sr,
                (Modes(sr, .48f, 8f, (880f, .34f, 7f), (1320f, .24f, 9f)), .6f, .044f),
                (Click(sr, rng, 0.005f, 5600f * f, 3f), 0.8f, 0f),
                (Shape(BandPass(Noise(N(0.32f, sr), rng), 3400f, 7800f, 0.9f, sr), Decay(0.32f, 11f, sr, 7f)), 0.4f, 0f),
                (Modes(sr, 0.34f, 2f, (2650f * f, 0.4f, 13f), (3980f * f, 0.28f, 16f), (5310f * f, 0.18f, 21f)), 0.75f, 0.01f),
                (Shape(LowPass(Noise(N(0.22f, sr), rng), 1100f, 500f, sr), Decay(0.22f, 14f, sr, 12f)), 0.22f, 0f));
            return Room(y, sr, 0.18f, 1.0f, 7000f, 0.4f);
        }

        /// <summary>The three wind-ups (the third of a second before the shot): the ballista's ratchet and creak, the frost instrument's glass filling with light, the bolt tower's prime.</summary>
        public static Clip PierceWind(int sr)
        {
            var rng = new Rng(411);
            var tracks = new List<(float[], float, float)>();
            for (int i = 0; i < 6; i++) tracks.Add((Click(sr, rng, 0.007f, 2300f + 140f * i, 7f), 0.28f + 0.03f * i, 0.02f + 0.062f * i));
            float[] creak = BandPass(Noise(N(0.40f, sr), rng), 320f, 980f, 4f, sr);
            for (int i = 0; i < creak.Length; i++) creak[i] *= 0.6f + 0.4f * (float)Math.Sin(Tau * 31 * i / sr);
            tracks.Add((Shape(creak, Swell(0.40f, 4f, sr)), 0.4f, 0f));
            tracks.Add((Tone(sr, 210f, 330f, 0.40f, 0.5f), 0.10f, 0f));
            return Room(Lay(sr, tracks.ToArray()), sr, 0.06f, 0.8f, 5000f, 0.12f, 25);
        }

        public static Clip FrostWind(int sr)
        {
            var rng = new Rng(412);
            float[] air = Shape(HighPass(Noise(N(0.36f, sr), rng), 4200f, sr), Swell(0.36f, 5f, sr));
            float[] glass = Tone(sr, 1568f, 2093f, 0.36f, 0.4f, 15f, 0.012f);
            float[] y = Lay(sr, (air, 0.5f, 0f), (glass, 0.3f, 0f), (Tone(sr, 3136f, 4186f, 0.36f, 0.8f, 11f, 0.01f), 0.12f, 0f));
            return Room(y, sr, 0.14f, 1.0f, 8000f, 0.3f, 30);
        }

        public static Clip BoltWind(int sr)
        {
            var rng = new Rng(413);
            float[] y = Lay(sr,
                (Saw(sr, 92f, 150f, 0.26f, 1.2f, 5), 0.22f, 0f),
                (Click(sr, rng, 0.006f, 3600f, 6f), 0.3f, 0f),
                (Click(sr, rng, 0.006f, 2900f, 6f), 0.24f, 0.17f),
                (Shape(LowPass(Noise(N(0.12f, sr), rng), 2400f, 900f, sr), Decay(0.12f, 30f, sr)), 0.2f, 0.17f));
            return Room(y, sr, 0.06f, 0.8f, 5000f, 0.1f, 25);
        }

        // ---------------------------------------------------------------- impacts

        /// <summary>The bolt's head coming down on the paved forecourt: a boom, a crack, the stone's own notes, chips of it, dust.</summary>
        public static Clip HitStone(int sr, int v)
        {
            var rng = new Rng(511 + v * 17);
            float f = Jitter(rng, 0.07f);
            var clatter = Clatter(sr, rng, rng.Range(9, 13), 0.035f, 0.30f, 1200f, 5200f, 0.34f);
            float[] y = Lay(sr,
                (Sat(Tone(sr, 84f * f, 48f, 0.17f, 15f), 2.2f), 0.6f, 0f),
                (Click(sr, rng, 0.03f, 2200f, 0.8f), 0.8f, 0f),
                (Shape(HighPass(Noise(N(0.02f, sr), rng), 3000f, sr), Decay(0.02f, 90f, sr)), 0.3f, 0f),
                (Modes(sr, 0.22f, 0.5f, (196f * f, 0.5f, 11f), (311f * f, 0.35f, 14f), (457f * f, 0.25f, 19f)), 0.6f, 0f),
                (Shape(LowPass(Noise(N(0.2f, sr), rng), 760f, 300f, sr), Decay(0.2f, 14f, sr, 4f)), 0.3f, 0.01f));
            y = Over(y, clatter.Item1);
            return Room(y, sr, 0.14f, 1.0f, 4500f, 0.35f);
        }

        /// <summary>The ballista's bolt through a sheet of armour: a punch, a crunch, the metal ringing in notes of its own, a knock under them.</summary>
        public static Clip HitMetal(int sr, int v)
        {
            var rng = new Rng(611 + v * 17);
            float f = Jitter(rng, 0.06f);
            float[] y = Lay(sr,
                (Sat(Tone(sr, 162f * f, 94f, 0.09f, 30f), 2.2f), 0.8f, 0f),
                (Shape(BandPass(Noise(N(0.036f, sr), rng), 2900f, 2400f, 1.0f, sr), Decay(0.036f, 70f, sr)), 0.65f, 0f),
                (Click(sr, rng, 0.006f, 5200f, 2.5f), 0.4f, 0f),
                (Modes(sr, 0.26f, 0.3f, (1230f * f, 0.5f, 7.5f), (1917f * f, 0.4f, 10f), (2743f * f, 0.35f, 13f), (3571f * f, 0.3f, 17f), (4620f * f, 0.2f, 24f)), 0.7f, 0f),
                (Tone(sr, 243f * f, 150f, 0.05f, 50f), 0.4f, 0f));
            return Room(y, sr, 0.12f, 0.9f, 6500f, 0.3f);
        }

        /// <summary>Frost taking hold: a crisp snap, a shower of small crystals, cold air.</summary>
        public static Clip HitIce(int sr, int v)
        {
            var rng = new Rng(711 + v * 17);
            var modes = new List<(float, float, float)>();
            int count = rng.Range(6, 9);
            for (int i = 0; i < count; i++) modes.Add((rng.Range(3200f, 9200f), rng.Range(0.12f, 0.3f), rng.Range(6f, 20f)));
            float[] y = Lay(sr,
                (Click(sr, rng, 0.005f, 6400f, 2.5f), 0.7f, 0f),
                (Shape(BandPass(Noise(N(0.24f, sr), rng), 2600f, 6200f, 1.0f, sr), Decay(0.24f, 10f, sr, 3f)), 0.26f, 0f),
                (Modes(sr, 0.3f, 1.5f, modes.ToArray()), 0.75f, 0.004f));
            return Room(y, sr, 0.2f, 1.1f, 9000f, 0.45f);
        }

        // ---------------------------------------------------------------- units and guards

        /// <summary>A mechanism giving out: its motor running down, parts letting go, a last fall.</summary>
        public static Clip EnemyDown(int sr, int v)
        {
            var rng = new Rng(811 + v * 17);
            float f = Jitter(rng, 0.12f);
            var clatter = Clatter(sr, rng, rng.Range(7, 11), 0.03f, 0.27f, 900f, 3800f, 0.42f);
            float[] motor = Saw(sr, 830f * f, 170f * f, 0.32f, 7f, 3, 23f, 0.06f);
            float[] y = Lay(sr, (motor, 0.55f, 0f), (Sat(Tone(sr, 150f, 84f, 0.09f, 34f), 1.8f), 0.4f, 0.24f),
                (Shape(LowPass(Noise(N(0.2f, sr), rng), 1500f, 400f, sr), Decay(0.2f, 12f, sr, 6f)), 0.25f, 0.05f));
            y = Over(y, clatter.Item1);
            return Room(y, sr, 0.10f, 0.9f, 4200f, 0.3f);
        }

        /// <summary>A spear biting into a guard's plinth: a knock on wood and stone, a short rattle of the shaft.</summary>
        public static Clip GuardHurt(int sr)
        {
            var rng = new Rng(821);
            float[] y = Lay(sr,
                (Sat(Tone(sr, 390f, 250f, 0.06f, 38f), 1.8f), 0.7f, 0f),
                (Click(sr, rng, 0.02f, 1500f, 2.5f), 0.45f, 0f),
                (Modes(sr, 0.12f, 0.5f, (640f, 0.3f, 26f), (1080f, 0.2f, 30f)), 0.4f, 0f));
            return Room(y, sr, 0.08f, 0.8f, 4500f, 0.2f);
        }

        /// <summary>A guard felled: the crack of its plinth, stone tumbling down the steps, its bronze bell rung once as it goes.</summary>
        public static Clip GuardLost(int sr)
        {
            var rng = new Rng(822);
            var clatter = Clatter(sr, rng, 14, 0.04f, 0.55f, 700f, 4200f, 0.4f);
            float[] y = Lay(sr,
                (Sat(Tone(sr, 72f, 38f, 0.5f, 7f), 2.6f), 1.0f, 0f),
                (Click(sr, rng, 0.03f, 1900f, 0.9f), 0.7f, 0f),
                (Shape(LowPass(Noise(N(0.5f, sr), rng), 2300f, 380f, sr), Decay(0.5f, 6f, sr, 4f)), 0.6f, 0f),
                (Modes(sr, 0.9f, 2f, (523f, 0.16f, 2.2f), (784f, 0.12f, 2.8f), (1244f, 0.07f, 3.6f)), 0.8f, 0.06f));
            y = Over(y, clatter.Item1);
            return Room(y, sr, 0.24f, 1.2f, 5000f, 0.8f);
        }

        /// <summary>The spearman's spear let go: a breath of air falling in pitch, a thin whistle under it.</summary>
        public static Clip SpearThrow(int sr)
        {
            var rng = new Rng(823);
            float[] y = Lay(sr,
                (Shape(BandPass(Noise(N(0.22f, sr), rng), 2700f, 900f, 1.6f, sr), Decay(0.22f, 6f, sr, 10f)), 0.8f, 0f),
                (Tone(sr, 1900f, 1250f, 0.18f, 9f), 0.18f, 0.01f),
                (Click(sr, rng, 0.008f, 1400f, 3f), 0.2f, 0f));
            return Room(y, sr, 0.08f, 0.8f, 5000f, 0.2f);
        }

        public static Clip SpearLand(int sr, int v)
        {
            var rng = new Rng(824 + v * 17);
            float f = Jitter(rng, 0.08f);
            float[] y = Lay(sr,
                (Sat(Tone(sr, 192f * f, 118f, 0.09f, 32f), 2f), 0.9f, 0f),
                (Click(sr, rng, 0.035f, 2100f, 5f), 0.7f, 0f),
                (Click(sr, rng, 0.03f, 1500f, 6f), 0.35f, 0.055f),
                (Modes(sr, 0.14f, 0.5f, (640f * f, 0.25f, 20f), (1070f * f, 0.15f, 26f)), 0.5f, 0f));
            return Room(y, sr, 0.08f, 0.8f, 4500f, 0.2f);
        }

        // ---------------------------------------------------------------- the core

        /// <summary>The core struck: a great bell with the thump of the blow under it.</summary>
        public static Clip CoreHit(int sr)
        {
            var rng = new Rng(831);
            float[] y = Lay(sr,
                (Sat(Tone(sr, 54f, 44f, 0.5f, 7f), 2.4f), 0.7f, 0f),
                (Click(sr, rng, 0.02f, 2400f, 1.5f), 0.4f, 0f),
                (Modes(sr, 2.4f, 1f, (98f, 1.0f, 1.5f), (98.6f, 0.5f, 1.5f), (147f, 0.7f, 1.8f), (196f, 0.5f, 2.1f), (294f, 0.4f, 2.6f),
                    (392f, 0.3f, 3.1f), (494f, 0.2f, 3.6f), (784f, 0.12f, 4.6f), (1176f, 0.06f, 5.5f)), 1.0f, 0f));
            return Room(y, sr, 0.3f, 1.5f, 6000f, 1.4f);
        }

        /// <summary>
        /// The core has lost half or three quarters of its life (2026-11-30): one stroke of a lower bell, so that it is
        /// neither the bell of every blow (CoreHit) nor the horn of the Boss. Played once at each of those two lines.
        /// </summary>
        public static Clip CoreAlarm(int sr)
        {
            var rng = new Rng(835);
            float[] y = Lay(sr,
                (Sat(Tone(sr, 44f, 36f, 0.5f, 6f), 2.0f), 0.5f, 0f),
                (Click(sr, rng, 0.02f, 1800f, 1.5f), 0.3f, 0f),
                (Modes(sr, 2.6f, 1f, (130.8f, 1.0f, 1.9f), (196f, 0.6f, 2.3f), (261.6f, 0.45f, 2.8f), (392f, 0.25f, 3.4f), (523f, 0.12f, 4.4f)), 1.0f, 0f));
            return Room(y, sr, 0.3f, 1.4f, 5000f, 1.5f);
        }

        /// <summary>The core drawing a breath: a glass tone rising to the release, air under it.</summary>
        public static Clip CoreCharge(int sr)
        {
            var rng = new Rng(832);
            float[] y = Lay(sr,
                (Tone(sr, 560f, 1120f, 0.62f, 0.4f, 5f, 0.012f), 0.6f, 0f),
                (Tone(sr, 840f, 1680f, 0.62f, 0.5f, 5f, 0.012f), 0.22f, 0f),
                (Shape(BandPass(Noise(N(0.62f, sr), rng), 1200f, 3800f, 3f, sr), Swell(0.62f, 3f, sr)), 0.22f, 0f));
            return Room(y, sr, 0.2f, 1.2f, 8000f, 0.6f, 30);
        }

        /// <summary>The core's bolt let go: a bright falling tone over a soft thump, a sparkle above.</summary>
        public static Clip CoreShot(int sr)
        {
            var rng = new Rng(833);
            float[] y = Lay(sr,
                (Tone(sr, 3200f, 900f, 0.15f, 8f), 0.6f, 0f),
                (Tone(sr, 4800f, 1350f, 0.11f, 12f), 0.25f, 0f),
                (Sat(Tone(sr, 240f, 150f, 0.10f, 30f), 2f), 0.5f, 0f),
                (Modes(sr, 0.2f, 1f, (4186f, 0.1f, 14f), (5274f, 0.07f, 18f), (6272f, 0.05f, 22f)), 0.6f, 0f));
            return Room(y, sr, 0.2f, 1.2f, 9000f, 0.5f);
        }

        /// <summary>The core turning over, a loop: two low tones a fraction apart so that they beat, a glass overtone that comes and goes. Stereo.</summary>
        public static Clip CoreHum(int sr)
        {
            int n = N(6f, sr);
            var l = new float[n]; var r = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr, slow = 0.5f + 0.5f * (float)Math.Sin(Tau * i / n * 2);
                float common = 0.5f * (float)Math.Sin(Tau * 55f * t) + 0.16f * (float)Math.Sin(Tau * 110f * t) + 0.06f * (float)Math.Sin(Tau * 165f * t);
                float glass = 0.03f * slow * (float)Math.Sin(Tau * 1320f * t);
                l[i] = common + 0.5f * (float)Math.Sin(Tau * 55.5f * t) + glass;
                r[i] = common + 0.5f * (float)Math.Sin(Tau * 54.5f * t) + 0.03f * slow * (float)Math.Sin(Tau * 1317.5f * t);
            }
            var rng = new Rng(834);
            float[] breath = LowPass(Noise(n, rng), 300f, 300f, sr);
            for (int i = 0; i < n; i++) { l[i] += 0.05f * breath[i]; r[i] += 0.05f * breath[(i + n / 2) % n]; }
            return Stereo(Loop(Peak(l, 0.5f)), Loop(Peak(r, 0.5f)));
        }

        /// <summary>Makes a buffer loop without a step: its last half second is blended into its first.</summary>
        static float[] Loop(float[] x)
        {
            int blend = Math.Min(x.Length / 4, N(0.5f, _sr));
            for (int i = 0; i < blend; i++)
            {
                float w = 1f - i / (float)blend;
                x[i] = x[i] * (1f - w) + x[x.Length - blend + i] * w;
            }
            var y = new float[x.Length - blend];
            Array.Copy(x, y, y.Length);
            return y;
        }

        // ---------------------------------------------------------------- the rift

        /// <summary>A link opening: a shimmer that rises, air swelling under it.</summary>
        public static Clip RiftOpen(int sr)
        {
            var rng = new Rng(841);
            float[] y = Lay(sr,
                (Tone(sr, 320f, 1280f, 0.5f, 5f, 6f, 0.03f), 0.6f, 0f),
                (Shape(BandPass(Noise(N(0.5f, sr), rng), 1200f, 5200f, 4f, sr), Swell(0.5f, 4f, sr)), 0.4f, 0f),
                (Modes(sr, 0.5f, 60f, (2093f, 0.1f, 6f), (3136f, 0.07f, 8f)), 0.7f, 0.05f));
            return Room(y, sr, 0.3f, 1.3f, 9000f, 0.8f);
        }

        /// <summary>A unit taken into a link: a rush of air upwards, a scrape of glass, a zip.</summary>
        public static Clip RiftCarry(int sr, int v)
        {
            var rng = new Rng(842 + v * 17);
            float f = Jitter(rng, 0.08f);
            float[] y = Lay(sr,
                (Shape(BandPass(Noise(N(0.34f, sr), rng), 600f, 3600f * f, 1.8f, sr), Decay(0.34f, 5f, sr, 20f)), 0.8f, 0f),
                (Reverse(Tone(sr, 160f, 690f, .26f, 9f)), .42f, .01f),
                (Tone(sr, 520f * f, 1080f * f, 0.24f, 10f), 0.3f, 0f),
                (Tone(sr, 900f * f, 2400f * f, 0.13f, 12f), 0.2f, 0.04f));
            return Room(y, sr, 0.2f, 1.2f, 8000f, 0.5f);
        }

        /// <summary>A unit let out of the exit: a puff that swells and is gone, the carry's rising glass note returned falling.</summary>
        public static Clip RiftArrive(int sr, int v)
        {
            var rng = new Rng(843 + v * 17);
            float f = Jitter(rng, 0.08f);
            float[] y = Lay(sr,
                (Shape(BandPass(Noise(N(0.28f, sr), rng), 900f, 3300f, 1.8f, sr), Reverse(Decay(0.28f, 5f, sr))), 0.7f, 0f),
                (Tone(sr, 1080f * f, 520f * f, 0.22f, 10f), 0.3f, 0f));
            return Room(y, sr, 0.2f, 1.2f, 8000f, 0.5f);
        }

        public static Clip RiftClose(int sr)
        {
            var rng = new Rng(844);
            float[] y = Lay(sr,
                (Tone(sr, 1100f, 440f, 0.32f, 10f), 0.6f, 0f),
                (Shape(BandPass(Noise(N(0.22f, sr), rng), 3000f, 900f, 2f, sr), Decay(0.22f, 9f, sr, 4f)), 0.35f, 0f));
            return Room(y, sr, 0.24f, 1.2f, 7000f, 0.6f);
        }

        /// <summary>While a link is open: a bed of air and two high tones a fraction apart. Stereo, a loop.</summary>
        public static Clip RiftLoop(int sr)
        {
            int n = N(4f, sr);
            var rng = new Rng(845);
            float[] a = HighPass(Noise(n, rng), 2600f, sr), b = HighPass(Noise(n, new Rng(846)), 2600f, sr);
            var l = new float[n]; var r = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr, ph = Tau * i / n;
                l[i] = 0.3f * a[i] * (0.6f + 0.4f * (float)Math.Sin(ph)) + 0.08f * (float)Math.Sin(Tau * 1046f * t) + 0.06f * (float)Math.Sin(Tau * 220f * t);
                r[i] = 0.3f * b[i] * (0.6f + 0.4f * (float)Math.Sin(ph + 2f)) + 0.08f * (float)Math.Sin(Tau * 1049f * t) + 0.06f * (float)Math.Sin(Tau * 220.5f * t);
            }
            return Stereo(Loop(Peak(l, 0.4f)), Loop(Peak(r, 0.4f)));
        }

        // ---------------------------------------------------------------- 断界将

        public static Clip BossSlam(int sr)
        {
            var rng = new Rng(851);
            var clatter = Clatter(sr, rng, 10, 0.05f, 0.42f, 900f, 4800f, 0.3f);
            float[] y = Lay(sr,
                (Sat(Tone(sr, 66f, 30f, 0.7f, 5.5f), 2.8f), 1.0f, 0f),
                (Shape(LowPass(Noise(N(0.4f, sr), rng), 3200f, 280f, sr), Decay(0.4f, 7f, sr)), 0.8f, 0f),
                (Click(sr, rng, 0.08f, 2600f, 4f), 0.5f, 0f),
                (Modes(sr, 0.8f, 1f, (523f, 0.25f, 1.7f), (1318f, 0.12f, 2.4f), (2093f, 0.06f, 3.2f)), 1.0f, 0.01f));
            y = Over(y, clatter.Item1);
            return Room(y, sr, 0.3f, 1.5f, 5000f, 1.2f);
        }

        /// <summary>
        /// One step of 断界将 (2026-11-30): the thud of a great weight set down on stone - a low tone that drops, the
        /// scuff of the foot, a short ring of the machine's bronze - and nothing of the slam's crash. Three takes,
        /// each a little lower or higher.
        /// </summary>
        public static Clip BossStep(int sr, int v)
        {
            var rng = new Rng(860 + v);
            float f = 58f + 7f * v;
            float[] y = Lay(sr,
                (Sat(Tone(sr, f, f * 0.62f, 0.26f, 3.2f), 2.2f), 1.0f, 0f),
                (Shape(LowPass(Noise(N(0.10f, sr), rng), 1800f, 240f, sr), Decay(0.10f, 9f, sr)), 0.55f, 0.01f),
                (Modes(sr, 0.5f, 160f, (147f, 0.35f, 2.4f), (233f, 0.2f, 3.0f), (466f, 0.08f, 3.8f)), 0.5f, 0.012f));
            return Room(y, sr, 0.22f, 1.1f, 5000f, 0.7f);
        }

        public static Clip ShieldUp(int sr)
        {
            var rng = new Rng(852);
            float[] y = Lay(sr,
                (Shape(HighPass(Noise(N(0.6f, sr), rng), 3800f, sr), Swell(0.6f, 3.5f, sr)), 0.45f, 0f),
                (Tone(sr, 392f, 784f, 0.6f, 0.5f, 6f, 0.01f), 0.4f, 0f),
                (Modes(sr, 0.8f, 200f, (1175f, 0.2f, 3f), (1568f, 0.15f, 3.4f), (2349f, 0.08f, 4f)), 0.8f, 0.1f));
            return Room(y, sr, 0.26f, 1.3f, 9000f, 0.8f);
        }

        public static Clip ShieldDown(int sr)
        {
            var rng = new Rng(853);
            var modes = new List<(float, float, float)>();
            for (int i = 0; i < 10; i++) modes.Add((rng.Range(1800f, 7800f), rng.Range(0.15f, 0.35f), rng.Range(5f, 12f)));
            float[] y = Lay(sr,
                (Click(sr, rng, 0.012f, 4200f, 1.2f), 0.8f, 0f),
                (Shape(HighPass(Noise(N(0.5f, sr), rng), 3000f, sr), Decay(0.5f, 7f, sr, 2f)), 0.5f, 0f),
                (Tone(sr, 1568f, 392f, 0.5f, 5f), 0.3f, 0f),
                (Modes(sr, 0.6f, 1f, modes.ToArray()), 0.6f, 0.01f));
            return Room(y, sr, 0.26f, 1.3f, 9000f, 0.8f);
        }

        /// <summary>The Boss in its rage: a low growl with a tremolo, a drum under it.</summary>
        public static Clip BossRage(int sr)
        {
            var rng = new Rng(854);
            float[] growl = Saw(sr, 58f, 52f, 1.3f, 1.2f, 7, 9f, 0.25f);
            float[] y = Lay(sr, (growl, 0.6f, 0f),
                (Sat(Tone(sr, 92f, 48f, 0.26f, 11f), 2.6f), 0.8f, 0f), (Sat(Tone(sr, 92f, 48f, 0.26f, 11f), 2.6f), 0.8f, 0.42f),
                (Sat(Tone(sr, 104f, 50f, 0.3f, 10f), 2.6f), 0.9f, 0.84f),
                (Shape(BandPass(Noise(N(0.5f, sr), rng), 700f, 2400f, 1.5f, sr), Decay(0.5f, 5f, sr, 40f)), 0.3f, 0.84f));
            return Room(y, sr, 0.24f, 1.4f, 4500f, 0.9f);
        }

        // ---------------------------------------------------------------- the interface

        /// <summary>A wooden tick: what a lacquered key gives.</summary>
        public static Clip UiClick(int sr, int v)
        {
            var rng = new Rng(861 + v * 17);
            float f = Jitter(rng, 0.06f);
            float[] y = Lay(sr, (Modes(sr, 0.05f, 0.3f, (880f * f, 0.6f, 90f), (1320f * f, 0.3f, 110f), (1980f * f, 0.2f, 150f)), 0.9f, 0f),
                (Click(sr, rng, 0.002f, 3400f, 1.5f), 0.3f, 0f));
            return Room(y, sr, 0.06f, 0.6f, 6000f, 0.1f);
        }

        /// <summary>
        /// The pointer coming onto a card (2026-11-30): a dry, very short tick, quiet on purpose - it is heard many
        /// times and must not become the loudest thing in the interface. Three takes.
        /// </summary>
        public static Clip UiHover(int sr, int v)
        {
            var rng = new Rng(875 + v * 13);
            float[] y = Lay(sr, (Click(sr, rng, 0.002f, 2600f + 400f * v, 2.5f), 1.0f, 0f),
                (Modes(sr, 0.03f, 0.2f, (1760f + 110f * v, 0.5f, 50f), (2640f + 160f * v, 0.25f, 70f)), 0.5f, 0f));
            return Room(y, sr, 0.03f, 0.4f, 7000f, 0.05f);
        }

        /// <summary>A guard set down on its pad: a block of wood struck, then two plucked strings a fifth apart.</summary>
        public static Clip UiPlace(int sr)
        {
            var rng = new Rng(862);
            float[] y = Lay(sr,
                (Sat(Tone(sr, 222f, 150f, 0.09f, 28f), 2f), 0.9f, 0f),
                (Click(sr, rng, 0.008f, 1800f, 3f), 0.3f, 0f),
                (Pluck(sr, rng, 392f, 0.5f, 0.7f, 0.995f), 0.4f, 0.03f),
                (Pluck(sr, rng, 587f, 0.5f, 0.7f, 0.995f), 0.35f, 0.13f));
            return Room(y, sr, 0.16f, 1.0f, 6000f, 0.5f);
        }

        /// <summary>No: two low muted ticks close together.</summary>
        public static Clip UiReject(int sr)
        {
            float[] t = Sat(Tone(sr, 150f, 118f, 0.08f, 24f), 1.25f);
            return Mono(Fade(Peak(Lay(sr, (t, 0.8f, 0f), (t, 0.8f, 0.095f)), 0.55f), 3, 20, sr));
        }

        /// <summary>A card taken: four plucked strings going up the scale, a small bell on the last.</summary>
        public static Clip UpgradeTake(int sr)
        {
            var rng = new Rng(863);
            float[] y = Lay(sr,
                (Pluck(sr, rng, 440f, 0.6f, 0.85f, 0.996f), 0.5f, 0f),
                (Pluck(sr, rng, 494f, 0.6f, 0.85f, 0.996f), 0.5f, 0.09f),
                (Pluck(sr, rng, 587f, 0.7f, 0.9f, 0.9965f), 0.6f, 0.18f),
                (Pluck(sr, rng, 659f, 0.8f, 0.9f, 0.9965f), 0.45f, 0.3f),
                (Modes(sr, 0.9f, 2f, (1760f, 0.15f, 3f), (2637f, 0.06f, 4f)), 0.7f, 0.3f));
            return Room(y, sr, 0.26f, 1.2f, 8000f, 0.9f);
        }

        // ---------------------------------------------------------------- stingers

        /// <summary>The gong at the start of a wave: partials in pairs a fraction apart (they beat), a mallet's thump, its strike.</summary>
        public static Clip WaveStart(int sr)
        {
            var rng = new Rng(871);
            float[] y = Lay(sr,
                (Sat(Tone(sr, 112f, 68f, 0.13f, 24f), 2f), 0.5f, 0f),
                (Click(sr, rng, 0.02f, 2100f, 1.2f), 0.3f, 0f),
                (Modes(sr, 2.2f, 1f, (147f, 0.8f, 1.3f), (147.7f, 0.4f, 1.3f), (221f, 0.55f, 1.6f), (221.9f, 0.3f, 1.6f), (343f, 0.4f, 2.0f), (343.5f, 0.2f, 2.0f),
                    (449f, 0.28f, 2.4f), (450.6f, 0.14f, 2.4f), (701f, 0.16f, 3.3f), (702.3f, 0.08f, 3.3f), (1086f, 0.07f, 4.5f)), 1.0f, 0f));
            return Room(y, sr, 0.3f, 1.6f, 5500f, 1.6f);
        }

        /// <summary>The run won: five plucked strings up the pentatonic scale over a soft gong.</summary>
        public static Clip Victory(int sr)
        {
            var rng = new Rng(872);
            float[] y = Lay(sr,
                (Pluck(sr, rng, 294f, 1.2f, 0.8f, 0.997f), 0.5f, 0f), (Pluck(sr, rng, 330f, 1.2f, 0.8f, 0.997f), 0.5f, 0.14f),
                (Pluck(sr, rng, 392f, 1.3f, 0.85f, 0.997f), 0.55f, 0.28f), (Pluck(sr, rng, 440f, 1.4f, 0.85f, 0.997f), 0.55f, 0.42f),
                (Pluck(sr, rng, 587f, 1.8f, 0.9f, 0.9975f), 0.65f, 0.6f),
                (Modes(sr, 2.4f, 2f, (147f, 0.5f, 1.4f), (220f, 0.25f, 1.8f), (294f, 0.2f, 2.2f), (440f, 0.1f, 2.8f)), 0.8f, 0.6f));
            return Room(y, sr, 0.3f, 1.6f, 6000f, 1.8f);
        }

        /// <summary>
        /// A wave held (2026-11-30): two bells a fifth apart, and - when nothing was lost in the wave - a third an
        /// octave above the first. It is heard as the choice of cards opens, with the wave's numbers on the panel.
        /// Its notes are over in a second and a half (the room's tail goes on), so that it is done before a card is
        /// taken (UpgradeTake is its own sound).
        /// </summary>
        public static Clip WaveHeld(int sr, bool clean)
        {
            float[] y = Lay(sr,
                (Modes(sr, 0.8f, 1f, (294f, 0.8f, 1.6f), (440f, 0.3f, 2.0f), (587f, 0.16f, 2.4f)), 0.9f, 0f),
                (Modes(sr, 0.9f, 1f, (440f, 0.8f, 1.7f), (659f, 0.3f, 2.1f), (880f, 0.16f, 2.5f)), 0.9f, 0.17f));
            if (clean)
                y = Lay(sr, (y, 1f, 0f), (Modes(sr, 1.0f, 1f, (587f, 0.8f, 1.8f), (880f, 0.3f, 2.2f), (1175f, 0.16f, 2.6f)), 0.85f, 0.36f));
            return Room(y, sr, 0.26f, 1.3f, 7000f, 1.0f);
        }

        /// <summary>The core lost: a low bell three times falling, a drum under it.</summary>
        public static Clip Defeat(int sr)
        {
            float[] drum = Sat(Tone(sr, 80f, 42f, 0.4f, 9f), 2.6f);
            float[] y = Lay(sr,
                (Modes(sr, 0.8f, 2f, (196f, 0.7f, 3.4f), (294f, 0.3f, 4f)), 0.9f, 0f),
                (Modes(sr, 0.9f, 2f, (165f, 0.7f, 3.2f), (247f, 0.3f, 3.8f)), 0.9f, 0.3f),
                (Modes(sr, 1.8f, 2f, (131f, 0.9f, 2.2f), (196f, 0.35f, 2.6f), (262f, 0.15f, 3f)), 1.0f, 0.62f),
                (drum, 0.8f, 0f), (drum, 0.8f, 0.62f));
            return Room(y, sr, 0.3f, 1.6f, 5000f, 1.8f);
        }

        /// <summary>断界将's coming: a great bell under a tear of air.</summary>
        public static Clip BossCome(int sr)
        {
            var rng = new Rng(873);
            float[] y = Lay(sr,
                (Modes(sr, 3.2f, 1f, (73f, 1.0f, 0.9f), (110f, 0.8f, 1.2f), (185f, 0.5f, 1.5f), (296f, 0.3f, 2.0f), (438f, 0.12f, 2.6f)), 1.0f, 0f),
                (Shape(BandPass(Noise(N(1.1f, sr), rng), 700f, 4300f, 3f, sr), Decay(1.1f, 3.2f, sr, 60f)), 0.4f, 0f));
            return Room(y, sr, 0.34f, 1.8f, 5000f, 2.2f);
        }

        /// <summary>A low horn calling its men, twice: harmonics like a saw's, a little vibrato, breath in it.</summary>
        public static Clip BossHorn(int sr)
        {
            var rng = new Rng(874);
            float[] y = Lay(sr,
                (Saw(sr, 147f, 147f, 0.6f, 2.2f, 9, 5f, 0.012f), 0.7f, 0f), (Saw(sr, 220f, 220f, 0.6f, 2.6f, 7, 5f, 0.012f), 0.35f, 0f),
                (Saw(sr, 147f, 147f, 0.85f, 2.0f, 9, 5f, 0.012f), 0.7f, 0.62f), (Saw(sr, 220f, 220f, 0.85f, 2.4f, 7, 5f, 0.012f), 0.35f, 0.62f),
                (Shape(BandPass(Noise(N(1.6f, sr), rng), 600f, 1400f, 1.5f, sr), Decay(1.6f, 2f, sr, 40f)), 0.12f, 0f));
            return Room(y, sr, 0.22f, 1.5f, 4000f, 1.2f);
        }

        /// <summary>The boundary gives: a tear that rises, then a boom.</summary>
        public static Clip BossBreak(int sr)
        {
            var rng = new Rng(875);
            float[] y = Lay(sr,
                (Tone(sr, 220f, 1760f, 0.9f, 2.6f, 9f, 0.04f), 0.5f, 0f),
                (Shape(BandPass(Noise(N(1.0f, sr), rng), 900f, 6200f, 3f, sr), Decay(1.0f, 2.4f, sr, 40f)), 0.45f, 0f),
                (Sat(Tone(sr, 66f, 38f, 0.9f, 5f), 2.6f), 0.9f, 0.55f));
            return Room(y, sr, 0.3f, 1.6f, 6000f, 1.6f);
        }

        // ---------------------------------------------------------------- the island

        /// <summary>
        /// Wind: low-filtered noise swelling and easing (gusts a little over seven seconds apart, a shorter ripple
        /// under them), the two channels blown from different noise so that the wind is wide. The modulations have a
        /// whole number of cycles in the loop and the end is blended into the start: no step, no click. Stereo.
        /// </summary>
        public static Clip WindLoop(int sr)
        {
            int n = N(7.5f, sr);
            var rngA = new Rng(881); var rngB = new Rng(882);
            float[] lowA = LowPass(Noise(n, rngA), 420f, 420f, sr), lowB = LowPass(Noise(n, rngB), 420f, 420f, sr);
            float[] highA = BandPass(Noise(n, new Rng(883)), 950f, 950f, 0.7f, sr), highB = BandPass(Noise(n, new Rng(884)), 950f, 950f, 0.7f, sr);
            var l = new float[n]; var r = new float[n];
            for (int i = 0; i < n; i++)
            {
                float ph = Tau * i / n;
                float gust = 0.55f + 0.28f * (float)Math.Sin(ph) + 0.10f * (float)Math.Sin(ph * 4f) + 0.05f * (float)Math.Sin(ph * 9f + 1f);
                l[i] = (lowA[i] + 0.3f * highA[i]) * gust;
                r[i] = (lowB[i] + 0.3f * highB[i]) * (gust + 0.06f * (float)Math.Sin(ph * 4f + 2f));
            }
            return Stereo(Loop(Peak(l, 0.8f)), Loop(Peak(r, 0.8f)));
        }

        static readonly float[] Tubes = { 1175f, 1319f, 1568f, 1760f, 2349f, 2637f };   // D6 E6 G6 A6 D7 E7: the pentatonic scale, high

        /// <summary>One tube of the wind chimes under the eaves (tube 0..5): a strike and its three modes, a long tail of room.</summary>
        public static Clip Chime(int sr, int tube)
        {
            var rng = new Rng(890 + tube);
            float f = Tubes[tube] * Jitter(rng, 0.004f);
            float[] y = Lay(sr,
                (Click(sr, rng, 0.004f, 4200f, 2f), 0.35f, 0f),
                (Modes(sr, 2.2f, 0.5f, (f, 0.6f, 1.1f), (f * 2.762f, 0.22f, 2.0f), (f * 5.404f, 0.1f, 3.2f)), 1.0f, 0f));
            return Room(y, sr, 0.36f, 1.6f, 10000f, 2.0f);
        }

        // ---------------------------------------------------------------- music (plucked strings over a drone; loops)

        static readonly float[] ScaleCalm = { 147f, 165f, 185f, 220f, 247f, 294f, 330f, 370f, 440f };      // D E F# A B, two octaves and a little
        static readonly float[] ScaleBoss = { 147f, 175f, 196f, 220f, 262f, 294f, 350f, 392f, 440f };      // D F G A C: the same roots, minor

        /// <summary>
        /// A bed of music: a drone on the root and the fifth, plucked strings that come every few seconds in the
        /// pentatonic scale (a phrase of twelve notes, in a fixed order with a little chance in its octaves and
        /// loudness), and - when `pulse` is above zero - a soft drum. Stereo, a loop of `seconds`. Own work.
        /// </summary>
        public static Clip Music(int sr, float seconds, float pulse, bool minor, int seed)
        {
            int n = N(seconds, sr), rateBefore = _sr;
            _sr = sr;
            var rng = new Rng(seed);
            float[] scale = minor ? ScaleBoss : ScaleCalm;
            // the drone: whole cycles only, so that the loop closes
            float[] dl = new float[n], dr = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr, ph = Tau * i / n;
                float slow = 0.6f + 0.4f * (float)Math.Sin(ph * 2f);
                dl[i] = 0.10f * (float)Math.Sin(Tau * (float)Math.Round(73.42 * seconds) * i / n) + 0.05f * (float)Math.Sin(Tau * (float)Math.Round(110.3 * seconds) * i / n) * slow;
                dr[i] = 0.10f * (float)Math.Sin(Tau * (float)Math.Round(73.42 * seconds) * i / n) + 0.05f * (float)Math.Sin(Tau * (float)Math.Round(109.7 * seconds) * i / n) * slow;
            }
            // 云机引 — D pentatonic call, answering flute, escapement and low drum.
            // Write notes directly into two buses. No per-note buffers padded to song length.
            var l = dl; var r = dr;
            void Place(float[] x, float at, float level, float pan)
            {
                int start = (int)(at * sr);
                for (int j = 0; j < x.Length; j++)
                {
                    int i = (start + j) % n;
                    float a = x[j] * level;
                    l[i] += a * (1f - pan);
                    r[i] += a * (1f + pan);
                }
            }
            int[] call = { 0, 3, 5, 6, 5, 3, 4, 1, 0, 3, 5, 8, 7, 5, 3, 0 };
            float[] ticks = { 0, 1.5f, 2, 3, 4, 5.5f, 6, 7, 8, 9.5f, 10, 11, 12, 13, 14, 15 };
            float beat = minor ? .5f : pulse > 0 ? .625f : .875f;
            for (int bar = 0; bar < 4; bar++)
            {
                for (int j = 0; j < call.Length; j++)
                {
                    if (pulse == 0 && (j == 3 || j == 7 || j == 13)) continue;
                    float at = (16 * bar + ticks[j]) * beat;
                    int degree = call[j];
                    if (bar == 1 && j >= 8) degree = call[15 - j];
                    if (bar == 2) degree = (degree + 2) % scale.Length;
                    float hz = scale[degree];
                    Place(Pluck(sr, rng, hz, 1.85f, .72f, .996f), at, .43f, j % 2 == 0 ? -.21f : .16f);
                    if (j % 4 == 0 || (bar == 3 && j == 14))
                    {
                        var flute = Tone(sr, hz * 1.96f, hz * 2f, beat * 2.8f, 1.4f, 5.1f, .004f);
                        Place(Fade(flute, 95, 220, sr), at + beat * .2f, .12f, .27f);
                    }
                }
                if (pulse == 0f) continue;
                for (int j = 0; j < 16; j++)
                {
                    float at = (bar * 16 + j) * beat;
                    if (j % 2 == 0 || (minor && bar >= 2))
                        Place(Sat(Tone(sr, 118f, 49f, .34f, 12f), 2f), at, pulse * (j % 4 == 0 ? .33f : .17f), 0);
                    Place(Click(sr, rng, .046f, j % 2 == 0 ? 1600f : 2450f, 3f),
                        at + beat * .5f, .12f * pulse, j % 2 == 0 ? .48f : -.48f);
                    if (minor && j % 4 == 0)
                        Place(Saw(sr, 73f, 73f, .86f, 3f, 5), at, .14f, -.1f);
                }
            }
            // the room: the same on both sides but for its length, which keeps the strings wide
            var rl = Reverb(sr, l, 0.42f, 1.8f, 5500f, 3.0f); var rr = Reverb(sr, r, 0.42f, 1.9f, 5500f, 3.0f);
            var yl = new float[n]; var yr = new float[n];
            Array.Copy(rl, yl, n); Array.Copy(rr, yr, n);
            for (int i = 0; i < N(3f, sr) && i < n; i++) { yl[i] += rl[n + i]; yr[i] += rr[n + i]; }     // the tail of the last notes runs into the first
            _sr = rateBefore;
            return Stereo(Peak(yl, 0.7f), Peak(yr, 0.7f));
        }

        // ---------------------------------------------------------------- everything, once

        /// <summary>
        /// Every clip the battle uses, by name: one clip, or `Variants` of them where a sound repeats. Made in about a
        /// second; the harness (Tools\sim\soundkit) writes them all to WAV.
        /// </summary>
        /// <summary>What making each clip took, in milliseconds (for the start-up's sake), and the whole of it.</summary>
        public static readonly List<string> Costs = new List<string>();
        public static float BuildMs;

        public static Dictionary<string, Clip[]> Build(int sr, int musicRate)
        {
            _sr = sr;
            Costs.Clear();
            var clockAll = System.Diagnostics.Stopwatch.StartNew();
            var all = new Dictionary<string, Clip[]>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            void Mark(string group) { clock.Restart(); }
            void Put(string name, params Clip[] clips)
            {
                all[name] = clips;
                if (clock.IsRunning) { Costs.Add(name + " " + clock.Elapsed.TotalMilliseconds.ToString("0") + " ms"); clock.Restart(); }
            }
            void Set(string name, Func<int, int, Clip> make) { var c = new Clip[Variants]; for (int v = 0; v < Variants; v++) c[v] = make(sr, v); Put(name, c); }
            Set("bolt_fire", BoltFire); Set("pierce_fire", PierceFire); Set("frost_fire", FrostFire);
            Put("bolt_wind", BoltWind(sr)); Put("pierce_wind", PierceWind(sr)); Put("frost_wind", FrostWind(sr));
            Set("hit_stone", HitStone); Set("hit_metal", HitMetal); Set("hit_ice", HitIce);
            Set("enemy_down", EnemyDown);
            Put("guard_hurt", GuardHurt(sr)); Put("guard_lost", GuardLost(sr));
            Put("spear_throw", SpearThrow(sr)); Set("spear_land", SpearLand);
            Put("core_hit", CoreHit(sr)); Put("core_charge", CoreCharge(sr)); Put("core_shot", CoreShot(sr)); Put("core_alarm", CoreAlarm(sr));
            Put("core_hum", CoreHum(sr));
            Put("rift_open", RiftOpen(sr)); Set("rift_carry", RiftCarry); Set("rift_arrive", RiftArrive); Put("rift_close", RiftClose(sr));
            Put("rift_loop", RiftLoop(sr));
            Put("boss_slam", BossSlam(sr)); Set("boss_step", BossStep); Put("shield_up", ShieldUp(sr)); Put("shield_down", ShieldDown(sr)); Put("boss_rage", BossRage(sr));
            Put("boss_come", BossCome(sr)); Put("boss_horn", BossHorn(sr)); Put("boss_break", BossBreak(sr)); Mark("boss");
            Set("ui_click", UiClick); Set("ui_hover", UiHover); Put("ui_place", UiPlace(sr)); Put("ui_reject", UiReject(sr)); Put("upgrade_take", UpgradeTake(sr)); Mark("ui");
            Put("wave_start", WaveStart(sr)); Put("wave_held", WaveHeld(sr, true)); Put("wave_cost", WaveHeld(sr, false)); Put("victory", Victory(sr)); Put("defeat", Defeat(sr)); Mark("stingers");
            Put("wind_loop", WindLoop(sr)); Mark("wind");
            for (int t = 0; t < Tubes.Length; t++) Put("chime_" + t, Chime(sr, t));
            Mark("chimes");
            Put("music_calm", Music(musicRate, 56f, 0f, false, 901));
            Put("music_wave", Music(musicRate, 40f, 0.8f, false, 902));
            Put("music_boss", Music(musicRate, 32f, 1f, true, 903)); Mark("music");
            BuildMs = (float)clockAll.Elapsed.TotalMilliseconds;
            return all;
        }

        /// <summary>The sample rate the music is made at (a bed of low strings and a drum does not need more).</summary>
        public const int MusicRate = 22050;
    }
}
