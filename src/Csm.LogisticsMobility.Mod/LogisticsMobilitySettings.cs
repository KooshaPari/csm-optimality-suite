namespace Csm.LogisticsMobility.Mod
{
    public sealed class LogisticsMobilitySettings
    {
        /// <summary>Clone native build-bar buttons for service slots 17..26.</summary>
        public bool EnableBuildBar = true;

        /// <summary>Defer zoned lot construction until physical Lumber/Concrete/Steel/Prefabs arrive.</summary>
        public bool EnableNonMonetaryConstructionGate = true;

        /// <summary>
        /// DLC 1 era progression (Outside Connections mode gate + era construction recipes). Default false
        /// so existing saves behave identically; when false the effective era is always Era4 Contemporary.
        /// </summary>
        public bool EnableErasProgression = false;

        /// <summary>Player-selectable starting era (0..4). Default 4 = Contemporary.</summary>
        public int StartingEra = 4;
    }
}
