namespace Csm.LogisticsMobility.Mod
{
    public sealed class LogisticsMobilitySettings
    {
        /// <summary>Clone native build-bar buttons for service slots 17..26.</summary>
        public bool EnableBuildBar = true;

        /// <summary>Defer zoned lot construction until physical Lumber/Concrete/Steel/Prefabs arrive.</summary>
        public bool EnableNonMonetaryConstructionGate = true;
    }
}
