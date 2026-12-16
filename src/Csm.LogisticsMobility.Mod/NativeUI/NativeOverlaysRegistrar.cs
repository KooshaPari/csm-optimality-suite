using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.LogisticsMobility.Mod.NativeUI
{
    /// <summary>
    /// Overlay support for mod indicators (Indicator >= 100).
    /// Verified against the decompiled Assembly-CSharp:
    /// - Overlays._ (public static Overlays _), Overlays.overlaySpriteGroup (public ButtonSpriteGroup),
    ///   ButtonSpriteGroup.buttons (public GroupButton[]), GroupButton { buttonID, button, activeSprite, inactiveSprite },
    ///   ButtonSpriteGroup.SelectButton(string), Overlays.overlayType (public Indicator).
    /// - Overlays.DisplayBuildingBars(Indicator, string) is PRIVATE; invoked by exact-signature reflection
    ///   (the same method every vanilla Display* click handler calls).
    /// - Overlays.GetBuildingBar postfix (f9a59f2) supplies per-lot scores via SetLotScore.
    /// </summary>
    public static class NativeOverlaysRegistrar
    {
        public const int ModIndicatorMin = 100;
        public const string ModOverlayId = "CsmLogistics";
        public const string ModOverlayLabel = "Logistics";
        private const string TemplateButtonId = "Efficiency";

        private static readonly Dictionary<int, (float Score, int Occupants)> Scores =
            new Dictionary<int, (float Score, int Occupants)>();

        private static bool _buttonRegistered;

        /// <summary>Original parameter types of Overlays.GetBuildingBar, used to target the patch.</summary>
        public static Type[] TargetParameterTypes()
        {
            return new[]
            {
                typeof(LotUnit),
                typeof(Indicator),
                typeof(float).MakeByRefType(),
                typeof(int).MakeByRefType(),
            };
        }

        public static void SetLotScore(int lotIndex, float score, int occupants)
        {
            float clamped = Math.Max(0f, Math.Min(100f, score));
            Scores[lotIndex] = (clamped, Math.Max(0, occupants));
        }

        public static void RemoveLotScore(int lotIndex)
        {
            Scores.Remove(lotIndex);
        }

        public static void ClearScores()
        {
            Scores.Clear();
        }

        public static int ScoreCount => Scores.Count;

        /// <summary>Harmony postfix. Parameter names match the original (lu, indicator, score, occupants).</summary>
        public static void GetBuildingBar_Postfix(LotUnit lu, Indicator indicator, ref float score, ref int occupants, ref bool __result)
        {
            if ((int)indicator < ModIndicatorMin || lu == null || lu.data == null)
            {
                return;
            }

            if (Scores.TryGetValue(lu.data.lotIndex, out (float Score, int Occupants) v))
            {
                score = v.Score;
                occupants = v.Occupants;
                __result = true;
            }
        }

        /// <summary>
        /// Clones the vanilla "Efficiency" overlay button (scene object, found via overlaySpriteGroup.buttons)
        /// and appends a GroupButton entry for the mod overlay. Its onClick runs the private
        /// DisplayBuildingBars(Indicator, string) with a mod indicator.
        /// </summary>
        public static bool TryRegisterOverlayButton(Action<string> log)
        {
            if (_buttonRegistered)
            {
                return true;
            }

            Overlays? overlays = Overlays._;
            if (overlays == null || overlays.overlaySpriteGroup == null)
            {
                log("[Overlay] Overlays._ or overlaySpriteGroup is null; overlay button skipped.");
                return false;
            }

            ButtonSpriteGroup group = overlays.overlaySpriteGroup;
            ButtonSpriteGroup.GroupButton? template = null;
            if (group.buttons != null)
            {
                foreach (ButtonSpriteGroup.GroupButton b in group.buttons)
                {
                    if (b != null && b.buttonID == TemplateButtonId && b.button != null)
                    {
                        template = b;
                        break;
                    }
                }
            }

            if (template == null)
            {
                log("[Overlay] template overlay button 'Efficiency' not found; overlay button skipped.");
                return false;
            }

            Button clone = UnityEngine.Object.Instantiate(template.button, template.button.transform.parent);
            clone.name = "Btn_" + ModOverlayId;
            clone.onClick.RemoveAllListeners();
            clone.onClick.AddListener(() => ShowModOverlay(overlays, log));

            var entry = new ButtonSpriteGroup.GroupButton
            {
                buttonID = ModOverlayId,
                button = clone,
                activeSprite = template.activeSprite,
                inactiveSprite = template.inactiveSprite,
            };

            var list = new List<ButtonSpriteGroup.GroupButton>(group.buttons ?? Array.Empty<ButtonSpriteGroup.GroupButton>());
            list.Add(entry);
            group.buttons = list.ToArray();
            _buttonRegistered = true;
            log("[Overlay] registered overlay button '" + ModOverlayId + "'.");
            return true;
        }

        private static void ShowModOverlay(Overlays overlays, Action<string> log)
        {
            try
            {
                Type? overlayType = typeof(Overlays);
                System.Reflection.MethodInfo? display = AccessTools.Method(
                    overlayType, "DisplayBuildingBars", new[] { typeof(Indicator), typeof(string) });
                if (display == null)
                {
                    log("[Overlay] DisplayBuildingBars(Indicator, string) not found; click ignored.");
                    return;
                }

                Indicator modIndicator = (Indicator)ModIndicatorMin;
                display.Invoke(overlays, new object[] { modIndicator, ModOverlayLabel });
            }
            catch (Exception ex)
            {
                log("[Overlay] click failed: " + ex.Message);
            }
        }
    }
}
