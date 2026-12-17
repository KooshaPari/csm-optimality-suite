using System;
using System.Collections.Generic;
using System.Reflection;
using Csm.Optimality.Core.Placemaker;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.LivingBlocks.Mod.NativeUI
{
    /// <summary>
    /// Native InfoView overlay for DLC 3 ('CsmDistrictStyle', Indicator = 102):
    /// 1. GPU-instanced 3D building bars via Overlays.GetBuildingBar postfix.
    /// 2. 256x256 terrain-draped RGBA District Style dominance + Neighborhood Maturity heatmap
    ///    via Overlays._._decalMaterial (_AreaDataTexture, _OverlayRamp, _DisplayMode, _Opacity,
    ///    _WorldSize), cleanly restoring vanilla textures on Overlays.TurnOffAllOverlays().
    /// Zero per-frame heap allocations: the pooled PlacemakerRgbaBuffer and Color32[] scratch
    /// arrays are created once and reused; the _lotIdBuffer caches lot ids for splatting.
    /// ServiceType 17..29 are untouched; Overlay 100/101 belong to DLC 1/2.
    /// </summary>
    public static class DistrictOverlayRegistrar
    {
        public const int ModIndicatorValue = 102;
        public const string ModOverlayId = "CsmDistrictStyle";
        public const int HeatmapResolution = 256;
        private const string TemplateButtonId = "Efficiency";

        private static readonly int DisplayModeId = Shader.PropertyToID("_DisplayMode");
        private static readonly int AreaDataTextureId = Shader.PropertyToID("_AreaDataTexture");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int OverlayRampId = Shader.PropertyToID("_OverlayRamp");
        private static readonly int WorldSizeId = Shader.PropertyToID("_WorldSize");

        private static readonly Dictionary<int, (float Score, int Occupants)> Scores =
            new Dictionary<int, (float Score, int Occupants)>();

        private static readonly PlacemakerRgbaBuffer RgbaBuffer = new PlacemakerRgbaBuffer();
        private static readonly int[] LotIdBuffer = new int[4096];
        private static Color32[]? _colorScratch;

        private static bool _buttonRegistered;
        private static bool _isModOverlayActive;
        private static Texture2D? _heatmapTexture;
        private static Texture2D? _rampTexture;
        private static Texture? _vanillaAreaDataTexture;
        private static Texture? _vanillaOverlayRamp;

        public static bool IsModOverlayActive => _isModOverlayActive;
        public static int ScoreCount => Scores.Count;
        public static int CachedLotCount { get; private set; }

        public static Type[] GetBuildingBarParameterTypes()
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

        public static void ClearAllScoresAndScene()
        {
            Scores.Clear();
            _buttonRegistered = false;
            _isModOverlayActive = false;
            CachedLotCount = 0;
            _vanillaAreaDataTexture = null;
            _vanillaOverlayRamp = null;
        }

        public static void DisposeTextures()
        {
            if (_heatmapTexture != null)
            {
                UnityEngine.Object.Destroy(_heatmapTexture);
                _heatmapTexture = null;
            }

            if (_rampTexture != null)
            {
                UnityEngine.Object.Destroy(_rampTexture);
                _rampTexture = null;
            }

            _colorScratch = null;
        }

        public static void GetBuildingBar_Postfix(
            LotUnit lu,
            Indicator indicator,
            ref float score,
            ref int occupants,
            ref bool __result)
        {
            if ((int)indicator != ModIndicatorValue || lu == null || lu.data == null)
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
        /// Harmony prefix on Overlays.TurnOffAllOverlays(): restores vanilla decal textures before
        /// vanilla disables the decal object. Safe when called outside a mod overlay.
        /// </summary>
        public static void TurnOffAllOverlays_Prefix(Overlays __instance)
        {
            if (!_isModOverlayActive || __instance == null)
            {
                return;
            }

            try
            {
                Material? decalMat = AccessTools.Field(typeof(Overlays), "_decalMaterial")?.GetValue(__instance) as Material;
                if (decalMat != null)
                {
                    Texture? vanillaTex = _vanillaAreaDataTexture ??
                        (AccessTools.Field(typeof(Overlays), "_areaDataTexture")?.GetValue(__instance) as Texture);
                    if (vanillaTex != null)
                    {
                        decalMat.SetTexture(AreaDataTextureId, vanillaTex);
                    }

                    Texture? vanillaRamp = _vanillaOverlayRamp ??
                        (AccessTools.Field(typeof(Overlays), "_overlayRamp")?.GetValue(__instance) as Texture);
                    if (vanillaRamp != null)
                    {
                        decalMat.SetTexture(OverlayRampId, vanillaRamp);
                    }
                }
            }
            catch
            {
                // Keep overlay teardown safe in headless/-modcheck loads.
            }
            finally
            {
                _isModOverlayActive = false;
            }
        }

        public static bool TryRegisterOverlayButton(Action<string> log)
        {
            if (_buttonRegistered)
            {
                return true;
            }

            Overlays? overlays = Overlays._;
            if (overlays == null || overlays.overlaySpriteGroup == null)
            {
                log("[DistrictOverlay] Overlays._ or overlaySpriteGroup is null; overlay button skipped.");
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
                log("[DistrictOverlay] template overlay button 'Efficiency' not found; skipped.");
                return false;
            }

            Button clone = UnityEngine.Object.Instantiate(template.button, template.button.transform.parent);
            clone.name = "Btn_" + ModOverlayId;
            clone.onClick.RemoveAllListeners();
            clone.onClick.AddListener(() => ShowDistrictStyleOverlay(log));

            var entry = new ButtonSpriteGroup.GroupButton
            {
                buttonID = ModOverlayId,
                button = clone,
                activeSprite = template.activeSprite,
                inactiveSprite = template.inactiveSprite,
            };

            ButtonSpriteGroup.GroupButton[] oldArr = group.buttons ?? Array.Empty<ButtonSpriteGroup.GroupButton>();
            var newArr = new ButtonSpriteGroup.GroupButton[oldArr.Length + 1];
            Array.Copy(oldArr, newArr, oldArr.Length);
            newArr[oldArr.Length] = entry;
            group.buttons = newArr;

            _buttonRegistered = true;
            log($"[DistrictOverlay] registered native overlay button '{ModOverlayId}' (Indicator={ModIndicatorValue}).");
            return true;
        }

        public static void ShowDistrictStyleOverlay(Action<string> log)
        {
            Overlays? overlays = Overlays._;
            if (overlays == null)
            {
                log("[DistrictOverlay] Overlays._ is null.");
                return;
            }

            if ((int)overlays.overlayType == ModIndicatorValue)
            {
                overlays.TurnOffAllOverlays();
                return;
            }

            try
            {
                MethodInfo? displayBars = AccessTools.Method(
                    typeof(Overlays),
                    "DisplayBuildingBars",
                    new[] { typeof(Indicator), typeof(string) });
                if (displayBars != null)
                {
                    displayBars.Invoke(overlays, new object[] { (Indicator)ModIndicatorValue, ModOverlayId });
                }
                else
                {
                    overlays.TurnOffAllOverlays();
                    overlays.overlayType = (Indicator)ModIndicatorValue;
                    overlays.overlaySpriteGroup?.SelectButton(ModOverlayId);
                }

                ApplyHeatmapToDecal(overlays);
                _isModOverlayActive = true;
            }
            catch (Exception ex)
            {
                log($"[DistrictOverlay] ShowDistrictStyleOverlay failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Rebuilds the 256x256 style/maturity heatmap from cached lot ids using the pure core
        /// encoder. Uses only pooled buffers: no per-frame heap allocations.
        /// </summary>
        public static void UpdateHeatmap(
            IReadOnlyList<LotUnit>? lots,
            IReadOnlyList<string>? styleIdsByLot,
            IReadOnlyList<int>? maturityTierBpByLot,
            float worldSize)
        {
            EnsureHeatmapTextures();
            if (_heatmapTexture == null || !IsFinite(worldSize) || worldSize <= 1f)
            {
                return;
            }

            RgbaBuffer.Clear(0, 0, 0, 0);

            if (lots != null && styleIdsByLot != null && maturityTierBpByLot != null)
            {
                int count = Math.Min(lots.Count, Math.Min(styleIdsByLot.Count, maturityTierBpByLot.Count));
                count = Math.Min(count, LotIdBuffer.Length);
                for (int i = 0; i < count; i++)
                {
                    LotUnit? lot = lots[i];
                    if (lot == null || lot.data == null)
                    {
                        continue;
                    }

                    string styleId = styleIdsByLot[i] ?? string.Empty;
                    int tierBp = maturityTierBpByLot[i];
                    Rgba32 c = PlacemakerRgbaBuffer.StyleDominanceColor(styleId, tierBp);
                    RgbaBuffer.SplatBlob(
                        lot.data.center.x,
                        lot.data.center.z,
                        worldSize,
                        radiusMeters: 140f,
                        c.R, c.G, c.B, c.A);
                }

                CachedLotCount = count;
            }

            UploadRgbaToTexture();
            if (_isModOverlayActive && Overlays._ != null)
            {
                ApplyHeatmapToDecal(Overlays._);
            }
        }

        /// <summary>Caches visible lot ids into the preallocated buffer with zero allocations.</summary>
        public static int CacheLotIds(LotUnit[]? lots)
        {
            CachedLotCount = 0;
            if (lots == null)
            {
                return 0;
            }

            int limit = Math.Min(lots.Length, LotIdBuffer.Length);
            for (int i = 0; i < limit; i++)
            {
                LotUnit? lu = lots[i];
                if (lu != null && lu.data != null && lu.data.state == LotState.Built)
                {
                    LotIdBuffer[CachedLotCount++] = lu.data.lotIndex;
                }
            }

            return CachedLotCount;
        }

        private static void UploadRgbaToTexture()
        {
            if (_heatmapTexture == null)
            {
                return;
            }

            if (_colorScratch == null || _colorScratch.Length != PlacemakerRgbaBuffer.PixelCount)
            {
                _colorScratch = new Color32[PlacemakerRgbaBuffer.PixelCount];
            }

            byte[] rgba = RgbaBuffer.Rgba;
            for (int p = 0; p < PlacemakerRgbaBuffer.PixelCount; p++)
            {
                int o = p * PlacemakerRgbaBuffer.ChannelCount;
                _colorScratch[p] = new Color32(rgba[o], rgba[o + 1], rgba[o + 2], rgba[o + 3]);
            }

            _heatmapTexture.SetPixels32(_colorScratch);
            _heatmapTexture.Apply(updateMipmaps: false);
        }

        private static void ApplyHeatmapToDecal(Overlays overlays)
        {
            EnsureHeatmapTextures();
            Material? decalMat = AccessTools.Field(typeof(Overlays), "_decalMaterial")?.GetValue(overlays) as Material;
            if (decalMat == null || _heatmapTexture == null || _rampTexture == null)
            {
                return;
            }

            if (_vanillaAreaDataTexture == null)
            {
                _vanillaAreaDataTexture = AccessTools.Field(typeof(Overlays), "_areaDataTexture")?.GetValue(overlays) as Texture;
            }

            if (_vanillaOverlayRamp == null)
            {
                _vanillaOverlayRamp = AccessTools.Field(typeof(Overlays), "_overlayRamp")?.GetValue(overlays) as Texture;
            }

            decalMat.SetTexture(AreaDataTextureId, _heatmapTexture);
            decalMat.SetTexture(OverlayRampId, _rampTexture);
            decalMat.SetInt(DisplayModeId, 0);
            decalMat.SetFloat(OpacityId, overlays.overlayOpacity);
            float worldSize = IsFinite(SG.WORLD_SIZE) && SG.WORLD_SIZE > 0f ? SG.WORLD_SIZE : 4096f;
            decalMat.SetVector(WorldSizeId, new Vector2(worldSize, worldSize));

            if (overlays.decalObject != null && !overlays.decalObject.activeSelf)
            {
                overlays.decalObject.SetActive(true);
            }
        }

        private static void EnsureHeatmapTextures()
        {
            if (_heatmapTexture == null)
            {
                _heatmapTexture = new Texture2D(HeatmapResolution, HeatmapResolution, TextureFormat.RGBA32, mipChain: false, linear: true)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "CsmDistrictStyleHeatmap256",
                };
            }

            if (_rampTexture == null)
            {
                _rampTexture = new Texture2D(256, 1, TextureFormat.RGBA32, mipChain: false, linear: false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "CsmDistrictStyleRamp256",
                };

                Color low = new Color(0.24f, 0.52f, 0.86f, 0.55f);
                Color mid = new Color(0.42f, 0.82f, 0.52f, 0.78f);
                Color high = new Color(0.96f, 0.78f, 0.30f, 0.92f);
                for (int i = 0; i < 256; i++)
                {
                    float t = i / 255f;
                    Color c = t < 0.5f ? Color.Lerp(low, mid, t * 2f) : Color.Lerp(mid, high, (t - 0.5f) * 2f);
                    _rampTexture.SetPixel(i, 0, c);
                }

                _rampTexture.Apply(updateMipmaps: false);
            }
        }

        private static bool IsFinite(float value)
            => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
