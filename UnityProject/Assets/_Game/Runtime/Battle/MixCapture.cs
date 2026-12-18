#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;

namespace BeyondSight.Battle
{
    // Opt-in PC evidence only. Listener mix, no microphone or other apps. Disk I/O stays on main thread.
    public sealed class MixCapture : MonoBehaviour
    {
        readonly float[] ring = new float[1 << 20];
        readonly byte[] block = new byte[16384];
        volatile int written, read;
        volatile bool overflow;
        FileStream output;

        void Start()
        {
            string path = Path.Combine(Boot.ShotRunner.Arg("-bsShotDir"), "mix.f32");
            output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            Debug.Log("[MixCapture] float32 " + AudioSettings.outputSampleRate + " Hz");
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (written - read + data.Length > ring.Length) { overflow = true; return; }
            int offset = written;
            for (int i = 0; i < data.Length; i++) ring[(offset+i) % ring.Length] = data[i];
            written = offset + data.Length;
        }

        void Update()
        {
            if (output == null) return;
            int end = written;
            while (read < end)
            {
                int i = read % ring.Length;
                int count = Math.Min(block.Length / 4, Math.Min(end - read, ring.Length - i));
                Buffer.BlockCopy(ring, i*4, block, 0, count*4);
                output.Write(block, 0, count*4);
                read += count;
            }
        }

        void OnDestroy()
        {
            Update();
            output?.Dispose();
            Debug.Log("[MixCapture] samples=" + read + " overflow=" + overflow);
        }
    }
}
#endif
