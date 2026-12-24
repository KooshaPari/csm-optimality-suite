using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.Statecraft
{
    /// <summary>Physical slots, not civic logical ids. World.GodLoop has 32 service lists.</summary>
    public static class CivicServiceSlotPolicy
    {
        // Connected City 1.13.0: TowerService=29, Service=30. ButtonKey=250 is
        // prop-tool UI only, never a serviceTypeData index. 8/15 are donor presets,
        // 13/15 vanilla utility cost lookups, not custom service claims.
        public static bool IsReserved(int slot) =>
            slot < 0 || slot >= 32 || (slot >= 16 && slot <= 22) || slot == 29 || slot == 30;

        // DLC 1 leaves this preferred three-slot civic pool available in either load order.
        public static bool IsCivicPreferred(int slot) => slot == 27 || slot == 28 || slot == 31;

        public static int[] Discover(int length, Func<int, bool> isFree)
        {
            var result = new List<int>(3);
            foreach (int slot in new[] { 27, 28, 31 })
                if (slot < length && isFree(slot)) result.Add(slot);
            for (int slot = 0; slot < Math.Min(length, 32) && result.Count < 3; slot++)
                if (!IsReserved(slot) && !result.Contains(slot) && isFree(slot)) result.Add(slot);
            return result.ToArray();
        }
    }
}
