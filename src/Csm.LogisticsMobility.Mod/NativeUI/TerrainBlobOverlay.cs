using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Csm.LogisticsMobility.Mod.NativeUI
{
    /// <summary>
    /// CS2-style 256x256 smooth RGBA Texture2D terrain-draped blob overlay bound to
    /// Overlays._._decalMaterial (_AreaDataTexture / _DisplayMode = 0).
    /// Cleanly restores vanilla _areaDataTexture and _overlayRamp on TurnOffAllOverlays.
    /// </summary>
    public sealed class TerrainBlobOverlay : IDisposable
    {
        public const int TextureSize = 256;

        private static readonly int DisplayModeId = Shader.PropertyToID("_DisplayMode");
        private static readonly int AreaDataTextureId = Shader.PropertyToID("_AreaDataTexture");
        private static readonly int OverlayRampId = Shader.PropertyToID("_OverlayRamp");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int WorldSizeId = Shader.PropertyToID("_WorldSize");

        private static readonly FieldInfo? DecalMaterialField = AccessTools.Field(typeof(Overlays), "_decalMaterial");
        private static readonly FieldInfo? AreaDataTextureField = AccessTools.Field(typeof(Overlays), "_areaDataTexture");
        private static readonly FieldInfo? OverlayRampField = AccessTools.Field(typeof(Overlays), "_overlayRamp");

        private Texture2D? _blobTexture;
        private Texture2D? _blobRamp;
        private Color[]? _pixels;
        private bool _isBound;

        public void Activate(
            Overlays overlays,
            IReadOnlyCollection<int> serviceLotIds,
            IReadOnlyCollection<int> deferredLotIds,
            Action<string> log)
        {
            if (overlays == null || overlays.decalObject == null)
            {
                return;
            }

            Material? decalMat = DecalMaterialField?.GetValue(overlays) as Material;
            if (decalMat == null)
            {
                log("[Overlay] _decalMaterial unavailable; terrain blob skipped.");
                return;
            }

            EnsureTextures();
            RebuildBlobField(serviceLotIds, deferredLotIds);

            decalMat.SetTexture(AreaDataTextureId, _blobTexture);
            decalMat.SetTexture(OverlayRampId, _blobRamp);
            decalMat.SetInt(DisplayModeId, 0);
            decalMat.SetFloat(OpacityId, overlays.overlayOpacity);
            float worldSize = SG.WORLD_SIZE > 0 ? SG.WORLD_SIZE : 4096f;
            decalMat.SetVector(WorldSizeId, new Vector2(worldSize, worldSize));

            overlays.decalObject.SetActive(true);
            _isBound = true;
        }

        public void RestoreVanilla(Overlays overlays)
        {
            if (!_isBound || overlays == null)
            {
                return;
            }

            Material? decalMat = DecalMaterialField?.GetValue(overlays) as Material;
            if (decalMat != null)
            {
                if (AreaDataTextureField?.GetValue(overlays) is Texture vanillaAreaTex)
                {
                    decalMat.SetTexture(AreaDataTextureId, vanillaAreaTex);
                }

                if (OverlayRampField?.GetValue(overlays) is Texture vanillaRamp)
                {
                    decalMat.SetTexture(OverlayRampId, vanillaRamp);
                }
            }

            _isBound = false;
        }

        private void EnsureTextures()
        {
            if (_blobTexture == null)
            {
                _blobTexture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBAFloat, mipChain: false, linear: true)
                {
                    name = "CsmLogisticsBlobTexture",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }

            if (_pixels == null || _pixels.Length != TextureSize * TextureSize)
            {
                _pixels = new Color[TextureSize * TextureSize];
            }

            if (_blobRamp == null)
            {
                _blobRamp = new Texture2D(256, 1, TextureFormat.RGBA32, mipChain: false, linear: false)
                {
                    name = "CsmLogisticsBlobRamp",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
                BakeRamp(_blobRamp);
            }
        }

        private static void BakeRamp(Texture2D ramp)
        {
            // 0.0 -> transparent, 0.03..0.52 -> emerald/cyan logistics coverage,
            // 0.52..1.00 -> amber/crimson shortage & heating gap.
            var cols = new Color[256];
            for (int i = 0; i < 256; i++)
            {
                float t = i / 255f;
                if (t < 0.03f)
                {
                    cols[i] = new Color(0f, 0f, 0f, 0f);
                }
                else if (t < 0.52f)
                {
                    float k = (t - 0.03f) / 0.49f;
                    cols[i] = Color.Lerp(
                        new Color(0.08f, 0.55f, 0.65f, 0.28f),
                        new Color(0.14f, 0.85f, 0.52f, 0.78f),
                        k);
                }
                else
                {
                    float k = (t - 0.52f) / 0.48f;
                    cols[i] = Color.Lerp(
                        new Color(0.95f, 0.68f, 0.14f, 0.72f),
                        new Color(0.92f, 0.18f, 0.16f, 0.88f),
                        k);
                }
            }

            ramp.SetPixels(cols);
            ramp.Apply(updateMipmaps: false);
        }

        private void RebuildBlobField(IReadOnlyCollection<int> serviceLotIds, IReadOnlyCollection<int> deferredLotIds)
        {
            if (_blobTexture == null || _pixels == null)
            {
                return;
            }

            Array.Clear(_pixels, 0, _pixels.Length);
            LotUnit[]? lots = LotManager.lots;
            if (lots != null && SG.WORLD_SIZE > 0)
            {
                foreach (int lotId in serviceLotIds)
                {
                    if (TryGetLotCenter(lots, lotId, out Vector3 center))
                    {
                        SplatBlob(center, radiusMeters: 210f, intensity: 0.48f, isAlert: false);
                    }
                }

                foreach (int lotId in deferredLotIds)
                {
                    if (TryGetLotCenter(lots, lotId, out Vector3 center))
                    {
                        SplatBlob(center, radiusMeters: 165f, intensity: 0.95f, isAlert: true);
                    }
                }
            }

            _blobTexture.SetPixels(_pixels);
            _blobTexture.Apply(updateMipmaps: false);
        }

        private void SplatBlob(Vector3 worldPos, float radiusMeters, float intensity, bool isAlert)
        {
            if (_pixels == null)
            {
                return;
            }

            float worldSize = SG.WORLD_SIZE;
            float halfWorld = SG.HALFWORLD;
            float u = (worldPos.x + halfWorld) / worldSize;
            float v = (worldPos.z + halfWorld) / worldSize;

            int cx = Mathf.RoundToInt(u * (TextureSize - 1));
            int cy = Mathf.RoundToInt(v * (TextureSize - 1));
            int radPx = Mathf.Max(2, Mathf.CeilToInt(radiusMeters / worldSize * TextureSize));

            int minX = Mathf.Max(0, cx - radPx);
            int maxX = Mathf.Min(TextureSize - 1, cx + radPx);
            int minY = Mathf.Max(0, cy - radPx);
            int maxY = Mathf.Min(TextureSize - 1, cy + radPx);

            float invRadSq = 1f / (radPx * radPx);
            for (int y = minY; y <= maxY; y++)
            {
                int dy = y - cy;
                int rowOffset = y * TextureSize;
                for (int x = minX; x <= maxX; x++)
                {
                    int dx = x - cx;
                    float dSq = (dx * dx + dy * dy) * invRadSq;
                    if (dSq >= 1f)
                    {
                        continue;
                    }

                    // Smooth cubic falloff for CS2-style soft terrain-draped blobs
                    float falloff = 1f - dSq;
                    float value = intensity * falloff * falloff;

                    int idx = rowOffset + x;
                    Color cur = _pixels[idx];
                    float nextR = Mathf.Max(cur.r, value);
                    float nextG = isAlert ? cur.g : Mathf.Max(cur.g, value);
                    float nextB = isAlert ? Mathf.Max(cur.b, value) : cur.b;
                    float nextA = Mathf.Max(cur.a, value);
                    _pixels[idx] = new Color(nextR, nextG, nextB, nextA);
                }
            }
        }

        private static bool TryGetLotCenter(LotUnit[] lots, int lotId, out Vector3 center)
        {
            if (lotId >= 0 && lotId < lots.Length)
            {
                LotUnit lu = lots[lotId];
                if (lu != null && lu.data != null)
                {
                    center = lu.data.center;
                    return true;
                }
            }

            center = default;
            return false;
        }

        public void Dispose()
        {
            _isBound = false;
            if (_blobTexture != null)
            {
                UnityEngine.Object.Destroy(_blobTexture);
                _blobTexture = null;
            }

            if (_blobRamp != null)
            {
                UnityEngine.Object.Destroy(_blobRamp);
                _blobRamp = null;
            }

            _pixels = null;
        }
    }
}
