// Captures what the default sound output plays (WASAPI loopback) into a raw file. Nothing on the machine is changed:
// no driver, no volume, no mute. 2026-11-30. Built with the system's own compiler, no library:
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe -nologo -out:loopback.exe loopback.cs
//   loopback.exe <folder> <seconds> [stopFile]
// The COM interfaces are called through their vtables directly (delegates on the slots of the interface's vtable
// pointer). The first attempts (2026-11-30 04:20) went through the common language runtime's COM wrappers with the
// interface definitions from memory: the id of the capture client was misremembered there, and a failing call came
// out of the wrappers as "InvalidCast". The ids, the order of the methods and the stream flags were then read from
// the SDK headers installed on this machine (Windows Kits\10\Include\10.0.22621.0\um\audioclient.h, audiosessiontypes.h).
// Writes <folder>\loopback.raw (the packets as they came, mix format), loopback_packets.txt (one line a packet: its
// position on the performance counter in 100 ns units, its frames, its offset in the raw file, its flags) and
// loopback_meta.txt (the format, when it started and ended). loopback_to_wav.py turns them into a WAV on an exact
// time line.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace BsLoopback
{
    public static class Capture
    {
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceCounter(out long value);
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceFrequency(out long value);

        // slot numbers count IUnknown's three methods (QueryInterface, AddRef, Release) as 0, 1, 2
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumEndpointsFn(IntPtr self, int dataFlow, int stateMask, out IntPtr devices);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDefaultEndpointFn(IntPtr self, int dataFlow, int role, out IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ActivateFn(IntPtr self, ref Guid iid, int clsCtx, IntPtr activationParams, out IntPtr iface);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int InitializeFn(IntPtr self, int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetBufferSizeFn(IntPtr self, out int size);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetMixFormatFn(IntPtr self, out IntPtr format);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int StartFn(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int StopFn(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetServicePtrFn(IntPtr self, IntPtr iid, out IntPtr service);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetBufferFn(IntPtr self, out IntPtr data, out int frames, out int flags, out long devicePosition, out long qpcPosition);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ReleaseBufferFn(IntPtr self, int frames);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetNextPacketSizeFn(IntPtr self, out int frames);

        static T Fn<T>(IntPtr iface, int slot) where T : class
        {
            if (iface == IntPtr.Zero) throw new InvalidOperationException("a null interface pointer (slot " + slot + ")");
            IntPtr vtable = Marshal.ReadIntPtr(iface);
            IntPtr fn = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(fn, typeof(T));
        }

        static void Check(int hr, string what)
        {
            if (hr != 0) throw new InvalidOperationException(what + " failed: hr=0x" + hr.ToString("X8"));
        }

        public static int Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: loopback.exe <folder> <seconds> [stopFile]"); return 2; }
            string dir = args[0];
            double seconds;
            double.TryParse(args[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out seconds);
            string stopFile = args.Length > 2 ? args[2] : "";
            Directory.CreateDirectory(dir);
            string raw = Path.Combine(dir, "loopback.raw");
            if (File.Exists(raw)) { Console.WriteLine("exists (write-once): " + raw); return 3; }
            try
            {
                Console.WriteLine(Run(raw, Path.Combine(dir, "loopback_"), Path.Combine(dir, "loopback_meta.txt"), seconds, stopFile));
                return 0;
            }
            catch (Exception e)
            {
                Console.WriteLine("FAILED: " + e.GetType().Name + ": " + e.Message);
                Exception inner = e;
                while (inner.InnerException != null) { inner = inner.InnerException; Console.WriteLine("  inner: " + inner.GetType().Name + ": " + inner.Message); }
                Console.WriteLine(inner.StackTrace);
                return 1;
            }
        }

        public static string Run(string rawPath, string indexPrefix, string metaPath, double seconds, string stopFile)
        {
            // MMDeviceEnumerator by its class id; only its raw interface pointer is used
            object enumerator = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
            IntPtr enumPtr = Marshal.GetIUnknownForObject(enumerator);
            IntPtr devicePtr = IntPtr.Zero, clientPtr = IntPtr.Zero, capPtr = IntPtr.Zero, client = IntPtr.Zero, cap = IntPtr.Zero;
            try
            {
                Check(Fn<GetDefaultEndpointFn>(enumPtr, 4)(enumPtr, 0, 0, out devicePtr), "default sound output");   // render, console role
                Guid iidClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");     // IAudioClient
                Check(Fn<ActivateFn>(devicePtr, 3)(devicePtr, ref iidClient, 1, IntPtr.Zero, out clientPtr), "audio client");
                client = clientPtr;
                IntPtr fmt;
                Check(Fn<GetMixFormatFn>(client, 8)(client, out fmt), "mix format");
                int tag = Marshal.ReadInt16(fmt, 0), ch = Marshal.ReadInt16(fmt, 2), sr = Marshal.ReadInt32(fmt, 4);
                int blockAlign = Marshal.ReadInt16(fmt, 12), bits = Marshal.ReadInt16(fmt, 14);
                // tag -2 (EXTENSIBLE): what the samples are is in the sub-format at byte 24 (…0001: whole numbers, …0003: floats)
                Guid sub = tag == -2 ? (Guid)Marshal.PtrToStructure(IntPtr.Add(fmt, 24), typeof(Guid)) : Guid.Empty;
                Console.WriteLine("mix format: tag=" + tag + " channels=" + ch + " sampleRate=" + sr + " bits=" + bits + " blockAlign=" + blockAlign + " subFormat=" + sub.ToString("D"));
                // shared mode (0), LOOPBACK (0x00020000) and NOPERSIST (0x00080000: no session of this capture is left in
                // the volume mixer), the mix format itself: nothing is converted here
                int hrInit = Fn<InitializeFn>(client, 3)(client, 0, 0x00020000 | 0x00080000, 2000000, 0, fmt, IntPtr.Zero);
                Check(hrInit, "initialize loopback");
                int bufFrames;
                Check(Fn<GetBufferSizeFn>(client, 4)(client, out bufFrames), "buffer size");
                Guid iidCap = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");        // IAudioCaptureClient (audioclient.h)
                // the interface id is passed as a pointer to a GUID
                IntPtr iidPtr = Marshal.AllocHGlobal(16);
                byte[] iidBytes = iidCap.ToByteArray();
                Marshal.Copy(iidBytes, 0, iidPtr, 16);
                int hr = Fn<GetServicePtrFn>(client, 14)(client, iidPtr, out capPtr);
                Marshal.FreeHGlobal(iidPtr);
                Check(hr, "capture service");
                Check(hr, "capture service");
                cap = capPtr;
                var getBuffer = Fn<GetBufferFn>(cap, 3);
                var releaseBuffer = Fn<ReleaseBufferFn>(cap, 4);
                var nextSize = Fn<GetNextPacketSizeFn>(cap, 5);
                long freq, qc0; QueryPerformanceFrequency(out freq); QueryPerformanceCounter(out qc0);
                DateTime utc0 = DateTime.UtcNow;
                Check(Fn<StartFn>(client, 10)(client), "start");
                long packets = 0, frames = 0, bytes = 0, firstQpc = -1, lastQpc = -1, silentPackets = 0, gaps = 0;
                var index = new System.Text.StringBuilder();
                var watch = Stopwatch.StartNew();
                using (var fs = new FileStream(rawPath, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16))
                {
                    while (watch.Elapsed.TotalSeconds < seconds)
                    {
                        if (stopFile != "" && File.Exists(stopFile)) break;
                        int n;
                        hr = nextSize(cap, out n);
                        if (hr != 0) throw new InvalidOperationException("GetNextPacketSize failed: hr=0x" + hr.ToString("X8"));
                        if (n == 0) { Thread.Sleep(5); continue; }
                        while (n > 0)
                        {
                            IntPtr data; int count, flags; long devPos, qpc;
                            hr = getBuffer(cap, out data, out count, out flags, out devPos, out qpc);
                            if (hr != 0) throw new InvalidOperationException("GetBuffer failed: hr=0x" + hr.ToString("X8"));
                            if (count > 0)
                            {
                                int size = count * blockAlign;
                                byte[] buf = new byte[size];
                                if ((flags & 2) == 0) Marshal.Copy(data, buf, 0, size);      // flag 2: silence (not to be read)
                                else silentPackets++;
                                // a hole: nothing was delivered for a while (no stream was playing). Its length is seen from
                                // the performance counter; loopback_to_wav.py rebuilds the time line from it.
                                if (lastQpc >= 0 && qpc - lastQpc > 2 * (long)count * 10000000L / sr) gaps++;
                                if (firstQpc < 0) firstQpc = qpc;
                                index.Append(qpc).Append(' ').Append(count).Append(' ').Append(bytes).Append(' ').Append(flags).Append("\r\n");
                                lastQpc = qpc + (long)count * 10000000L / sr;
                                fs.Write(buf, 0, size);
                                bytes += size; frames += count; packets++;
                            }
                            releaseBuffer(cap, count);
                            nextSize(cap, out n);
                        }
                    }
                }
                Fn<StopFn>(client, 11)(client);
                long qc1; QueryPerformanceCounter(out qc1);
                DateTime utc1 = DateTime.UtcNow;
                File.WriteAllText(indexPrefix + "packets.txt", index.ToString());
                string meta = "formatTag=" + tag + " channels=" + ch + " sampleRate=" + sr + " bits=" + bits
                            + " blockAlign=" + blockAlign + " subFormat=" + sub.ToString("D") + "\r\nbufferFrames=" + bufFrames + "\r\nqpcFrequency=" + freq
                            + "\r\nstartedUtc=" + utc0.ToString("o") + " startedQpc=" + qc0 + "\r\nendedUtc=" + utc1.ToString("o")
                            + " endedQpc=" + qc1 + "\r\npackets=" + packets + " frames=" + frames + " bytes=" + bytes
                            + " silentPackets=" + silentPackets + " gaps=" + gaps + "\r\nfirstQpc=" + firstQpc + " lastQpcEnd=" + lastQpc + "\r\n";
                File.WriteAllText(metaPath, meta);
                return "packets=" + packets + " frames=" + frames + " seconds=" + ((double)frames / sr).ToString("0.00")
                     + " silentPackets=" + silentPackets + " gaps=" + gaps + " format=" + tag + "/" + ch + "ch/" + sr + "/" + bits
                     + "bit wall=" + (utc1 - utc0).TotalSeconds.ToString("0.0") + "s";
            }
            finally
            {
                // what was obtained is let go in the opposite order; the process ends right after in any case
                if (cap != IntPtr.Zero) Marshal.Release(cap);
                if (client != IntPtr.Zero) Marshal.Release(client);
                if (devicePtr != IntPtr.Zero) Marshal.Release(devicePtr);
                if (enumPtr != IntPtr.Zero) Marshal.Release(enumPtr);
                if (enumerator != null && System.Runtime.InteropServices.Marshal.IsComObject(enumerator)) Marshal.ReleaseComObject(enumerator);
            }
        }
    }
}
