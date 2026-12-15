using System;
using Csm.Optimality.Shared;
using HarmonyLib;
namespace Csm.RealEconomy.Mod.HarmonyShims
{
    /// <summary>
    /// Guarded 2A soft-stacking Harmony postfix for CSM: Real Economy & Lifelines.
    /// Applies net customs tariff revenue, guest worker payroll tax, export surplus,
    /// import surcharges, and circular waste operating costs additively at Priority.Low.
    /// </summary>
    internal static class RealEconomyPatches
    {
        public static void RegisterAll(SafeHarmony safe)
        {
            safe.PatchPostfix(
                typeof(Budget),
                nameof(Budget.CalculateMonthlyCashFlow),
                Type.EmptyTypes,
                typeof(RealEconomyPatches),
                nameof(Budget_CalculateMonthlyCashFlow_Postfix),
                Priority.Low);
        }
        [HarmonyPriority(Priority.Low)]
        private static void Budget_CalculateMonthlyCashFlow_Postfix(Budget __instance, ref double __result)
        {
            RealEconomyMod? mod = RealEconomyMod.Instance;
            if (mod == null || !mod.Settings.EnableFiscalBudgetPatch || __instance == null)
            {
                return;
            }
            try
            {
                double revenueDollars = mod.LatestMonthlyRevenueMinor / 100.0;
                double expenseDollars = mod.LatestMonthlyExpenseMinor / 100.0;
                double netDelta = revenueDollars - expenseDollars;
                if (Math.Abs(netDelta) > 0.001)
                {
                    if (revenueDollars > 0.0)
                    {
                        __instance.totalTaxRevenue += revenueDollars;
                    }
                    if (expenseDollars > 0.0)
                    {
                        __instance.totalExpenses += expenseDollars;
                    }
                    __instance.monthlyCashFlow += netDelta;
                    __result += netDelta;
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Budget.CalculateMonthlyCashFlow", ex);
            }
        }
    }
}