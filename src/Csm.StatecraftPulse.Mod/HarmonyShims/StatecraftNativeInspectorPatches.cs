using System;
using System.Collections.Generic;
using System.Reflection;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Statecraft;
using Csm.Optimality.Shared;
using Csm.StatecraftPulse.Mod.NativeUI;
using HarmonyLib;
using UnityEngine;

namespace Csm.StatecraftPulse.Mod.HarmonyShims
{
    /// <summary>
    /// Guarded 2A soft-stacking Harmony patches for DLC 2 (CSM: Statecraft, Central Bank &amp; Civic Pulse):
    /// - Overlays.GetBuildingBar (3D bars) + Overlays.TurnOffAllOverlays (texture restore)
    /// - Census.ShowLotData &amp; UpdateDataBoxes (policies.text + adverse.text + 2-line CausalAnalyzer bottleneck)
    /// - CensusAgent.ShowAgentData (citizen political voice)
    /// - BudgetUI.UpdateBudgetUI + Budget.CalculateMonthlyCashFlow / CashIn / GetInflationScore (with YieldFlatTaxMultipliers)
    /// - News.HeadlineText &amp; LiveFigure (custom election/regime/unrest/festival headlines)
    /// </summary>
    internal static class StatecraftNativeInspectorPatches
    {
        private static readonly Dictionary<string, string> DynamicHeadlines =
            new Dictionary<string, string>(StringComparer.Ordinal);

        public static void RegisterAll(SGCodeMod mod, SafeHarmony safe)
        {
            // 1. Overlays: 3D bars + TurnOffAllOverlays texture restore
            safe.PatchPostfix(
                typeof(Overlays),
                "GetBuildingBar",
                StatecraftOverlayRegistrar.GetBuildingBarParameterTypes(),
                typeof(StatecraftOverlayRegistrar),
                nameof(StatecraftOverlayRegistrar.GetBuildingBar_Postfix),
                Priority.Low);

            RegisterTurnOffAllOverlaysPrefix(mod);

            // 2. Census (Lot Inspector)
            safe.PatchPostfix(
                typeof(Census),
                nameof(Census.ShowLotData),
                new[] { typeof(LotUnit) },
                typeof(StatecraftNativeInspectorPatches),
                nameof(Census_ShowLotData_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(Census),
                nameof(Census.UpdateDataBoxes),
                Type.EmptyTypes,
                typeof(StatecraftNativeInspectorPatches),
                nameof(Census_UpdateDataBoxes_Postfix),
                Priority.Low);

            // 3. CensusAgent (Citizen Political Voice)
            safe.PatchPostfix(
                typeof(CensusAgent),
                "ShowAgentData",
                new[] { typeof(TrafficAgent) },
                typeof(StatecraftNativeInspectorPatches),
                nameof(CensusAgent_ShowAgentData_Postfix),
                Priority.Low);

            // 4. Budget & BudgetUI (Central Bank / Credit Rating / Gini / Real World Tax)
            safe.PatchPostfix(
                typeof(BudgetUI),
                nameof(BudgetUI.UpdateBudgetUI),
                Type.EmptyTypes,
                typeof(StatecraftNativeInspectorPatches),
                nameof(BudgetUI_UpdateBudgetUI_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(Budget),
                nameof(Budget.CalculateMonthlyCashFlow),
                Type.EmptyTypes,
                typeof(StatecraftNativeInspectorPatches),
                nameof(Budget_CalculateMonthlyCashFlow_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(Budget),
                nameof(Budget.CashIn),
                Type.EmptyTypes,
                typeof(StatecraftNativeInspectorPatches),
                nameof(Budget_CashIn_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(Budget),
                nameof(Budget.GetInflationScore),
                Type.EmptyTypes,
                typeof(StatecraftNativeInspectorPatches),
                nameof(Budget_GetInflationScore_Postfix),
                Priority.Low);

            // 5. News (HeadlineText & LiveFigure)
            safe.PatchPostfix(
                typeof(News),
                "HeadlineText",
                new[] { typeof(string) },
                typeof(StatecraftNativeInspectorPatches),
                nameof(News_HeadlineText_Postfix),
                Priority.Low);

            safe.PatchPostfix(
                typeof(News),
                "LiveFigure",
                new[] { typeof(string) },
                typeof(StatecraftNativeInspectorPatches),
                nameof(News_LiveFigure_Postfix),
                Priority.Low);
        }

        public static void PublishNewsStory(string key, string headlineText)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(headlineText))
            {
                return;
            }

            DynamicHeadlines[key] = headlineText;
            try
            {
                News._?.RaisePlayerStory(key);
            }
            catch
            {
                // Ignore if News._ is not yet initialized.
            }
        }

        public static void LaunchCivicFireworks(int stars = 8)
        {
            try
            {
                Fireworks._?.Launch(Math.Clamp(stars, 3, 18));
            }
            catch
            {
                // Ignore if Fireworks._ is not active in scene.
            }
        }

        private static void RegisterTurnOffAllOverlaysPrefix(SGCodeMod mod)
        {
            try
            {
                Harmony? harmony = mod.Harmony;
                MethodInfo? target = AccessTools.Method(typeof(Overlays), nameof(Overlays.TurnOffAllOverlays), Type.EmptyTypes);
                MethodInfo? prefix = AccessTools.Method(typeof(StatecraftOverlayRegistrar), nameof(StatecraftOverlayRegistrar.TurnOffAllOverlays_Prefix));
                if (harmony != null && target != null && prefix != null)
                {
                    harmony.Patch(target, prefix: new HarmonyMethod(prefix) { priority = Priority.Normal });
                }
            }
            catch (Exception ex)
            {
                mod.LogWarning($"[SafeHarmony] Failed to prefix Overlays.TurnOffAllOverlays: {ex.Message}");
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void Census_ShowLotData_Postfix(Census __instance, LotUnit lu)
        {
            PopulateCensusFields(__instance, lu);
        }

        [HarmonyPriority(Priority.Low)]
        private static void Census_UpdateDataBoxes_Postfix(Census __instance)
        {
            if (__instance == null) return;
            PopulateCensusFields(__instance, __instance.GetCurrentCensusLot());
        }

        private static void PopulateCensusFields(Census census, LotUnit? lot)
        {
            StatecraftPulseMod? mod = StatecraftPulseMod.Instance;
            if (mod == null || !mod.Settings.EnableNativeInspectors || census == null || lot == null || lot.data == null)
            {
                return;
            }

            try
            {
                if (census.policies != null)
                {
                    string policySummary = mod.Engine.FormatCensusPolicySummary(lot.data.center.x, lot.data.center.z);
                    if (mod.Services.CustomLotSlots.TryGetValue(lot.data.lotIndex, out int customSlot))
                    {
                        policySummary = $"[{StatecraftServiceRegistrar.GetSlotLabel(customSlot)}] {policySummary}";
                    }

                    census.policies.text = policySummary;
                    if (!census.policies.gameObject.activeSelf)
                    {
                        census.policies.gameObject.SetActive(true);
                    }
                }

                if (census.adverse != null)
                {
                    string bottleneck = FormatTwoLineBottleneck(mod);
                    string unrestNote = mod.Engine.State.UnrestLevel >= UnrestLevel.Protest
                        ? $"Unrest: {mod.Engine.State.UnrestLevel} ({mod.Engine.State.UnrestScoreBp / 100.0:0.0}%)"
                        : "Civic Order: Stable";

                    string existing = census.adverse.text ?? string.Empty;
                    if (existing == "-" || existing == "N/A" || string.IsNullOrWhiteSpace(existing))
                    {
                        census.adverse.text = $"{unrestNote}\n{bottleneck}";
                    }
                    else if (existing.IndexOf("Bottleneck:", StringComparison.Ordinal) < 0)
                    {
                        census.adverse.text = $"{existing}\n{unrestNote} | {bottleneck}";
                    }
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Census.InspectorInjection", ex);
            }
        }

        private static string FormatTwoLineBottleneck(StatecraftPulseMod mod)
        {
            IReadOnlyList<CausalChain> chains = mod.LatestCausalAlerts;
            if (chains == null || chains.Count == 0)
            {
                return "Bottleneck: None (macros within target band)";
            }

            CausalChain top = chains[0];
            string line1 = $"Bottleneck [{top.Severity}]: {top.RootCause}";
            string line2 = $"Action: {top.SuggestedAction}";
            return $"{line1}\n{line2}";
        }

        [HarmonyPriority(Priority.Low)]
        private static void CensusAgent_ShowAgentData_Postfix(CensusAgent __instance, TrafficAgent _ta)
        {
            StatecraftPulseMod? mod = StatecraftPulseMod.Instance;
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
                    __instance.opinion.text = string.IsNullOrEmpty(existing) ? voice : existing + "\n" + voice;
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("CensusAgent.ShowAgentData", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void BudgetUI_UpdateBudgetUI_Postfix(BudgetUI __instance)
        {
            StatecraftPulseMod? mod = StatecraftPulseMod.Instance;
            if (mod == null || !mod.Settings.EnableNativeInspectors || __instance == null)
            {
                return;
            }

            try
            {
                StatecraftState st = mod.Engine.State;
                string taxMode = mod.Settings.YieldFlatTaxMultipliers ? "Complement(Yield)" : "Full";
                string rating = st.CentralBank.CreditRating.ToString();
                string gini = (st.GiniBp / 10000.0).ToString("0.00");
                string infl = (st.CentralBank.AnnualizedInflationBp / 100.0).ToString("0.0");

                if (__instance.debtToGdp != null)
                {
                    string tag = $" [{rating} | Gini {gini}]";
                    string txt = __instance.debtToGdp.text ?? string.Empty;
                    if (txt.IndexOf("Gini", StringComparison.Ordinal) < 0)
                    {
                        __instance.debtToGdp.text = txt + tag;
                    }
                }

                if (__instance.lossToInflation != null)
                {
                    string tag = $" (CB {infl}% | Tax:{taxMode})";
                    string txt = __instance.lossToInflation.text ?? string.Empty;
                    if (txt.IndexOf("CB ", StringComparison.Ordinal) < 0)
                    {
                        __instance.lossToInflation.text = txt + tag;
                    }
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("BudgetUI.UpdateBudgetUI", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void Budget_CalculateMonthlyCashFlow_Postfix(Budget __instance, ref double __result)
        {
            StatecraftPulseMod? mod = StatecraftPulseMod.Instance;
            if (mod == null || !mod.Settings.EnablePolicyFiscalEffects || __instance == null)
            {
                return;
            }

            try
            {
                StatecraftTickResult? tick = mod.LatestTickResult;
                if (tick == null) return;

                bool yieldFlatTax = mod.Settings.YieldFlatTaxMultipliers;
                double baseTax = Math.Max(0.0, __instance.totalTaxRevenue);
                double taxDelta = yieldFlatTax ? 0.0 : baseTax * (tick.TaxRevenueModifierBp / 10000.0);
                double policyUpkeep = yieldFlatTax ? 0.0 : tick.MonthlyPolicyUpkeepMinor / 100.0;
                double bondSpreadMonthly = Math.Max(0.0, __instance.debtTotal) * (tick.BondInterestSpreadBp / 10000.0) / 12.0;

                __result += taxDelta - policyUpkeep - bondSpreadMonthly;
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Budget.CalculateMonthlyCashFlow", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void Budget_CashIn_Postfix(Budget __instance)
        {
            StatecraftPulseMod? mod = StatecraftPulseMod.Instance;
            if (mod == null || !mod.Settings.EnablePolicyFiscalEffects || __instance == null)
            {
                return;
            }

            try
            {
                StatecraftTickResult? tick = mod.LatestTickResult;
                if (tick == null) return;

                bool yieldFlatTax = mod.Settings.YieldFlatTaxMultipliers;
                double baseTax = Math.Max(0.0, __instance.totalTaxRevenue);
                double taxDelta = yieldFlatTax ? 0.0 : baseTax * (tick.TaxRevenueModifierBp / 10000.0);
                double policyUpkeep = yieldFlatTax ? 0.0 : tick.MonthlyPolicyUpkeepMinor / 100.0;
                double bondSpreadMonthly = Math.Max(0.0, __instance.debtTotal) * (tick.BondInterestSpreadBp / 10000.0) / 12.0;

                __instance.balance += taxDelta - policyUpkeep - bondSpreadMonthly;

                int currentMonth = mod.LatestMacro.MonthIndex;
                long printMinor = tick.MoneyPrintedThisMonthMinor;
                if (printMinor > 0L && mod.LastMoneyPrintMonthCredited != currentMonth)
                {
                    __instance.balance += (printMinor / 100.0);
                    mod.LastMoneyPrintMonthCredited = currentMonth;
                }
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Budget.CashIn", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void Budget_GetInflationScore_Postfix(ref float __result)
        {
            StatecraftPulseMod? mod = StatecraftPulseMod.Instance;
            if (mod == null || !mod.Settings.EnablePolicyFiscalEffects)
            {
                return;
            }

            try
            {
                float cbInflation = mod.Engine.State.CentralBank.AnnualizedInflationBp / 100f;
                __result = Mathf.Clamp((__result * 0.65f) + (cbInflation * 0.35f), 0f, 100f);
            }
            catch (Exception ex)
            {
                mod.SafeHarmony?.ThrottledLogError("Budget.GetInflationScore", ex);
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void News_HeadlineText_Postfix(string key, ref string __result)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (DynamicHeadlines.TryGetValue(key, out string? custom))
            {
                __result = custom;
            }
        }

        [HarmonyPriority(Priority.Low)]
        private static void News_LiveFigure_Postfix(string key, ref string? __result)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (DynamicHeadlines.ContainsKey(key))
            {
                __result = null;
            }
        }
    }
}
