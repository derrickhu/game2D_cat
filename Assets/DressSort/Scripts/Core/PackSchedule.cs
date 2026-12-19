using System;

namespace DressSort
{
    public enum PackRule { Classic, Gentle, Pair, Priority, Pure }

    // Each lorry is a self-contained puzzle. No inventory, retry count or video input.
    public readonly struct PackOrder
    {
        public readonly int Seed;
        public readonly PackRule Rule;
        public readonly int Steps;

        public PackOrder(int seed, PackRule rule, int steps)
        {
            Seed = seed;
            Rule = rule;
            Steps = steps;
        }

        public const int FreeTrips = 2;
        public const int BonusTrip = FreeTrips + 1;
        // The extra departure reuses the first set of dresses and material rewards.
        public static int Theme(int trip) => trip == BonusTrip ? 1 : trip;

        // Monday to Sunday. Two free departures per day, four stops per departure.
        static readonly PackOrder[,] Orders =
        {
            { new PackOrder(8011, PackRule.Classic, 13), new PackOrder(12742, PackRule.Gentle, 28), new PackOrder(17960, PackRule.Priority, 26), new PackOrder(21144, PackRule.Pair, 45) },
            { new PackOrder(8732, PackRule.Gentle, 16), new PackOrder(14359, PackRule.Pure, 19), new PackOrder(17356, PackRule.Pair, 30), new PackOrder(21889, PackRule.Priority, 47) },
            { new PackOrder(8717, PackRule.Gentle, 18), new PackOrder(13337, PackRule.Pair, 21), new PackOrder(18264, PackRule.Pure, 28), new PackOrder(21907, PackRule.Priority, 43) },
            { new PackOrder(9135, PackRule.Pair, 11), new PackOrder(13794, PackRule.Priority, 17), new PackOrder(18258, PackRule.Pure, 32), new PackOrder(20071, PackRule.Classic, 46) },
            { new PackOrder(9643, PackRule.Priority, 16), new PackOrder(12336, PackRule.Classic, 18), new PackOrder(17260, PackRule.Pair, 31), new PackOrder(22268, PackRule.Pure, 41) },
            { new PackOrder(10214, PackRule.Pure, 12), new PackOrder(12598, PackRule.Gentle, 28), new PackOrder(17822, PackRule.Priority, 32), new PackOrder(21336, PackRule.Pair, 45) },
            { new PackOrder(8600, PackRule.Gentle, 18), new PackOrder(14350, PackRule.Pure, 21), new PackOrder(17915, PackRule.Priority, 32), new PackOrder(21216, PackRule.Pair, 42) },
            { new PackOrder(9646, PackRule.Priority, 12), new PackOrder(13172, PackRule.Pair, 20), new PackOrder(18267, PackRule.Pure, 34), new PackOrder(20377, PackRule.Classic, 39) },
            { new PackOrder(9405, PackRule.Pair, 13), new PackOrder(13809, PackRule.Priority, 19), new PackOrder(16238, PackRule.Classic, 29), new PackOrder(22388, PackRule.Pure, 47) },
            { new PackOrder(10265, PackRule.Pure, 11), new PackOrder(12781, PackRule.Gentle, 27), new PackOrder(17347, PackRule.Pair, 33), new PackOrder(21922, PackRule.Priority, 50) },
            { new PackOrder(9670, PackRule.Priority, 13), new PackOrder(12658, PackRule.Gentle, 27), new PackOrder(17170, PackRule.Pair, 26), new PackOrder(22265, PackRule.Pure, 43) },
            { new PackOrder(9147, PackRule.Pair, 11), new PackOrder(14278, PackRule.Pure, 17), new PackOrder(17945, PackRule.Priority, 28), new PackOrder(20161, PackRule.Classic, 47) },
            { new PackOrder(10178, PackRule.Pure, 12), new PackOrder(13430, PackRule.Pair, 19), new PackOrder(17819, PackRule.Priority, 36), new PackOrder(20266, PackRule.Classic, 45) },
            { new PackOrder(8849, PackRule.Gentle, 17), new PackOrder(13869, PackRule.Priority, 18), new PackOrder(18354, PackRule.Pure, 29), new PackOrder(21363, PackRule.Pair, 38) },
        };

        public static int Route(DayOfWeek day, int trip)
        {
            if (trip < 1 || trip > BonusTrip) throw new ArgumentOutOfRangeException(nameof(trip));
            // Borrow a solved route from three days earlier so the extra trip has a fresh board.
            int weekday = ((int)day + 6) % 7;
            if (trip == BonusTrip) weekday = (weekday + 4) % 7;
            return weekday * FreeTrips + Theme(trip) - 1;
        }

        public static PackOrder For(int route, int car) => Orders[route, car];
    }
}
