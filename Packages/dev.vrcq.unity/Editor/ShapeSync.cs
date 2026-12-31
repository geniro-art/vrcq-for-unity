#if UNITY_EDITOR_WIN
using System;
using System.Linq;

namespace VRCQ.Editor
{
    // How the Global shape keys reach everyone else: each with a synced Float
    // of its own, or in turns through a few bits. A size is the number of keys
    // sent at a time.
    internal static class ShapeSync
    {
        internal const int Auto = 0, Direct = -1;

        // From the smallest to the fastest.
        internal static int[] Sizes(int count) => (count < 2 ? new int[0] : StepSync.Sizes(count, 10))
            .Where(n => StepSync.Cost(count, n) < count * ShapeKeys.FloatBits).Append(Direct).ToArray();

        internal static int Bits(int count, int size) => count == 0 ? 0
            : size == Direct ? count * ShapeKeys.FloatBits : StepSync.Cost(count, size);

        internal static float Cycle(int count, int size) => count == 0 || size == Direct ? 0 : StepSync.CycleOf(count, size);

        // The sizes that a setting allows. They change with the number of keys, so take the closest.
        internal static int[] Allowed(int count, int setting)
        {
            var sizes = Sizes(count);
            if (setting == Auto) return sizes;
            if (setting == Direct || sizes.Length == 1) return new[] { Direct };
            return new[] { sizes.Where(n => n != Direct).OrderBy(n => Math.Abs(n - setting)).ThenByDescending(n => n).First() };
        }

        internal static int Least(int count, int setting) => Allowed(count, setting).Min(n => Bits(count, n));

        // Shares the free bits between shape keys and the pose, so that the
        // slower of the two is as fast as possible.
        internal static (int size, PoseSync pose) Plan(int count, int setting, PoseSync pose, int room)
        {
            var pairs = (from size in Allowed(count, setting)
                from choice in pose == null ? new PoseSync[] { null } : pose.Choices()
                select (size, choice, bits: Bits(count, size) + (choice?.Bits ?? 0),
                    a: Cycle(count, size), b: choice?.Cycle ?? 0)).ToArray();
            var best = pairs.OrderBy(p => Math.Max(0, p.bits - room)).ThenBy(p => Math.Max(p.a, p.b)).ThenBy(p => p.a + p.b).ThenBy(p => p.bits).First();
            return (best.size, best.choice);
        }
    }
}
#endif
