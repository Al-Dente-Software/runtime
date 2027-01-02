#if SIDE_MODULE
using System;
using System.Runtime.InteropServices;
using System.Threading;

public static unsafe partial class Probe
{
    [StructLayout(LayoutKind.Sequential)]
    struct Api
    {
        public delegate* unmanaged<int, int, int> Add;
        public delegate* unmanaged<delegate* unmanaged<int, int>, int, int> CallBack;
        public delegate* unmanaged<int> Count;
        public delegate* unmanaged<int> TlsCount;
        public delegate* unmanaged<float, double, long, void*, double> Mix;
        public delegate* unmanaged<delegate* unmanaged<int, int>, int, int> OwnThreads;
    }
    [DllImport("probe_shim")] static extern void shim_get_api(Api* api);
    static int s_calls;

    [UnmanagedCallersOnly] static int Managed(int i)
    {
        var o = new object[8]; o[i & 7] = new byte[64 + i % 100];
        Interlocked.Increment(ref s_calls);
        return o[i & 7] != null ? i : 0;
    }

    static void SideModule()
    {
        Api api; Api* pi = &api;
        Check("side: load", () => { shim_get_api(pi); return pi->Add != null ? "ok" : "BAD null"; });
        Api a = api;
        Check("side: call", () => { int seven = 7; var r = a.Mix(1.5f, 2.25, 1L << 33, &seven); return a.Add(2, 3) == 5 && r == 10.75 + (1L << 33) ? "ok" : $"BAD {r}"; });
        Check("side: callback into C#", () => { int r = a.CallBack(&Managed, 1000); return r == 499500 ? "ok" : $"BAD {r}"; });
        Check("side: calls from 4 C# threads", () =>
        {
            int start = a.Count(), bad = 0;
            RunThreads(4, _ => { for (int i = 0; i < 50000; i++) a.Count(); if (a.TlsCount() != 50000) Interlocked.Increment(ref bad); if (a.CallBack(&Managed, 1000) != 499500) Interlocked.Increment(ref bad); });
            int n = a.Count() - start - 1;
            return n == 200000 && bad == 0 ? "ok" : $"BAD {n} {bad}";
        });
        Check("side: its own threads call C# during GCs", () =>
        {
            s_calls = 0; bool stop = false;
            var gc = new Thread(() => { while (!Volatile.Read(ref stop)) { GC.Collect(); Thread.Sleep(1); } }); gc.Start();
            int r = a.OwnThreads(&Managed, 20000); Volatile.Write(ref stop, true); gc.Join();
            return r == 3 * 199990000 && s_calls == 60000 ? "ok" : $"BAD {r} {s_calls}";
        });
        Check("side: call cost", () => { int x = 0; double ms = Ms(() => { for (int i = 0; i < 2000000; i++) x = a.Add(x, 1); }); return $"{ms * 1e6 / 2000000:F1} ns per call"; });
    }
}
#endif
