using System;
namespace Csm.DynamicWorld.Mod
{
    [Serializable]
    public sealed class DynamicWorldSettings
    {
        public bool Enable24hScheduleCurves = true;
        public bool EnableSeasonsAndWeather = true;
        public bool EnableHdrpAtmosphereSync = true;
        public bool EnableCivicFestivals = true;
        public bool EnableFestivalFireworks = true;
        public bool EnableOptInDisasters = false; // Strictly opt-in (disabled by default)
        public bool ShowDisasterOverlays = true;
    }
}