// The harness of SoundKit (2026-11-29): makes every clip the battle uses, outside Unity, and writes it to a WAV with
// a report of levels. For looking at the sounds as waveforms and spectra before anyone hears them in the Player.
//   Tools\sim\soundkit\soundkit.ps1 -Out <folder>
// The evidence is [AUTO]: a console program's output, not a capture of the Player.
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using BeyondSight.Battle;

static class SoundKitHarness
{
    static void Main(string[] args)
    {
        if (args.Length < 1) { Console.WriteLine("usage: soundkit <out folder> [rate]"); return; }
        string dir = args[0];
        int sr = args.Length > 1 ? int.Parse(args[1]) : 48000;
        Directory.CreateDirectory(dir);
        var watch = Stopwatch.StartNew();
        var all = SoundKit.Build(sr, SoundKit.MusicRate);
        double buildMs = watch.Elapsed.TotalMilliseconds;
        foreach (string c in SoundKit.Costs) Console.WriteLine("  " + c);

        var report = new StringBuilder();
        report.AppendLine("label: [AUTO] made by Tools\\sim\\soundkit (SoundKit.Build in a console program, the editor's Mono); own work, no asset.")
                  .AppendLine("NOBODY HAS LISTENED TO THESE: they are looked at as waveforms and spectra.")
                  .AppendLine("rate " + sr + " Hz (music " + SoundKit.MusicRate + " Hz). Build took " + buildMs.ToString("0") + " ms. Peak and RMS in dBFS.");
        int clips = 0;
        long samples = 0;
        foreach (var entry in all)
        {
            for (int v = 0; v < entry.Value.Length; v++)
            {
                var c = entry.Value[v];
                int rate = entry.Key.StartsWith("music_") ? SoundKit.MusicRate : sr;
                string name = entry.Key + (entry.Value.Length > 1 ? "_" + (v + 1) : "");
                WriteWav(Path.Combine(dir, name + ".wav"), c, rate);
                clips++;
                samples += c.Length * (c.Stereo ? 2 : 1);
                float top = 0f, energy = 0f;
                for (int ch = 0; ch < (c.Stereo ? 2 : 1); ch++)
                {
                    var x = c.Channel(ch);
                    foreach (float s in x) { top = Math.Max(top, Math.Abs(s)); energy += s * s; }
                }
                energy /= c.Length * (c.Stereo ? 2 : 1);
                // the steepest step between two samples next to each other: a click shows as a step far above the rest
                float step = 0f;
                var m = c.Channel(0);
                for (int i = 1; i < m.Length; i++) step = Math.Max(step, Math.Abs(m[i] - m[i - 1]));
                report.Append(name.PadRight(18)).Append(c.Seconds(rate).ToString("0.00").PadLeft(6)).Append(" s ").Append(c.Stereo ? "st" : "mo")
                    .Append("  peak ").Append(Db(top).PadLeft(5)).Append("  rms ").Append(Db((float)Math.Sqrt(energy)).PadLeft(5))
                    .Append("  step ").Append(Db(step).PadLeft(5)).AppendLine();
            }
        }
        report.AppendLine("clips " + clips + ", samples " + samples + " (" + samples * 4 / 1048576 + " MB as float)");
        File.WriteAllText(Path.Combine(dir, "clips.txt"), report.ToString(), new UTF8Encoding(false));
        Console.WriteLine(report.ToString());
    }

    static string Db(float linear) => (20 * Math.Log10(Math.Max(linear, 1e-6f))).ToString("0.0");

    /// <summary>16-bit PCM WAV, one or two channels.</summary>
    static void WriteWav(string file, SoundKit.Clip c, int rate)
    {
        int channels = c.Stereo ? 2 : 1, frames = c.Length, bytes = frames * channels * 2;
        var wav = new byte[44 + bytes];
        Action<int, int> i32 = (at, v) => { wav[at] = (byte)v; wav[at + 1] = (byte)(v >> 8); wav[at + 2] = (byte)(v >> 16); wav[at + 3] = (byte)(v >> 24); };
        Action<int, short> i16 = (at, v) => { wav[at] = (byte)v; wav[at + 1] = (byte)((ushort)v >> 8); };
        Encoding.ASCII.GetBytes("RIFF").CopyTo(wav, 0); i32(4, 36 + bytes); Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(wav, 8);
        i32(16, 16); i16(20, 1); i16(22, (short)channels); i32(24, rate); i32(28, rate * channels * 2); i16(32, (short)(channels * 2)); i16(34, 16);
        Encoding.ASCII.GetBytes("data").CopyTo(wav, 36); i32(40, bytes);
        for (int i = 0; i < frames; i++)
            for (int ch = 0; ch < channels; ch++)
                i16(44 + (i * channels + ch) * 2, (short)Math.Round(Math.Max(-1f, Math.Min(1f, c.Channel(ch)[i])) * 32767f));
        File.WriteAllBytes(file, wav);
    }
}
