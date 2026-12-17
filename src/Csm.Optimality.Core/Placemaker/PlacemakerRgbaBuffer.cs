using System;

namespace Csm.Optimality.Core.Placemaker
{
    /// <summary>
    /// Pure, allocation-free-on-repeat 256x256 RGBA heatmap encoding for DLC 3's native
    /// 'CsmDistrictStyle' overlay (Indicator = 102). No UnityEngine dependency so the exact
    /// same math is exercised by Csm.Optimality.Core.Tests. All math is integer/float-clamped:
    /// NaN and Infinity inputs are sanitized to finite bounds, and every write is clamped to
    /// [0, 255] so the decoded texture can never contain NaN channels.
    /// </summary>
    public sealed class PlacemakerRgbaBuffer
    {
        public const int TextureSize = 256;
        public const int PixelCount = TextureSize * TextureSize;
        public const int ChannelCount = 4;

        private readonly byte[] _rgba = new byte[PixelCount * ChannelCount];

        /// <summary>Exposes the underlying byte array (R,G,B,A interleaved) for zero-copy texture upload.</summary>
        public byte[] Rgba => _rgba;

        public void Clear()
        {
            Array.Clear(_rgba, 0, _rgba.Length);
        }

        public void Clear(byte r, byte g, byte b, byte a)
        {
            for (int p = 0; p < PixelCount; p++)
            {
                int o = p * ChannelCount;
                _rgba[o] = r;
                _rgba[o + 1] = g;
                _rgba[o + 2] = b;
                _rgba[o + 3] = a;
            }
        }

        public byte ReadChannel(int pixelIndex, int channel)
        {
            if (pixelIndex < 0 || pixelIndex >= PixelCount || channel < 0 || channel >= ChannelCount)
            {
                return 0;
            }

            return _rgba[(pixelIndex * ChannelCount) + channel];
        }

        /// <summary>
        /// Writes a single RGBA texel with saturating merges: channels are max-blended with the
        /// existing texel so overlapping blobs keep the strongest signal (CS2-style draped blobs).
        /// </summary>
        public void MaxBlend(int x, int y, byte r, byte g, byte b, byte a)
        {
            if (x < 0 || x >= TextureSize || y < 0 || y >= TextureSize)
            {
                return;
            }

            int o = ((y * TextureSize) + x) * ChannelCount;
            if (_rgba[o] < r) _rgba[o] = r;
            if (_rgba[o + 1] < g) _rgba[o + 1] = g;
            if (_rgba[o + 2] < b) _rgba[o + 2] = b;
            if (_rgba[o + 3] < a) _rgba[o + 3] = a;
        }

        /// <summary>
        /// Rasterizes a smooth cubic-falloff blob at a world position onto the 256x256 grid.
        /// World coordinates are mapped with the same (x+halfWorld)/worldSize convention as
        /// DLC 1/DLC 2 terrain-draped overlays. Bounds are clamped; NaN/Infinity never propagate.
        /// Returns the number of texels touched (zero when inputs are degenerate).
        /// </summary>
        public int SplatBlob(
            float worldX,
            float worldZ,
            float worldSize,
            float radiusMeters,
            byte r,
            byte g,
            byte b,
            byte a)
        {
            if (!IsFinite(worldX) || !IsFinite(worldZ) || !IsFinite(worldSize) || !IsFinite(radiusMeters))
            {
                return 0;
            }

            if (worldSize <= 1f)
            {
                return 0;
            }

            float halfWorld = worldSize * 0.5f;
            float u = (worldX + halfWorld) / worldSize;
            float v = (worldZ + halfWorld) / worldSize;
            if (!IsFinite(u) || !IsFinite(v))
            {
                return 0;
            }

            int cx = ClampInt((int)Math.Floor(u * TextureSize), 0, TextureSize - 1);
            int cy = ClampInt((int)Math.Floor(v * TextureSize), 0, TextureSize - 1);
            float radius = Math.Max(1f, radiusMeters);
            int radPx = ClampInt((int)Math.Ceiling((radius / worldSize) * TextureSize), 1, TextureSize);
            int radSq = radPx * radPx;

            int minX = Math.Max(0, cx - radPx);
            int maxX = Math.Min(TextureSize - 1, cx + radPx);
            int minY = Math.Max(0, cy - radPx);
            int maxY = Math.Min(TextureSize - 1, cy + radPx);

            int touched = 0;
            for (int y = minY; y <= maxY; y++)
            {
                int dy = y - cy;
                for (int x = minX; x <= maxX; x++)
                {
                    int dx = x - cx;
                    int d2 = (dx * dx) + (dy * dy);
                    if (d2 > radSq)
                    {
                        continue;
                    }

                    float falloff = 1f - (d2 / (float)radSq);
                    float weight = falloff * falloff;
                    byte br = Scale(r, weight);
                    byte bg = Scale(g, weight);
                    byte bb = Scale(b, weight);
                    byte ba = Scale(a, weight);
                    MaxBlend(x, y, br, bg, bb, ba);
                    touched++;
                }
            }

            return touched;
        }

        /// <summary>
        /// Deterministic district/style dominance color for a style id. American=teal,
        /// European=amber, East Asian=violet, Maturity Gate=green ramp; unknown styles are
        /// neutral slate. Identical ids always map to identical RGBA values.
        /// </summary>
        public static Rgba32 StyleDominanceColor(string buildingStyleId, int maturityTierBp)
        {
            string id = buildingStyleId ?? string.Empty;
            byte tier = ToByte(maturityTierBp);
            if (id.IndexOf("east", StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("asian", StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("japan", StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("china", StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("korea", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new Rgba32(168, 92, 224, tier);
            }

            // American styles must be checked before the generic European "brick" substring:
            // e.g. American_5over1_Brick contains "brick" but is American teal, not European amber.
            if (id.IndexOf("american", StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("suburban", StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("brick_5", StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("5over1", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new Rgba32(64, 188, 208, tier);
            }

            if (id.IndexOf("euro", StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("haussmann", StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("brick", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new Rgba32(236, 176, 72, tier);
            }

            if (id.IndexOf("maturity", StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("gate", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new Rgba32(96, 224, 132, tier);
            }

            return new Rgba32(128, 150, 160, tier);
        }

        /// <summary>
        /// Fixed 5-stop maturity color ramp (tier 0..5 in basis points, 0..10000).
        /// Interpolates red -> amber -> green -> cyan -> violet monotonically without NaN.
        /// </summary>
        public static Rgba32 MaturityRampColor(int tierBp)
        {
            int t = ClampInt(tierBp, 0, 10000);
            int seg = Math.Min(4, t * 5 / 10000);
            int local = t - (seg * 2000);
            byte k = ToByte(local * 255 / 2000);
            switch (seg)
            {
                case 0: return Lerp(new Rgba32(214, 82, 66, 255), new Rgba32(236, 168, 72, 255), k);
                case 1: return Lerp(new Rgba32(236, 168, 72, 255), new Rgba32(132, 214, 96, 255), k);
                case 2: return Lerp(new Rgba32(132, 214, 96, 255), new Rgba32(72, 206, 176, 255), k);
                case 3: return Lerp(new Rgba32(72, 206, 176, 255), new Rgba32(92, 132, 226, 255), k);
                default: return Lerp(new Rgba32(92, 132, 226, 255), new Rgba32(178, 104, 226, 255), k);
            }
        }

        /// <summary>
        /// Deterministically picks a dominant style id from per-style weights (counts or basis
        /// points). Ties resolve by lowest style index so the result is reproducible across runs.
        /// </summary>
        public static string PickDominantStyle(string[] styleIds, int[] weights, string fallback)
        {
            if (styleIds == null || weights == null || styleIds.Length == 0)
            {
                return fallback ?? string.Empty;
            }

            int bestIdx = -1;
            long bestWeight = long.MinValue;
            int n = Math.Min(styleIds.Length, weights.Length);
            for (int i = 0; i < n; i++)
            {
                int w = weights[i];
                if (w < 0)
                {
                    w = 0;
                }

                if (w > bestWeight)
                {
                    bestWeight = w;
                    bestIdx = i;
                }
            }

            return bestIdx < 0 || string.IsNullOrWhiteSpace(styleIds[bestIdx])
                ? (fallback ?? string.Empty)
                : styleIds[bestIdx];
        }

        /// <summary>
        /// Normalizes arbitrary stamp rotation to a canonical quarter-turn (0/90/180/270).
        /// Non-orthogonal angles snap to the nearest quarter-turn, matching the DLC 3 native
        /// 'Rotate 15°' toolbar increment while keeping platter stamps lattice-aligned.
        /// </summary>
        public static int NormalizePlatterQuarterTurn(int degrees)
        {
            int d = IntMath.NormalizeDegrees(degrees);
            int snapped = ((d + 45) / 90) * 90;
            return IntMath.NormalizeDegrees(snapped);
        }

        /// <summary>
        /// Applies a quarter-turn rotation to a point in integer centimeters.
        /// </summary>
        public static IntPoint2 RotateQuarterTurn(IntPoint2 point, int quarterTurnDegrees)
            => IntMath.RotatePoint(point, NormalizePlatterQuarterTurn(quarterTurnDegrees));

        /// <summary>
        /// Maturity gate threshold: returns true when a requested floor count is allowed for a
        /// given maturity tier. Tiers below 3 cap height at 8 floors; tier 3 allows 12,
        /// tier 4 allows 18, tier 5 is unrestricted (up to 60).
        /// </summary>
        public static bool IsFloorCountAllowedByMaturity(int requestedFloors, int maturityTier)
        {
            // Do not clamp an over-cap request into the allowed range: 61 floors must be
            // rejected rather than silently accepted as the 60-floor Tier-5 maximum.
            if (requestedFloors < 0)
            {
                return true;
            }

            int tier = ClampInt(maturityTier, 0, 5);
            int cap = tier >= 5 ? 60 : tier == 4 ? 18 : tier == 3 ? 12 : 8;
            return requestedFloors <= cap;
        }

        private static Rgba32 Lerp(Rgba32 a, Rgba32 b, byte k)
        {
            int inv = 255 - k;
            return new Rgba32(
                ToByte((a.R * inv + b.R * k) / 255),
                ToByte((a.G * inv + b.G * k) / 255),
                ToByte((a.B * inv + b.B * k) / 255),
                ToByte((a.A * inv + b.A * k) / 255));
        }

        private static byte Scale(byte value, float weight)
        {
            if (weight <= 0f) return 0;
            if (weight >= 1f) return value;
            return ToByte((int)(value * weight));
        }

        private static bool IsFinite(float value)
            => !float.IsNaN(value) && !float.IsInfinity(value);

        private static int ClampInt(int value, int min, int max)
            => value < min ? min : value > max ? max : value;

        private static byte ToByte(int value)
            => value < 0 ? (byte)0 : value > 255 ? (byte)255 : (byte)value;
    }

    /// <summary>Immutable 8-bit RGBA texel value used by the pure placemaker heatmap encoder.</summary>
    public readonly struct Rgba32 : IEquatable<Rgba32>
    {
        public byte R { get; }
        public byte G { get; }
        public byte B { get; }
        public byte A { get; }

        public Rgba32(byte r, byte g, byte b, byte a)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }

        public bool Equals(Rgba32 other) => R == other.R && G == other.G && B == other.B && A == other.A;
        public override bool Equals(object? obj) => obj is Rgba32 other && Equals(other);
        public override int GetHashCode() => (R << 24) | (G << 16) | (B << 8) | A;
        public static bool operator ==(Rgba32 left, Rgba32 right) => left.Equals(right);
        public static bool operator !=(Rgba32 left, Rgba32 right) => !left.Equals(right);
        public override string ToString() => $"({R},{G},{B},{A})";
    }
}
