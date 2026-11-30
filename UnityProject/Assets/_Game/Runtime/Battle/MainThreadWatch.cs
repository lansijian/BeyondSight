// A development Player only: this suspends the main thread to read where it is, which is no thing for a build
// that is handed to players. It does nothing unless -bsWatch is given, and only with a shot folder.
#if DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace BeyondSight.Battle
{
    /// <summary>
    /// Diagnostic (-bsWatch). A second thread watches the main thread. The main thread only counts its frames
    /// (<see cref="Beat"/>, once a late update) and keeps the game time (<see cref="Now"/>); nothing is put into the
    /// code that is being watched, because clock reads as well as plain integer stores inside the link ribbon's
    /// build made a standstill of about 28 ms stop happening that comes in the first run of a build (the first
    /// unit carried through a link; Docs/VERIFICATION_LOG.md 9.36).
    /// <para>
    /// When the count has not moved for six milliseconds (after the opening five seconds), the watcher suspends the main
    /// thread about every 0.35 ms, reads its instruction pointer, its cycle count and the top of its stack, and
    /// resumes it, until the count moves again or a hundred samples are taken. Each pointer is named: the module it
    /// is in, or, for privately allocated memory (where compiled code lives), the nearest known method below it.
    /// BattleController writes the list to perf_link.txt when the Player quits.
    /// </para>
    /// </summary>
    public static class MainThreadWatch
    {
        public static volatile bool On;         // true once the watcher runs; the main thread counts only then
        public static volatile int Beat;        // the main thread's frame count (not read for anything else)
        public static volatile float Now;        // Time.time as the main thread last wrote it
        public static readonly List<string> Stalls = new List<string>();
        public static long Polls;                // how often the watcher looked

        // The main thread asks the watcher to stop before the Player quits and waits for it. Left running, the
        // watcher hung the Player at its exit once in about twenty runs (Watch09_Q96dev_unheld): a thread that
        // has the main thread suspended, and is itself suspended by the runtime, leaves both waiting.
        public static volatile bool Stop;
        public static void StopAndJoin()
        {
            Stop = true;
            var thread = _thread;
            if (thread != null && thread != System.Threading.Thread.CurrentThread) thread.Join(2000);
        }

        // A window of game time in which the main thread is sampled whether it stands still or not
        // (-bsWatchWindow from-to): where its instruction pointer was is counted, and every address of the Mono
        // runtime and of compiled game code seen on its stack is listed, so that the runtime functions a moment of
        // the game runs through can be read afterwards.
        public static volatile float WindowFrom = float.MaxValue, WindowTo = float.MaxValue;
        public static void WatchWindow(float from, float to) { WindowFrom = from; WindowTo = to; }

        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool DuplicateHandle(IntPtr process, IntPtr source, IntPtr targetProcess, out IntPtr target, int access, bool inherit, int options);
        [DllImport("kernel32.dll")] static extern uint SuspendThread(IntPtr thread);
        [DllImport("kernel32.dll")] static extern uint ResumeThread(IntPtr thread);
        [DllImport("kernel32.dll")] static extern bool GetThreadContext(IntPtr thread, IntPtr context);
        [DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
        [DllImport("kernel32.dll")] static extern bool GetThreadTimes(IntPtr thread, out uint creation, out uint exit, out uint kernel, out uint user);
        [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr process, IntPtr address, IntPtr buffer, IntPtr size, out IntPtr read);
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceCounter(out long value);
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceFrequency(out long value);
        [DllImport("kernel32.dll")] static extern IntPtr VirtualQuery(IntPtr address, out MemoryBasicInformation buffer, IntPtr length);
        [DllImport("psapi.dll")] static extern bool GetProcessMemoryInfo(IntPtr process, out MemoryCounters counters, int size);

        // MEMORY_BASIC_INFORMATION and PROCESS_MEMORY_COUNTERS as they are on 64-bit Windows.
        [StructLayout(LayoutKind.Sequential)]
        struct MemoryBasicInformation
        {
            public IntPtr BaseAddress, AllocationBase;
            public int AllocationProtect, PartitionId;
            public IntPtr RegionSize;
            public int State, Protect, Type;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct MemoryCounters
        {
            public int Size, PageFaultCount;
            public IntPtr PeakWorkingSet, WorkingSet, QuotaPeakPagedPool, QuotaPagedPool, QuotaPeakNonPagedPool, QuotaNonPagedPool, Pagefile, PeakPagefile;
        }

        // The CONTEXT of a 64-bit thread: 1232 bytes; the flags sit at 0x30, the stack pointer at 0x98 and the
        // instruction pointer at 0xF8.
        const int ContextBytes = 1232, ContextFlagsAt = 0x30, ContextRspAt = 0x98, ContextRipAt = 0xF8;
        const int ContextAmd64ControlInteger = 0x00100000 | 0x00000001 | 0x00000002;
        const int PrivateMemory = 0x20000, Committed = 0x1000;
        static readonly IntPtr ContextBuffer = Marshal.AllocHGlobal(ContextBytes);
        const int StackQwords = 64;              // the top 512 bytes of the main thread's stack
        static readonly IntPtr StackBuffer = Marshal.AllocHGlobal(StackQwords * 8);
        static int StackRead;                    // how many of them were read at the last sample
        static IntPtr Process;

        static System.Threading.Thread _thread;
        // The loaded modules, read once on the main thread (reading them compiles nothing). Where the compiled
        // code of the link ribbon's methods begins is read on the main thread once the ribbon has been running
        // for some seconds (LearnLink): asking for it compiles a method that has not run yet, and nothing may be
        // changed in how the code watched here comes about.
        static List<long[]> Modules = new List<long[]>();          // base and end of each module
        static List<string> ModuleNames = new List<string>();
        static List<long> KnownAddresses;                           // of RiftLinkView's methods, by address
        static List<string> KnownNames;
        public static bool LinkLearned => KnownAddresses != null;
        static long RuntimeBase, RuntimeEnd;                       // the Mono runtime's module
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        public static void Start()
        {
            if (_thread != null) return;
            Process = GetCurrentProcess();
            foreach (System.Diagnostics.ProcessModule m in System.Diagnostics.Process.GetCurrentProcess().Modules)
            {
                Modules.Add(new[] { m.BaseAddress.ToInt64(), m.BaseAddress.ToInt64() + m.ModuleMemorySize });
                ModuleNames.Add(m.ModuleName);
                if (m.ModuleName.StartsWith("mono-2.0", StringComparison.OrdinalIgnoreCase)) { RuntimeBase = m.BaseAddress.ToInt64(); RuntimeEnd = RuntimeBase + m.ModuleMemorySize; }
            }
            IntPtr main;
            if (!DuplicateHandle(Process, GetCurrentThread(), Process, out main, 0, false, 2))
            {
                Stalls.Add("the watcher could not get a handle of the main thread (error " + Marshal.GetLastWin32Error() + ")");
                return;
            }
            // The lowest priority, and asleep between two polls (Run): a watcher of the highest priority polling
            // without a pause slowed the other threads of a release Player until every frame of its opening took
            // 6-11 ms (measurement build Q99rel), so that its notes told nothing about the game.
            _thread = new System.Threading.Thread(() => Run(main)) { IsBackground = true, Name = "main thread watch", Priority = System.Threading.ThreadPriority.Lowest };
            _thread.Start();
            On = true;
        }

        public static void LearnLink()
        {
            if (KnownAddresses != null) return;
            var addresses = new List<long>(); var names = new List<string>();
            foreach (MethodInfo method in typeof(RiftLinkView).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                long address;
                try { address = method.MethodHandle.GetFunctionPointer().ToInt64(); }
                catch { continue; }
                if (address == 0) continue;
                addresses.Add(address); names.Add(method.Name);
            }
            // By address: the nearest known method below a pointer is found by a walk from the end.
            var order = new List<int>();
            for (int i = 0; i < addresses.Count; i++) order.Add(i);
            order.Sort((a, b) => addresses[a].CompareTo(addresses[b]));
            var sortedA = new List<long>(); var sortedN = new List<string>();
            foreach (int i in order) { sortedA.Add(addresses[i]); sortedN.Add(names[i]); }
            KnownNames = sortedN;
            KnownAddresses = sortedA;
        }

        static string ModuleOf(long address, out long offset)
        {
            offset = 0;
            for (int i = 0; i < Modules.Count; i++)
                if (address >= Modules[i][0] && address < Modules[i][1]) { offset = address - Modules[i][0]; return ModuleNames[i]; }
            return null;
        }

        static string Describe(long address)
        {
            string module = ModuleOf(address, out long offset);
            if (module != null) return module + "+0x" + offset.ToString("x");
            var m = new MemoryBasicInformation();
            long region = 0; int protect = 0, type = 0;
            if (VirtualQuery((IntPtr)address, out m, (IntPtr)Marshal.SizeOf(typeof(MemoryBasicInformation))) != IntPtr.Zero)
            {
                region = m.RegionSize.ToInt64(); protect = m.Protect; type = m.Type;
            }
            string kind = type == PrivateMemory ? "private memory" : type == 0x1000000 ? "image" : type == 0x40000 ? "mapped" : "unknown";
            bool executable = Executable(protect);
            string near = "";
            var known = KnownAddresses;
            if (known != null)
            {
                for (int i = known.Count - 1; i >= 0; i--)
                    if (known[i] <= address)
                    {
                        if (address - known[i] < 65536) near = ", at or after RiftLinkView." + KnownNames[i] + " (+" + (address - known[i]) + ")";
                        break;
                    }
            }
            return "0x" + address.ToString("x") + " " + kind + (executable ? ", executable" : "") + " (region " + region + " bytes, protect 0x" + protect.ToString("x") + ")" + near;
        }

        static bool Executable(int protect)
        {
            int p = protect & 0xFF;
            return p == 0x10 || p == 0x20 || p == 0x40 || p == 0x80;
        }

        // True for addresses that are inside a loaded module or in committed memory a program can be run from.
        static bool LooksLikeCode(long address)
        {
            if (address < 0x10000 || address > 0x7FFFFFFFFFFFL) return false;
            long offset;
            if (ModuleOf(address, out offset) != null) return true;
            var m = new MemoryBasicInformation();
            if (VirtualQuery((IntPtr)address, out m, (IntPtr)Marshal.SizeOf(typeof(MemoryBasicInformation))) == IntPtr.Zero) return false;
            return m.State == Committed && Executable(m.Protect);
        }

        // What lies at the top of the main thread's stack, from the stack pointer upwards: return addresses show
        // who brought the thread where it is. Index 0 is the return address of the function it is in (when it has
        // not yet run its first instruction). Only the first addresses that are code are written.
        static string StackText(int most)
        {
            var sb = new StringBuilder();
            int shown = 0;
            for (int i = 0; i < StackRead && shown < most; i++)
            {
                long v = Marshal.ReadInt64(StackBuffer, i * 8);
                if (!LooksLikeCode(v)) continue;
                sb.Append("\n        [").Append(i).Append("] ").Append(Describe(v));
                shown++;
            }
            return sb.ToString();
        }

        static long Counter() { QueryPerformanceCounter(out long v); return v; }
        static long Frequency() { QueryPerformanceFrequency(out long v); return v; }

        static int Faults()
        {
            var m = new MemoryCounters { Size = Marshal.SizeOf(typeof(MemoryCounters)) };
            return GetProcessMemoryInfo(Process, out m, m.Size) ? m.PageFaultCount : -1;
        }

        // The processor time of the thread in kernel mode and in user mode, in 100 ns (the low halves of the
        // counts are taken; they are compared within one standstill only).
        static void Times(IntPtr thread, out long kernel, out long user)
        {
            GetThreadTimes(thread, out uint c, out uint e, out uint k, out uint u);
            kernel = k; user = u;
        }

        // Suspends the main thread, reads where it is, and, when asked, how much it has used the processor and
        // what is on top of its stack, then resumes it. Nothing is allocated in between (a collection started
        // here would wait for a thread that cannot move).
        static ulong Sample(IntPtr main, out long rip, bool readStack, bool readCycles)
        {
            SuspendThread(main);
            Marshal.WriteInt32(ContextBuffer, ContextFlagsAt, ContextAmd64ControlInteger);
            GetThreadContext(main, ContextBuffer);
            ulong cycles = 0;
            if (readCycles) QueryThreadCycleTime(main, out cycles);
            if (readStack)
            {
                long rsp = Marshal.ReadInt64(ContextBuffer, ContextRspAt);
                ReadProcessMemory(Process, (IntPtr)rsp, StackBuffer, (IntPtr)(StackQwords * 8), out IntPtr read);
                long got = read.ToInt64() >> 3;
                StackRead = got < 0 ? 0 : got > StackQwords ? StackQwords : (int)got;
            }
            else StackRead = 0;
            rip = Marshal.ReadInt64(ContextBuffer, ContextRipAt);
            ResumeThread(main);
            return cycles;
        }

        // The code of the C runtime inside the Mono runtime that handles floating-point exceptions and the
        // floating-point environment (read in the runtime's code, Docs/VERIFICATION_LOG.md 9.36): offsets in the
        // runtime's module.
        static bool InFloatCode(long offset)
        {
            return (offset >= 0x553900 && offset < 0x555600) || (offset >= 0x569200 && offset < 0x569800) ||
                   (offset >= 0x56d000 && offset < 0x56db00);
        }

        // The window (-bsWatchWindow): the main thread is sampled about every five microseconds whether it stands
        // still or not. A sample reads only the instruction pointer; when that lies in the C runtime's
        // floating-point code, the stack is read at once (the first few times) to show who called it. What the
        // stack holds at other moments is no evidence (it keeps old values), so it is not collected.
        // While the window lasts the watcher runs at the lowest priority and waits four microseconds between two
        // samples: sampling without a pause starved the main thread (Q95dev: 320000 samples covered three
        // milliseconds of game time, all of them in the redirect handler).
        static void RunWindow(IntPtr main)
        {
            const int most = 250000;
            long freq = Frequency(), pause = freq * 4 / 1000000;
            var counts = new Dictionary<long, int>();
            var floatRips = new Dictionary<long, int>();
            var stacks = new List<string>();
            int n = 0, floatHits = 0, floatStacks = 0, real0 = Environment.TickCount;
            var me = System.Threading.Thread.CurrentThread;
            var oldPriority = me.Priority;
            me.Priority = System.Threading.ThreadPriority.Lowest;
            float from = Now;
            try
            {
                while (!Stop && Now < WindowTo && n < most)
                {
                    Sample(main, out long rip, false, false);
                    bool inFloat = InFloatCode(rip - RuntimeBase);
                    if (inFloat && floatStacks < 8)
                    {
                        // The thread moves on between the two samples: the stack is kept only if it is still in that code.
                        Sample(main, out long again, true, false);
                        if (InFloatCode(again - RuntimeBase))
                        {
                            stacks.Add(Describe(again) + "  stack:" + StackText(26));
                            floatStacks++;
                        }
                    }
                    if (inFloat) { floatHits++; floatRips[rip] = floatRips.TryGetValue(rip, out int f) ? f + 1 : 1; }
                    counts[rip] = counts.TryGetValue(rip, out int times) ? times + 1 : 1;
                    n++;
                    long until = Counter() + pause;
                    while (Counter() < until) { }
                }
            }
            finally { me.Priority = oldPriority; }
            float to = Now;
            var sb = new StringBuilder();
            sb.Append("window ").Append(from.ToString("0.000", Inv)).Append(" to ").Append(to.ToString("0.000", Inv)).Append(" (game time), ").
              Append(Environment.TickCount - real0).Append(" ms of real time: ").Append(n).Append(" samples. ").Append(floatHits).
              Append(" of them with the instruction pointer in the C runtime's floating-point code.\n");
            var places = new List<KeyValuePair<long, int>>(floatRips);
            places.Sort((a, b) => b.Value.CompareTo(a.Value));
            foreach (var pair in places) sb.Append("    ").Append(pair.Value.ToString().PadLeft(5)).Append("  ").Append(Describe(pair.Key)).Append('\n');
            sb.Append("    stacks read while the instruction pointer was in that code:\n");
            foreach (var s in stacks) sb.Append("        ").Append(s).Append('\n');
            sb.Append("    where the instruction pointer was otherwise (samples, place):\n");
            places = new List<KeyValuePair<long, int>>(counts);
            places.Sort((a, b) => b.Value.CompareTo(a.Value));
            int shown = 0;
            foreach (var pair in places)
            {
                if (shown++ >= 24) break;
                sb.Append("    ").Append(pair.Value.ToString().PadLeft(6)).Append("  ").Append(Describe(pair.Key)).Append('\n');
            }
            lock (Stalls) Stalls.Add(sb.ToString());
        }

        static void Run(IntPtr main)
        {
            long freq = Frequency(), limit = freq * 6 / 1000, step = freq * 35 / 100000;   // six milliseconds, 0.35
            const int most = 100;
            int last = Beat;
            long since = Counter();
            var notes = new List<string>(most);
            while (!Stop)
            {
                float gameTime = Now;
                if (gameTime > 1f && gameTime >= WindowFrom && gameTime < WindowTo)
                {
                    RunWindow(main);
                    last = Beat; since = Counter();
                    continue;
                }
                int b = Beat;
                long t = Counter();
                if (b != last) { last = b; since = t; Polls++; continue; }
                // The count has not changed, but it has not stood still for six milliseconds either: sleep a
                // millisecond and look again, so that the watcher costs the other threads nothing meanwhile.
                if (t - since < limit) { System.Threading.Thread.Sleep(1); continue; }
                float game = Now;
                if (game < 5f)
                {
                    // The opening seconds are slow by nature and are not what is looked for: wait without noting.
                    while (Beat == b && !Stop) System.Threading.Thread.Sleep(1);
                    last = Beat; since = Counter();
                    continue;
                }
                int faults0 = Faults(), n = 0, lastFaults = faults0;
                ulong cPrev = 0, cFirst = 0;
                Times(main, out long kernel0, out long user0);
                notes.Clear();
                string prev = null; int changes = 0; string stuckPlace = null;
                bool first = true;
                while (Beat == b && n < most && !Stop)
                {
                    ulong c = Sample(main, out long rip, true, true);
                    if (n == 0) { cPrev = c; cFirst = c; }
                    string place = Describe(rip);
                    int f = Faults();
                    int at = (int)((Counter() - since) * 10000 / freq);          // in tenths of a millisecond
                    notes.Add((at / 10) + "." + (at % 10) + " ms  " + place + "  +" + (c - cPrev) + " cycles" +
                              (f != lastFaults ? ", +" + (f - lastFaults) + " page faults" : ""));
                    // The stack is written out for the first sample at each place and then every twelfth sample.
                    if (first || place != stuckPlace || n % 12 == 0)
                        notes[notes.Count - 1] += "  stack:" + StackText(18);
                    first = false;
                    if (place != prev) { changes++; prev = place; }
                    stuckPlace = place;
                    lastFaults = f;
                    cPrev = c;
                    n++;
                    long until = Counter() + step;
                    while (Beat == b && !Stop && Counter() < until) { }
                }
                long end = Counter();
                long stood = (end - since) * 1000000 / freq;
                Times(main, out long kernel1, out long user1);
                // Only a standstill of twelve milliseconds or more is kept (shorter ones come in dozens at every
                // wave start), and sixty at most: they are read after the run.
                if (stood >= 12000)
                {
                    var sb = new StringBuilder();
                    sb.Append("t=").Append(game.ToString("0.000", Inv)).Append("  no progress for ").Append(stood).Append(" us; the main thread used ").
                      Append(cPrev - cFirst).Append(" processor cycles (kernel ").Append((kernel1 - kernel0) / 10).Append(" us, user ").Append((user1 - user0) / 10).
                      Append(" us) and the process had ").Append(lastFaults - faults0).Append(" page faults in that time; ").Append(n).
                      Append(" samples, the place changed ").Append(changes).Append(" times (at, instruction pointer of the main thread, cycles since the sample before):\n");
                    foreach (var line in notes) sb.Append("    ").Append(line).Append('\n');
                    lock (Stalls) if (Stalls.Count < 60) Stalls.Add(sb.ToString());
                }
                last = Beat; since = end;
            }
        }
    }
}
#endif
