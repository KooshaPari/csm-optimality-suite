using System;
using System.Collections.Generic;
using System.Reflection;
using Csm.Optimality.Core.Statecraft;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.StatecraftPulse.Mod.NativeUI
{
    /// <summary>
    /// Native InfoView overlay ("CsmStatecraft", Indicator = 101) combining:
    /// 1. GPU-instanced 3D building bars via Overlays.GetBuildingBar postfix.
    /// 2. 256x256 terrain-draped Texture2D approval/unrest heatmap blobs via Overlays._._decalMaterial
    ///    (_AreaDataTexture, _OverlayRamp, _DisplayMode, _Opacity, _WorldSize), cleanly restoring
    ///    vanilla _areaDataTexture on Overlays.TurnOffAllOverlays().
    /// 3. Ground-projected SGModDraw.Polyline district outlines ONLY while the overlay is active.
    /// Zero 2D billboard Marker/Label spam.
    /// </summary>
    public static class StatecraftOverlayRegistrar
    {
        public const int ModIndicatorValue = 101;
        public const string ModOverlayId = "CsmStatecraft";
        public const int HeatmapResolution = 256;
        private const string TemplateButtonId = "Efficiency";

        private static readonly int DisplayModeId = Shader.PropertyToID("_DisplayMode");
        private static readonly int AreaDataTextureId = Shader.PropertyToID("_AreaDataTexture");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int OverlayRampId = Shader.PropertyToID("_OverlayRamp");
        private static readonly int WorldSizeId = Shader.PropertyToID("_WorldSize");

        private static readonly Dictionary<int, (float Score, int Occupants)> Scores =
            new Dictionary<int, (float Score, int Occupants)>();

        private static bool _buttonRegistered;
        private static bool _isModOverlayActive;
        private static Texture2D? _heatmapTexture;
        private static Texture2D? _rampTexture;
        private static Color[]? _pixelBuffer;
        private static Texture? _vanillaAreaDataTexture;
        private static Texture? _vanillaOverlayRamp;
        private static SGModDraw? _districtDraw;

        public static bool IsModOverlayActive => _isModOverlayActive;
        public static int ScoreCount => Scores.Count;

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
            _vanillaAreaDataTexture = null;
            _vanillaOverlayRamp = null;

            if (_districtDraw != null)
            {
                _districtDraw.Clear();
                _districtDraw.visible = false;
                _districtDraw = null;
            }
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

            _pixelBuffer = null;
        }

        public static void GetBuildingBar_Postfix(LotUnit lu, Indicator indicator, ref float score, ref int occupants, ref bool __result)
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
        /// Harmony prefix on Overlays.TurnOffAllOverlays(): restores vanilla _areaDataTexture and _overlayRamp
        /// before vanilla turns off the decal object.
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
                // Keep overlay teardown safe.
            }
            finally
            {
                _isModOverlayActive = false;
                if (_districtDraw != null)
                {
                    _districtDraw.visible = false;
                }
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
                log("[StatecraftOverlay] Overlays._ or overlaySpriteGroup is null; overlay button skipped.");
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
                log("[StatecraftOverlay] template overlay button 'Efficiency' not found; skipped.");
                return false;
            }

            Button clone = UnityEngine.Object.Instantiate(template.button, template.button.transform.parent);
            clone.name = "Btn_" + ModOverlayId;
            clone.onClick.RemoveAllListeners();
            clone.onClick.AddListener(() => ShowStatecraftOverlay(log));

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
            log($"[StatecraftOverlay] registered native overlay button '{ModOverlayId}' (Indicator={ModIndicatorValue}).");
            return true;
        }

        public static void ShowStatecraftOverlay(Action<string> log)
        {
            Overlays? overlays = Overlays._;
            if (overlays == null)
            {
                log("[StatecraftOverlay] Overlays._ is null.");
                return;
            }

            if ((int)overlays.overlayType == ModIndicatorValue)
            {
                overlays.TurnOffAllOverlays();
                return;
            }

            try
            {
                // 1. Trigger 3D GPU-instanced building bars (calls TurnOffAllOverlays internally).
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

                // 2. Bind 256x256 terrain-draped Texture2D heatmap onto _decalMaterial.
                ApplyHeatmapToDecal(overlays);
                _isModOverlayActive = true;

                // 3. Show ground-projected district boundary polylines ONLY while overlay is active.
                if (_districtDraw != null)
                {
                    _districtDraw.visible = StatecraftPulseMod.Instance?.Settings.ShowDistrictOutlinesInOverlay ?? true;
                }
            }
            catch (Exception ex)
            {
                log($"[StatecraftOverlay] ShowStatecraftOverlay failed: {ex.Message}");
            }
        }

        public static void UpdateHeatmapAndDistricts(StatecraftState state, LotUnit[]? lots, float worldSize, bool drawDistrictOutlines)
        {
            EnsureHeatmapTextures();
            if (_heatmapTexture == null || _pixelBuffer == null)
            {
                return;
            }

            float halfWorld = worldSize * 0.5f;
            float baseApproval = Math.Clamp(state.Approval.TotalApprovalBp / 10000f, 0f, 1f);
            float baseUnrest = Math.Clamp(state.UnrestScoreBp / 10000f, 0f, 1f);
            float baseSignal = Math.Clamp((baseApproval * 0.7f) + ((1f - baseUnrest) * 0.3f), 0.05f, 0.95f);

            for (int i = 0; i < _pixelBuffer.Length; i++)
            {
                _pixelBuffer[i] = new Color(baseSignal, baseSignal, baseUnrest, 1f);
            }

            // Splat lot-level approval/unrest blobs
            if (lots != null)
            {
                int stride = lots.Length > 2000 ? 2 : 1;
                for (int i = 0; i < lots.Length; i += stride)
                {
                    LotUnit? lot = lots[i];
                    if (lot == null || lot.data == null || lot.data.state != LotState.Built)
                    {
                        continue;
                    }

                    if (!Scores.TryGetValue(lot.data.lotIndex, out (float Score, int Occupants) entry))
                    {
                        continue;
                    }

                    float normScore = Math.Clamp(entry.Score / 100f, 0f, 1f);
                    SplatBlob(
                        lot.data.center.x,
                        lot.data.center.z,
                        halfWorld,
                        worldSize,
                        radiusWorld: 90f,
                        signal: normScore,
                        unrest: 1f - normScore);
                }
            }

            // Splat district ordinance centers
            for (int d = 0; d < state.Districts.Count; d++)
            {
                DistrictDefinition dz = state.Districts[d];
                if (dz.Polygon == null || dz.Polygon.Count == 0)
                {
                    continue;
                }

                float cx = 0f;
                float cz = 0f;
                for (int v = 0; v < dz.Polygon.Count; v++)
                {
                    cx += dz.Polygon[v].X;
                    cz += dz.Polygon[v].Z;
                }

                cx /= dz.Polygon.Count;
                cz /= dz.Polygon.Count;
                float distSignal = Math.Clamp(0.55f + (dz.Ordinances.TaxSurchargeBp != 0 ? 0.08f : 0f) - (baseUnrest * 0.25f), 0f, 1f);
                SplatBlob(cx, cz, halfWorld, worldSize, radiusWorld: 180f, signal: distSignal, unrest: baseUnrest);
            }

            _heatmapTexture.SetPixels(_pixelBuffer);
            _heatmapTexture.Apply(updateMipmaps: false);

            if (_isModOverlayActive && Overlays._ != null)
            {
                ApplyHeatmapToDecal(Overlays._);
            }

            UpdateDistrictPolylines(state, drawDistrictOutlines);
        }

        private static void UpdateDistrictPolylines(StatecraftState state, bool drawDistrictOutlines)
        {
            if (_districtDraw == null)
            {
                _districtDraw = new SGModDraw { visible = false };
            }

            _districtDraw.Clear();
            bool shouldShow = _isModOverlayActive && drawDistrictOutlines;
            _districtDraw.visible = shouldShow;
            if (!shouldShow || state.Districts.Count == 0)
            {
                return;
            }

            for (int i = 0; i < state.Districts.Count; i++)
            {
                DistrictDefinition dz = state.Districts[i];
                if (dz.Polygon == null || dz.Polygon.Count < 3)
                {
                    continue;
                }

                var pts = new Vector3[dz.Polygon.Count + 1];
                for (int v = 0; v < dz.Polygon.Count; v++)
                {
                    pts[v] = new Vector3(dz.Polygon[v].X, 1.5f, dz.Polygon[v].Z);
                }

                pts[dz.Polygon.Count] = pts[0];
                Color col = dz.Ordinances.TaxSurchargeBp != 0
                    ? new Color(0.22f, 0.72f, 0.96f, 0.9f)
                    : new Color(0.92f, 0.76f, 0.28f, 0.85f);
                _districtDraw.Polyline(pts, col, 2.5f);
            }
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
            decalMat.SetVector(WorldSizeId, new Vector2(SG.WORLD_SIZE, SG.WORLD_SIZE));

            if (overlays.decalObject != null && !overlays.decalObject.activeSelf)
            {
                overlays.decalObject.SetActive(true);
            }
        }

        private static void EnsureHeatmapTextures()
        {
            if (_heatmapTexture == null)
            {
                _heatmapTexture = new Texture2D(HeatmapResolution, HeatmapResolution, TextureFormat.RGBAFloat, mipChain: false, linear: true)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "CsmStatecraftHeatmap256",
                };
                _pixelBuffer = new Color[HeatmapResolution * HeatmapResolution];
            }

            if (_rampTexture == null)
            {
                _rampTexture = new Texture2D(256, 1, TextureFormat.RGBA32, mipChain: false, linear: false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "CsmStatecraftRamp256",
                };

                Color lowUnrest = new Color(0.86f, 0.18f, 0.16f, 0.92f);
                Color midNeutral = new Color(0.95f, 0.74f, 0.20f, 0.78f);
                Color highApproval = new Color(0.16f, 0.68f, 0.92f, 0.90f);

                for (int i = 0; i < 256; i++)
                {
                    float t = i / 255f;
                    Color c = t < 0.5f
                        ? Color.Lerp(lowUnrest, midNeutral, t * 2f)
                        : Color.Lerp(midNeutral, highApproval, (t - 0.5f) * 2f);
                    _rampTexture.SetPixel(i, 0, c);
                }

                _rampTexture.Apply(updateMipmaps: false);
            }
        }

        private static void SplatBlob(float worldX, float worldZ, float halfWorld, float worldSize, float radiusWorld, float signal, float unrest)
        {
            if (_pixelBuffer == null || worldSize <= 1f)
            {
                return;
            }

            float u = (worldX + halfWorld) / worldSize;
            float v = (worldZ + halfWorld) / worldSize;
            int cx = Math.Clamp((int)(u * HeatmapResolution), 0, HeatmapResolution - 1);
            int cz = Math.Clamp((int)(v * HeatmapResolution), 0, HeatmapResolution - 1);
            int radPx = Math.Max(2, (int)Math.Ceiling((radiusWorld / worldSize) * HeatmapResolution));
            float radSq = radPx * radPx;

            int minX = Math.Max(0, cx - radPx);
            int maxX = Math.Min(HeatmapResolution - 1, cx + radPx);
            int minZ = Math.Max(0, cz - radPx);
            int maxZ = Math.Min(HeatmapResolution - 1, cz + radPx);

            for (int z = minZ; z <= maxZ; z++)
            {
                int dz = z - cz;
                int row = z * HeatmapResolution;
                for (int x = minX; x <= maxX; x++)
                {
                    int dx = x - cx;
                    float d2 = (dx * dx) + (dz * dz);
                    if (d2 > radSq)
                    {
                        continue;
                    }

                    float w = 1f - (d2 / radSq);
                    w *= w * 0.65f;
                    int idx = row + x;
                    Color prev = _pixelBuffer[idx];
                    float r = Mathf.Lerp(prev.r, signal, w);
                    float b = Mathf.Lerp(prev.b, unrest, w);
                    _pixelBuffer[idx] = new Color(r, r, b, 1f);
                }
            }
        }
    }
}
