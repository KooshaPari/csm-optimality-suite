using System;
using System.Collections.Generic;

namespace Csm.LogisticsMobility.Mod.NativeUI
{
    /// <summary>
    /// Harmony postfix for Overlays.GetBuildingBar(LotUnit lu, Indicator indicator, out float score, out int occupants).
    /// Signature verified in the decompiled Assembly-CSharp (Overlays.cs:681, static bool).
    /// For Indicator values at or above 100 (mod range), supplies a per-lot score and occupant count
    /// published by this mod via SetLotScore, keyed by lot.data.lotIndex (LotData.lotIndex, verified int field).
    /// Vanilla indicators are left untouched.
    /// NOT implemented (BLOCKED, see report): heatmap decal binding. _decalMaterial and _areaDataTexture are
    /// private instance fields on Overlays; binding them needs reflection on private members, not guessed here.
    /// </summary>
    public static class NativeOverlaysRegistrar
    {
        public const int ModIndicatorMin = 100;

        private static readonly Dictionary<int, (float Score, int Occupants)> Scores =
            new Dictionary<int, (float Score, int Occupants)>();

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
    }
}
