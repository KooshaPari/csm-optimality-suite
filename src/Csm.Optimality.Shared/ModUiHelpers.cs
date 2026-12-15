using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Csm.Optimality.Shared
{
    /// <summary>
    /// Shared Unity main-thread helpers for toolbar icons, News._ integration, and formatting.
    /// </summary>
    public static class ModUiHelpers
    {
        private static int _newsKeyCounter;

        public static Sprite LoadOrCreateToolbarIcon(
            string? modFolder,
            Color primaryColor,
            Color accentColor,
            out Texture2D? generatedTexture)
        {
            generatedTexture = null;
            if (!string.IsNullOrEmpty(modFolder))
            {
                string iconPath = Path.Combine(modFolder!, "icon.png");
                if (File.Exists(iconPath))
                {
                    try
                    {
                        Sprite? loaded = SGModAPI.LoadSprite(iconPath);
                        if (loaded != null)
                        {
                            return loaded;
                        }
                    }
                    catch
                    {
                        // Fall through to procedural icon.
                    }
                }
            }

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color bg = new Color(primaryColor.r * 0.25f, primaryColor.g * 0.25f, primaryColor.b * 0.25f, 0.95f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool border = x < 4 || x >= size - 4 || y < 4 || y >= size - 4;
                    bool innerRing = !border && (x < 7 || x >= size - 7 || y < 7 || y >= size - 7);
                    float dx = x - 31.5f;
                    float dy = y - 31.5f;
                    float dist = Mathf.Sqrt((dx * dx) + (dy * dy));
                    bool diamond = Math.Abs(dx) + Math.Abs(dy) < 18f && Math.Abs(dx) + Math.Abs(dy) > 9f;
                    bool centerDot = dist < 6f;

                    if (border)
                    {
                        tex.SetPixel(x, y, primaryColor);
                    }
                    else if (innerRing)
                    {
                        tex.SetPixel(x, y, bg);
                    }
                    else if (centerDot)
                    {
                        tex.SetPixel(x, y, accentColor);
                    }
                    else if (diamond)
                    {
                        tex.SetPixel(x, y, primaryColor);
                    }
                    else
                    {
                        tex.SetPixel(x, y, bg);
                    }
                }
            }

            tex.Apply();
            generatedTexture = tex;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 64f);
        }

        /// <summary>
        /// Emits a headline to both SGModAPI.Notify toast and CSM's native News._ ticker (via Loc.AddModTexts + News._.RaisePlayerStory).
        /// Always safe if News._ or Loc._ is not initialized yet.
        /// </summary>
        public static void PublishHeadline(string prefixTag, string title, string body, float toastSeconds = 5f)
        {
            string cleanTitle = (title ?? string.Empty).Trim();
            string cleanBody = (body ?? string.Empty).Trim();
            if (cleanTitle.Length == 0)
            {
                return;
            }

            try
            {
                string toast = string.IsNullOrEmpty(prefixTag)
                    ? cleanTitle
                    : $"[{prefixTag}] {cleanTitle}";
                SGModAPI.Notify(toast, toastSeconds);
            }
            catch
            {
                // Ignore if UI toast is unavailable during scene transition.
            }

            try
            {
                if (News._ != null)
                {
                    int seq = System.Threading.Interlocked.Increment(ref _newsKeyCounter);
                    string key = $"csm_opt_news_{seq}";
                    string line = cleanBody.Length > 0 ? $"{cleanTitle} — {cleanBody}" : cleanTitle;

                    var dict = new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        [key] = line,
                        [key + "_headline"] = cleanTitle,
                        [key + "_body"] = cleanBody
                    };

                    Loc.AddModTexts("English", dict);
                    News._.RaisePlayerStory(key);
                }
            }
            catch
            {
                // News._ ticker integration is best-effort and must never throw.
            }
        }

        public static bool IsCtrlShiftHotkeyDown(KeyCode key)
        {
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            return ctrl && shift && Input.GetKeyDown(key);
        }
        public static float SampleTerrainY(float x, float z)
        {
            try
            {
                if (Raycaster._ != null)
                {
                    return Raycaster._.GetTerrainHeightAt(new Vector3(x, 0f, z));
                }
            }
            catch
            {
                // Fallback to zero height if Raycaster is unavailable.
            }
            return 0f;
        }
        public static bool TryChargeTreasuryMinor(long amountMinor)
        {
            if (amountMinor <= 0L)
            {
                return true;
            }
            try
            {
                Budget? budget = Budget._;
                if (budget == null)
                {
                    return false;
                }
                double dollars = amountMinor / 100.0;
                if (!budget.CanAfford(dollars))
                {
                    return false;
                }
                budget.Charge(dollars);
                return true;
            }
            catch
            {
                return false;
            }
        }
        public static void CreditTreasuryMinor(long amountMinor)
        {
            if (amountMinor <= 0L)
            {
                return;
            }
            try
            {
                Budget? budget = Budget._;
                if (budget == null)
                {
                    return;
                }
                double dollars = amountMinor / 100.0;
                double before = budget.balance;
                budget.Charge(-dollars);
                if (Math.Abs(budget.balance - before) < 0.0001)
                {
                    budget.balance += dollars;
                }
            }
            catch
            {
                // Ignore if Budget singleton is unavailable during scene transition.
            }
        }        public static string FormatBpPercent(int bp)
        {
            return (bp / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + "%";
        }

        public static string FormatSignedBpPercent(int bp)
        {
            string sign = bp > 0 ? "+" : string.Empty;
            return sign + (bp / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + "%";
        }

        public static string FormatMinorCurrency(long minor)
        {
            double dollars = minor / 100.0;
            return FormatCurrency(dollars);
        }

        public static string FormatCurrency(double dollars)
        {
            double abs = Math.Abs(dollars);
            string sign = dollars < 0 ? "-" : string.Empty;
            if (abs >= 1_000_000_000.0)
            {
                return sign + "$" + (abs / 1_000_000_000.0).ToString("0.00", CultureInfo.InvariantCulture) + "B";
            }

            if (abs >= 1_000_000.0)
            {
                return sign + "$" + (abs / 1_000_000.0).ToString("0.00", CultureInfo.InvariantCulture) + "M";
            }

            if (abs >= 1_000.0)
            {
                return sign + "$" + (abs / 1_000.0).ToString("0.0", CultureInfo.InvariantCulture) + "K";
            }

            return sign + "$" + abs.ToString("0", CultureInfo.InvariantCulture);
        }
    }
}
