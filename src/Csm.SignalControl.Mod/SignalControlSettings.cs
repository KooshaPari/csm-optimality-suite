using System;
namespace Csm.SignalControl.Mod
{
    [Serializable]
    public sealed class SignalControlSettings
    {
        public bool EnableJunctionOverrides = true;
        public bool EnableGreenWaveSync = true;
        public bool EnableSpeedAndTollControl = true;
        public bool EnableRoadWorksZones = true;
        public bool ShowWorldOverlays = true;
    }
}