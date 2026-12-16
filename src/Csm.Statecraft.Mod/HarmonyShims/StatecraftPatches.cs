using System;
using Csm.Optimality.Core.Statecraft;
using Csm.Optimality.Shared;
using HarmonyLib;
using UnityEngine;

namespace Csm.Statecraft.Mod.HarmonyShims
{
    /// <summary>
    /// Guarded 2A soft-stacking Harmony postfixes for CSM: Statecraft.
    /// Every target method is verified against Assembly-CSharp.dll metadata, resolved with AccessTools.Method
    /// null guards, registered at Priority.Low, applies additive deltas only, and wraps its body in try/catch.
    /// In Complement Mode (YieldFlatTaxMultipliers = true), flat policy tax/upkeep scaling yields to external
    /// policy/budget overhauls while Central Bank yield-curve spreads, inflation, QE, Census voice, and
    /// spatial lot-bound ordinances remain active.
    /// </summary>
    internal static class StatecraftPatches
    {
        public static void RegisterAll(SafeHarmony safe)
        {
            safe.PatchPostfix(
                typeof(Budget),
                nameof(Budget.CalculateMonthlyCashFlow),
                Type.EmptyTypes,
                typeof(StatecraftPatches),
                nameof(Budget_CalculateMonthlyCashFlow_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(Budget),
                nameof(Budget.CashIn),
                Type.EmptyTypes,
                typeof(StatecraftPatches),
                nameof(Budget_CashIn_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(Budget),
                nameof(Budget.GetInflationScore),
                Type.EmptyTypes,
                typeof(StatecraftPatches),
                nameof(Budget_GetInflationScore_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(Economy),
                nameof(Economy.ComputeAndAddResidentialDemand),
                Type.EmptyTypes,
                typeof(StatecraftPatches),
                nameof(Economy_ComputeAndAddResidentialDemand_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(Economy),
                nameof(Economy.ComputeAndAddBusinessDemand),
                Type.EmptyTypes,
                typeof(StatecraftPatches),
                nameof(Economy_ComputeAndAddBusinessDemand_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(Economy),
                nameof(Economy.MoveDemandBetweenClasses),
                Type.EmptyTypes,
                typeof(StatecraftPatches),
                nameof(Economy_MoveDemandBetweenClasses_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(LotUtils),
                nameof(LotUtils.UpdateRealtimeStats),
                new[] { typeof(LotUnit), typeof(Color) },
                typeof(StatecraftPatches),
                nameof(LotUtils_UpdateRealtimeStats_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(LotUtils),
                nameof(LotUtils.GetLandValueScore),
                new[] { typeof(LotUnit), typeof(Color) },
                typeof(StatecraftPatches),
                nameof(LotUtils_GetLandValueScore_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(LotUtils),
                nameof(LotUtils.UpdateQualityOfLifeScore),
                new[] { typeof(LotUnit) },
                typeof(StatecraftPatches),
                nameof(LotUtils_UpdateQualityOfLifeScore_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(Census),
                nameof(Census.UpdateDataBoxes),
                Type.EmptyTypes,
                typeof(StatecraftPatches),
                nameof(Census_UpdateDataBoxes_Postfix),
                Priority.Low);

            // CensusAgent.ShowAgentDataEndOfFrame is a coroutine calling private void ShowAgentData(TrafficAgent _ta).
            safe.PatchPostfix(
                typeof(CensusAgent),
                "ShowAgentData",
                new[] { typeof(TrafficAgent) },
                typeof(StatecraftPatches),
                nameof(CensusAgent_ShowAgentData_Postfix),
                Priority.Low);
        }

        [HarmonyPriority(Priority.Low)]
        private static void Budget_CalculateMonthlyCashFlow_Postfix(Budget __instance, ref double __result)
        {
            StatecraftMod? mod = StatecraftMod.Instance;
            if (mod == null || !mod.Settings.EnablePolicyFiscalEffects || __instance == null)
            {
                return;
            }

            try
            {
                StatecraftTickResult? tick = mod.LatestTickResult;
                if (tick == null)
                {
                    return;
                }

                bool yieldFlatTax = mod.Settings.YieldFlatTaxMultipliers;
                double baseTax = Math.Max(0.0, __instance.totalTaxRevenue);
                double taxDelta = yieldFlatTax ? 0.0 : baseTax * (tick.TaxRevenueModifierBp / 10000.0);
                double policyUpkeep = yieldFlatTax ? 0.0 : tick.MonthlyPolicyUpkeepMinor / 100.0;

                // Central Bank sovereign bond spread always applies (unique monetary/credit yield-curve mechanic)
                double bondSpreadMonthly = Math.Max(0.0, __instance.debtTotal) * (tick.BondInterestSpreadBp / 10000.0) / 12.0;

                double expenseDelta = policyUpkeep + bondSpreadMonthly;
                double netDelta = taxDelta - expenseDelta;

                if (Math.Abs(taxDelta) > 0.001)
                {
                    __instance.totalTaxRevenue = Math.Max(0.0, __instance.totalTaxRevenue + taxDelta);
                }

                if (Math.Abs(expenseDelta) > 0.001)
                {
                    __instance.totalExpenses = Math.Max(0.0, __instance.totalExpenses + expenseDelta);
                }

                if (Math.Abs(netDelta) > 0.001)
                {
                    __instance.monthlyCashFlow += netDelta;
                    __result += netDelta;
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Budget.CalculateMonthlyCashFlow", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void Budget_CashIn_Postfix(Budget __instance)
        {
            StatecraftMod? mod = StatecraftMod.Instance;
            if (mod == null || !mod.Settings.EnablePolicyFiscalEffects || __instance == null)
            {
                return;
            }

            try
            {
                StatecraftTickResult? tick = mod.LatestTickResult;
                if (tick == null || tick.MoneyPrintedThisMonthMinor <= 0L)
                {
                    return;
                }

                int month = World._ != null ? World._.totalMonths : mod.LatestMacro.MonthIndex;
                if (mod.LastMoneyPrintMonthCredited == month)
                {
                    return;
                }

                mod.LastMoneyPrintMonthCredited = month;
                __instance.balance += tick.MoneyPrintedThisMonthMinor / 100.0;
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Budget.CashIn", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void Budget_GetInflationScore_Postfix(Budget __instance, ref float __result)
        {
            StatecraftMod? mod = StatecraftMod.Instance;
            if (mod == null || !mod.Settings.EnablePolicyFiscalEffects || __instance == null)
            {
                return;
            }

            try
            {
                int inflationBp = mod.Engine.State.CentralBank.AnnualizedInflationBp;
                // Baseline 200 bp (2.0%): higher Statecraft inflation reduces inflation score softly
                float excessPct = (inflationBp - 200) / 100f;
                if (Math.Abs(excessPct) > 0.01f)
                {
                    __result = Mathf.Clamp(__result - (excessPct * 2.5f), 0f, 100f);
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Budget.GetInflationScore", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void Economy_ComputeAndAddResidentialDemand_Postfix(Economy __instance)
        {
            StatecraftMod? mod = StatecraftMod.Instance;
            if (mod == null || !mod.Settings.EnableDemandAndMobilityEffects || __instance == null)
            {
                return;
            }

            try
            {
                StatecraftTickResult? tick = mod.LatestTickResult;
                if (tick == null)
                {
                    return;
                }

                int modifierBp = tick.ResidentialDemandModifierBp;
                if (mod.Settings.EnableUnrestAndStrikes && tick.UnrestLevel >= UnrestLevel.Protest)
                {
                    modifierBp -= ((int)tick.UnrestLevel - 1) * 200;
                }

                if (modifierBp != 0)
                {
                    float scale = Math.Max(10f, Math.Abs(__instance.residentialDemand));
                    __instance.residentialDemand += scale * (modifierBp / 10000f) * 0.25f;
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Economy.ComputeAndAddResidentialDemand", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void Economy_ComputeAndAddBusinessDemand_Postfix(Economy __instance)
        {
            StatecraftMod? mod = StatecraftMod.Instance;
            if (mod == null || !mod.Settings.EnableDemandAndMobilityEffects || __instance == null)
            {
                return;
            }

            try
            {
                StatecraftTickResult? tick = mod.LatestTickResult;
                if (tick == null)
                {
                    return;
                }

                int modifierBp = tick.BusinessDemandModifierBp;
                if (mod.Settings.EnableUnrestAndStrikes && tick.UnrestLevel >= UnrestLevel.Strike)
                {
                    modifierBp -= tick.UnrestLevel == UnrestLevel.Riot ? 800 : 400;
                }

                if (modifierBp != 0)
                {
                    float cScale = Math.Max(10f, Math.Abs(__instance.commercialDemand));
                    float iScale = Math.Max(10f, Math.Abs(__instance.industrialDemand));
                    float factor = (modifierBp / 10000f) * 0.25f;
                    __instance.commercialDemand += cScale * factor;
                    __instance.industrialDemand += iScale * factor;
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Economy.ComputeAndAddBusinessDemand", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void Economy_MoveDemandBetweenClasses_Postfix(Economy __instance)
        {
            StatecraftMod? mod = StatecraftMod.Instance;
            if (mod == null || !mod.Settings.EnableDemandAndMobilityEffects || __instance == null)
            {
                return;
            }

            try
            {
                StatecraftTickResult? tick = mod.LatestTickResult;
                if (tick == null || tick.SocialMobilityModifierBp == 0)
                {
                    return;
                }

                float mult = tick.SocialMobilityModifierBp / 10000f;
                if (__instance.lastLCToMCTransfer > 0f)
                {
                    __instance.lastLCToMCTransfer = Math.Max(0f, __instance.lastLCToMCTransfer * (1f + mult));
                }

                if (__instance.lastMCToUCTransfer > 0f)
                {
                    __instance.lastMCToUCTransfer = Math.Max(0f, __instance.lastMCToUCTransfer * (1f + mult));
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Economy.MoveDemandBetweenClasses", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void LotUtils_UpdateRealtimeStats_Postfix(LotUnit lu, Color areaData)
        {
            StatecraftMod? mod = StatecraftMod.Instance;
            if (mod == null || !mod.Settings.EnableDemandAndMobilityEffects || lu == null || lu.data == null)
            {
                return;
            }

            try
            {
                StatecraftTickResult? tick = mod.LatestTickResult;
                DistrictModifiers dist = mod.Engine.GetDistrictModifiersAt(lu.data.center.x, lu.data.center.z);

                int secBp = (tick != null ? tick.SecurityModifierBp : 0) + dist.SecurityBp;
                int prodBp = (tick != null ? tick.ProductivityModifierBp : 0) + dist.ProductivityBp;

                if (mod.Settings.EnableUnrestAndStrikes && tick != null && tick.UnrestLevel >= UnrestLevel.Strike)
                {
                    prodBp -= tick.UnrestLevel == UnrestLevel.Riot ? 1200 : 600;
                    secBp -= tick.UnrestLevel == UnrestLevel.Riot ? 1000 : 400;
                }

                if (secBp != 0)
                {
                    lu.realtime.security = Mathf.Clamp(lu.realtime.security + (secBp / 100f), 0f, 100f);
                }

                if (prodBp != 0)
                {
                    lu.realtime.productivity = Mathf.Clamp(lu.realtime.productivity + (prodBp / 100f), 0f, 100f);
                }

                if (dist.RentCapBp > 0 && lu.realtime.propertyRent > 0f)
                {
                    float reduction = Math.Clamp(dist.RentCapBp / 10000f, 0f, 0.45f);
                    lu.realtime.propertyRent = Mathf.Max(0f, lu.realtime.propertyRent * (1f - reduction));
                    lu.realtime.landAffordable = Mathf.Clamp(lu.realtime.landAffordable + (reduction * 20f), 0f, 100f);
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("LotUtils.UpdateRealtimeStats", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void LotUtils_GetLandValueScore_Postfix(LotUnit lu, Color areaData, ref float __result)
        {
            StatecraftMod? mod = StatecraftMod.Instance;
            if (mod == null || !mod.Settings.EnableDemandAndMobilityEffects || lu == null || lu.data == null)
            {
                return;
            }

            try
            {
                StatecraftTickResult? tick = mod.LatestTickResult;
                DistrictModifiers dist = mod.Engine.GetDistrictModifiersAt(lu.data.center.x, lu.data.center.z);
                int lvBp = (tick != null ? tick.LandValueModifierBp : 0) + dist.LandValueBp;
                if (lvBp != 0)
                {
                    __result = Mathf.Clamp(__result + (lvBp / 100f), 0f, 100f);
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("LotUtils.GetLandValueScore", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void LotUtils_UpdateQualityOfLifeScore_Postfix(LotUnit lu)
        {
            StatecraftMod? mod = StatecraftMod.Instance;
            if (mod == null || !mod.Settings.EnableDemandAndMobilityEffects || lu == null || lu.data == null)
            {
                return;
            }

            try
            {
                StatecraftTickResult? tick = mod.LatestTickResult;
                DistrictModifiers dist = mod.Engine.GetDistrictModifiersAt(lu.data.center.x, lu.data.center.z);
                int qolBp = (tick != null ? tick.QoLModifierBp : 0) + dist.QoLBp;
                if (qolBp != 0)
                {
                    lu.realtime.qualityOfLife = Mathf.Clamp(lu.realtime.qualityOfLife + (qolBp / 100f), 0f, 100f);
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("LotUtils.UpdateQualityOfLifeScore", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void Census_UpdateDataBoxes_Postfix(Census __instance)
        {
            StatecraftMod? mod = StatecraftMod.Instance;
            if (mod == null || !mod.Settings.EnableCensusPolicyDisplay || __instance == null || __instance.policies == null)
            {
                return;
            }

            try
            {
                LotUnit? lot = __instance.GetCurrentCensusLot();
                if (lot == null || lot.data == null)
                {
                    return;
                }

                string summary = mod.Engine.FormatCensusPolicySummary(lot.data.center.x, lot.data.center.z);
                __instance.policies.text = summary;
                if (!__instance.policies.gameObject.activeSelf)
                {
                    __instance.policies.gameObject.SetActive(true);
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Census.UpdateDataBoxes", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void CensusAgent_ShowAgentData_Postfix(CensusAgent __instance, TrafficAgent _ta)
        {
            StatecraftMod? mod = StatecraftMod.Instance;
            if (mod == null || !mod.Settings.EnableCitizenPoliticalVoice || __instance == null || __instance.opinion == null)
            {
                return;
            }

            try
            {
                int classTier = 1;
                int eduBp = 5500;
                if (LotManager._ != null && _ta.homeLotIndex >= 0)
                {
                    LotUnit? home = LotManager._.GetLot(_ta.homeLotIndex);
                    if (home != null && home.data != null)
                    {
                        EstateType est = (EstateType)home.data.estate;
                        classTier = est == EstateType.LC || est == EstateType.INF ? 0 : (est == EstateType.UC ? 2 : 1);
                        eduBp = Math.Clamp((int)Math.Round(home.data.education * 100f), 0, 10000);
                    }
                }

                string voice = mod.Engine.DescribeCitizenPoliticalVoice(_ta.allAgentsIndex, classTier, eduBp);
                string existing = __instance.opinion.text ?? string.Empty;
                if (existing.IndexOf(voice, StringComparison.Ordinal) < 0)
                {
                    __instance.opinion.text = string.IsNullOrEmpty(existing)
                        ? voice
                        : existing + "\n" + voice;
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("CensusAgent.ShowAgentData", ex);
            }
        }
    }
}
