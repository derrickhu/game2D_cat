// Compile with the editor's mcs -langversion:latest, PackBoard.cs and PackSchedule.cs.
// Only move choices vary. Keep legacy cases as the control for the weekly orders.
using System;
using System.Collections.Generic;
using System.Reflection;
using DressSort;

static class CheckPack
{
    enum Policy { Random, EarlyRefill, MergeFirst, OneRescue, Reference }
    static readonly Func<PackBoard, HashSet<string>, bool> ReferenceStep =
        (Func<PackBoard, HashSet<string>, bool>)Delegate.CreateDelegate(
            typeof(Func<PackBoard, HashSet<string>, bool>),
            typeof(PackBoard).GetMethod("BotStep", BindingFlags.Static | BindingFlags.NonPublic));

    static bool Pour(PackBoard b, Random rng, bool random)
    {
        int best = 0, source = -1, target = -1;
        for (int from = 0; from < PackBoard.ColumnCount; from++)
        for (int to = 0; to < PackBoard.ColumnCount; to++)
        {
            if (!b.CanMove(from, to)) continue;
            int size = b.PourCount(from, to);
            bool empty = b.Column(to).Count == 0;
            if (!random && empty && b.Column(from).Count == size) continue;
            if (!random && size < b.GroupSize(from) && b.Column(to).Count != b.GroupSize(to)) continue;
            int score = random ? rng.Next(1, 100000)
                : empty ? rng.Next(1, 6) : rng.Next(6, 41) + size;
            if (score <= best) continue;
            best = score;
            source = from;
            target = to;
        }
        if (source < 0) return false;
        b.Tap(source);
        return b.Tap(target) == PackBoard.TapResult.Moved;
    }

    public static void Main(string[] args)
    {
        // Optional: use a disjoint set of choices for out-of-sample validation.
        int offset = args.Length > 0 ? int.Parse(args[0]) : 9300;
        int runs = args.Length > 1 ? int.Parse(args[1]) : 100;
        for (int index = -2; index < 14; index++)
            Run(index, offset, runs);
    }

    static void Run(int index, int offset, int runs)
    {
        int trip = (index + 2) % 2 + 1;
        string route = index < 0 ? "old" + trip : "day" + (1 + index / 2) + "." + trip;
        foreach (Policy policy in Enum.GetValues(typeof(Policy)))
        {
            int trials = policy == Policy.Reference ? 1 : runs;
            int[] arrivals = new int[PackBoard.CarCount];
            int timeouts = 0, steps = 0, jams = 0;
            for (int i = 1; i <= trials; i++)
            {
                var b = index < 0 ? new PackBoard(5, PackBoard.SeedForTrip(trip))
                    : PackBoard.RestoreDaily(5, (DayOfWeek)((1 + index / 2) % 7), trip, null);
                var rng = new Random(offset + i);
                var seen = new HashSet<string>();
                bool rescued = false;
                for (int step = 0; step < 400 && !b.Won; step++)
                {
                    if (b.IsStuck)
                    {
                        if (rescued || policy != Policy.OneRescue) break;
                        bool needsRoom = b.SpaceBlocked;
                        if (b.CanExtend) b.Extend();
                        if (needsRoom) b.UnlockAd();
                        if (b.IsStuck) throw new Exception("Rescue failed " + route);
                        rescued = true;
                        seen.Clear();
                        continue;
                    }
                    if (b.CanBoard)
                    {
                        b.BoardAll();
                        seen.Clear();
                        continue;
                    }
                    if (policy == Policy.Random)
                    {
                        if (!b.CanRefill || rng.Next(3) != 0)
                            if (Pour(b, rng, true)) continue;
                    }
                    else
                    {
                        if (policy == Policy.EarlyRefill && b.CanRefill && rng.Next(10) == 0)
                        {
                            b.Refill();
                            continue;
                        }
                        if (policy != Policy.Reference && rng.Next(3) != 0 && Pour(b, rng, false)) continue;
                        if (ReferenceStep(b, seen)) continue;
                    }
                    if (b.CanRefill) b.Refill();
                }
                if (!b.Won && !b.IsStuck) timeouts++;
                if (b.IsStuck)
                {
                    if (b.OutOfSteps) steps++;
                    else jams++;
                }
                for (int stage = 0; stage < b.Car; stage++) arrivals[stage]++;
                if (policy == Policy.Reference)
                {
                    if (!b.Won) throw new Exception("No reference win " + route);
                    Console.WriteLine("{0} moves={1} refills={2} path={3}", route, b.Moves, b.Refills, b.Checkpoint);
                }
            }
            Console.WriteLine("{0} policy={1} runs={2} cars={3} timeouts={4} steps={5} blocked={6}",
                route, policy, trials, string.Join("/", arrivals), timeouts, steps, jams);
        }
    }
}
