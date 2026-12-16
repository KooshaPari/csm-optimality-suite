using System;

namespace Csm.SignalControl.Mod
{
    [Serializable]
    public sealed class SignalControlSettings
    {
        public bool EnableGreenWaveSync = true;
        public bool EnableSpeedAndTollControl = true;
        public bool EnableCorridorMaintenanceCaps = true;
        public bool ShowWorldOverlays = true;
    }
}
