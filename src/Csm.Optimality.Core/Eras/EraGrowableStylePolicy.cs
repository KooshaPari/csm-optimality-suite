using System;

namespace Csm.Optimality.Core.Eras
{
    /// <summary>Era metadata for the suite's shipped growable styles, independent of Unity.</summary>
    public static class EraGrowableStylePolicy
    {
        public static EraId EraForStyle(string styleId)
        {
            if (string.IsNullOrEmpty(styleId)) return EraId.Era0_Encampment;
            if (styleId.IndexOf("Medieval", StringComparison.OrdinalIgnoreCase) >= 0) return EraId.Era1_Medieval;
            if (styleId.IndexOf("Industrial_RedBrick", StringComparison.OrdinalIgnoreCase) >= 0) return EraId.Era2_EarlyIndustrial;
            if (styleId.IndexOf("MidCentury", StringComparison.OrdinalIgnoreCase) >= 0) return EraId.Era3_Mid20th;
            return EraId.Era4_Contemporary;
        }

        public static string? Filter(EraProgressionSnapshot snapshot, string requestedStyle)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (snapshot.Mode == EraProgressionMode.LegacyUnlocked || snapshot.IsDistrictStyleAllowed(EraForStyle(requestedStyle)))
                return requestedStyle;
            switch (snapshot.ActiveEra)
            {
                case EraId.Era1_Medieval: return "Era_Medieval_HalfTimber";
                case EraId.Era2_EarlyIndustrial: return "Era_Industrial_RedBrick";
                case EraId.Era3_Mid20th: return "Era_MidCentury_Panelka";
                default: return null; // Encampment has no growable style pack. Do not leak modern styles.
            }
        }
    }
}
