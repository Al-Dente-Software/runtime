using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

public static partial class Probe
{
    const int Threads = 4;
    [ThreadStatic] static int t_value;
    static int s_failures;

    static void Check(string name, Func<string> test)
    {
        var sw = Stopwatch.StartNew();
        string detail;
        bool ok;
        try { detail = test(); ok = !detail.StartsWith("BAD"); }
        catch (Exception e) { detail = e.ToString(); ok = false; }
        if (!ok) s_failures++;
        Console.WriteLine($"PROBE {(ok ? "PASS" : "FAIL")} {name}: {detail} [{sw.ElapsedMilliseconds} ms]");
    }

    static void RunThreads(int count, Action<int> body)
    {
        Exception error = null;
        var threads = new Thread[count];
        for (int i = 0; i < count; i++)
        {
            int id = i;
            threads[i] = new Thread(() => { try { body(id); } catch (Exception e) { error = e; } });
            threads[i].Start();
        }
        foreach (var t in threads) t.Join();
        if (error != null) throw new Exception("in thread", error);
    }

    sealed class Node { public Node Next; public int Value; public byte[] Pad; }

    // No calls and no allocation: a GC can only pause this if the compiled loop polls.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static uint Spin(uint seed, ref bool stop)
    {
        uint x = seed;
        while (!Volatile.Read(ref stop)) { x ^= x << 13; x ^= x >> 17; x ^= x << 5; }
        return x;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static uint Work(int n)
    {
        uint x = 2463534242; uint sum = 0;
        for (int i = 0; i < n; i++) { x ^= x << 13; x ^= x >> 17; x ^= x << 5; sum += x; }
        return sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static float MathWork(int n)
    {
        var a = new float[1024]; var b = new float[1024];
        for (int i = 0; i < 1024; i++) { a[i] = i * 0.5f; b[i] = 1f / (i + 1); }
        float s = 0;
        for (int r = 0; r < n; r++) for (int i = 0; i < a.Length; i++) { a[i] = a[i] * 0.999f + b[i]; s += a[i]; }
        return s;
    }

    static double Ms(Action a) { var sw = Stopwatch.StartNew(); a(); return sw.Elapsed.TotalMilliseconds; }

    public static int Main()
    {
        Console.WriteLine($"PROBE START mono={Type.GetType("Mono.RuntimeStructs") != null} {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription} cpus={Environment.ProcessorCount} thread={Environment.CurrentManagedThreadId}");

        Check("interlocked", () =>
        {
            int a = 0; long b = 0; int c = 0; object gate = new();
            RunThreads(Threads, _ => { for (int i = 0; i < 200000; i++) { Interlocked.Increment(ref a); Interlocked.Add(ref b, 3); lock (gate) c++; } });
            int want = Threads * 200000;
            return a == want && b == 3L * want && c == want ? $"{a} {b} {c}" : $"BAD {a} {b} {c} want {want}";
        });
        Check("threadstatic", () =>
        {
            int bad = 0; t_value = 99;
            RunThreads(Threads, id => { t_value = id; for (int i = 0; i < 2000; i++) { if (t_value != id) Interlocked.Increment(ref bad); if (i % 500 == 0) Thread.Yield(); } });
            return bad == 0 && t_value == 99 ? "ok" : $"BAD {bad} {t_value}";
        });
        Check("monitor wait/pulse", () =>
        {
            var q = new Queue<int>(); long sum = 0; const int n = 20000;
            RunThreads(2, id =>
            {
                if (id == 0) for (int i = 1; i <= n; i++) lock (q) { q.Enqueue(i); Monitor.Pulse(q); }
                else for (int i = 0; i < n; i++) lock (q) { while (q.Count == 0) Monitor.Wait(q); sum += q.Dequeue(); }
            });
            return sum == (long)n * (n + 1) / 2 ? $"{sum}" : $"BAD {sum}";
        });
        Check("tasks", () =>
        {
            var d = new ConcurrentDictionary<int, int>();
            Task.WaitAll(Enumerable.Range(0, 200).Select(i => Task.Run(async () => { await Task.Yield(); d[i] = i * i; })).ToArray());
            Parallel.For(200, 400, i => d[i] = i * i);
            return d.Count == 400 && d.All(p => p.Value == p.Key * p.Key) ? "400" : $"BAD {d.Count}";
        });
        Check("exceptions", () =>
        {
            int caught = 0;
            RunThreads(Threads, id => { for (int i = 0; i < 200; i++) { try { Thrower(i); } catch (InvalidOperationException e) when (e.Message == i.ToString()) { Interlocked.Increment(ref caught); } finally { Interlocked.Increment(ref caught); } } });
            return caught == Threads * 400 ? $"{caught}" : $"BAD {caught}";
        });
        Check("gc pauses a loop without calls", () =>
        {
            bool stop = false; double worst = 0;
            var spinners = Enumerable.Range(0, 3).Select(i => new Thread(() => Spin((uint)i + 1, ref stop))).ToArray();
            foreach (var t in spinners) t.Start();
            Thread.Sleep(50);
            for (int i = 0; i < 50; i++) worst = Math.Max(worst, Ms(() => GC.Collect()));
            Volatile.Write(ref stop, true);
            foreach (var t in spinners) t.Join();
            return $"50 collections, slowest {worst:F1} ms";
        });
        Check("gc stress", () =>
        {
            int before = GC.CollectionCount(0); long checkedNodes = 0; int bad = 0;
            var shared = new Node[64]; var clock = Stopwatch.StartNew();
            RunThreads(Threads, id =>
            {
                var rnd = new Random(id);
                while (clock.ElapsedMilliseconds < 8000)
                {
                    Node head = null;
                    for (int i = 0; i < 200; i++) head = new Node { Next = head, Value = i, Pad = new byte[rnd.Next(8, 400)] };
                    int slot = rnd.Next(shared.Length);
                    var other = Interlocked.Exchange(ref shared[slot], head);
                    int want = 199, n = 0;
                    for (var p = other; p != null; p = p.Next) { if (p.Value != want-- || p.Pad.Length is < 8 or >= 400) Interlocked.Increment(ref bad); n++; }
                    if (other != null && n != 200) Interlocked.Increment(ref bad);
                    Interlocked.Add(ref checkedNodes, n);
                    if (id == 0 && rnd.Next(200) == 0) GC.Collect(2, GCCollectionMode.Forced, true, true);
                }
            });
            string s = $"{checkedNodes} objects checked, {GC.CollectionCount(0) - before} collections, {bad} bad";
            return bad == 0 ? s : "BAD " + s;
        });
        Check("speed", () =>
        {
            const int n = 5_000_000;
            Work(1000); MathWork(2);
            double one = Ms(() => Work(n)); double math = Ms(() => MathWork(3000));
            double four = Ms(() => RunThreads(Threads, _ => Work(n)));
            return $"integer {n / one / 1000:F0} M loops/s, float {3000 * 1024 / math / 1000:F0} M loops/s, 4 threads do 4x the work in {four / one:F2}x the time";
        });
#if SIDE_MODULE
        SideModule();
#endif
        Console.WriteLine($"PROBE DONE failures={s_failures}");
        return s_failures;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Thrower(int i) => throw new InvalidOperationException(i.ToString());
}
