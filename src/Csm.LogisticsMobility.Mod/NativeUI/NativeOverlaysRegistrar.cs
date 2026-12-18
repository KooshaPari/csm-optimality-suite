using System;
using System.Collections.Generic;
using HarmonyLib;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.LogisticsMobility.Mod.NativeUI
{
    /// <summary>
    /// Native Overlays integration for DLC 1 (Indicator >= 100):
    /// 1. 3D instanced building bars via Overlays.GetBuildingBar postfix.
    /// 2. 256x256 smooth RGBA Texture2D terrain-draped blob overlay via Overlays._._decalMaterial
    ///    (_AreaDataTexture / _DisplayMode = 0), cleanly restoring vanilla _areaDataTexture on TurnOffAllOverlays.
    /// 3. SGModDraw.Polyline strictly for active logistics corridors (when Logistics InfoView is open)
    ///    and inspected lot / hovered agent route lines — zero permanent billboard Marker/Label clutter.
    /// </summary>
    public static class NativeOverlaysRegistrar
    {
        public const int ModIndicatorMin = 100;
        public const string ModOverlayId = "CsmLogistics";
        public const string ModOverlayLabel = "Logistics";
        private const string TemplateButtonId = "Efficiency";

        private static readonly Dictionary<int, (float Score, int Occupants)> Scores =
            new Dictionary<int, (float Score, int Occupants)>();

        private static readonly TerrainBlobOverlay BlobOverlay = new TerrainBlobOverlay();
        private static readonly List<Vector3> PolylineBuffer = new List<Vector3>(8);

        private static SGModDraw? _corridorDraw;
        private static Func<IReadOnlyCollection<int>>? _serviceLotsProvider;
        private static Func<IReadOnlyCollection<int>>? _deferredLotsProvider;
        private static Action<string>? _logger;
        private static int _inspectedLotId = -1;
        private static bool _buttonRegistered;
        private static string _eraBadgeText = string.Empty;

        public static Type[] TargetParameterTypes()
        {
            return new[]
            {
                typeof(LotUnit),
                typeof(Indicator),
                typeof(float).MakeByRefType(),
                typeof(int).MakeByRefType(),
            };
        }

        public static void SetVisualizationSources(
            Func<IReadOnlyCollection<int>> serviceLotsProvider,
            Func<IReadOnlyCollection<int>> deferredLotsProvider,
            Action<string> log)
        {
            _serviceLotsProvider = serviceLotsProvider;
            _deferredLotsProvider = deferredLotsProvider;
            _logger = log;
        }

        public static void SetEraBadgeText(string text)
        {
            _eraBadgeText = string.IsNullOrWhiteSpace(text) ? string.Empty : text;
        }

        public static string GetEraBadgeText() => _eraBadgeText;

        public static void SetLotScore(int lotIndex, float score, int occupants)
        {
            float clamped = Math.Max(0f, Math.Min(100f, score));
            Scores[lotIndex] = (clamped, Math.Max(0, occupants));
        }

        public static void RemoveLotScore(int lotIndex)
        {
            Scores.Remove(lotIndex);
            if (_inspectedLotId == lotIndex)
            {
                _inspectedLotId = -1;
            }
        }

        public static void ClearScores()
        {
            Scores.Clear();
            _inspectedLotId = -1;
            _eraBadgeText = string.Empty;
            ClearCorridorLines();
            BlobOverlay.Dispose();
        }

        public static int ScoreCount => Scores.Count;

        /// <summary>
        /// ADV-4: clears the cached overlay-button registration flag on scene unload. The cloned button
        /// lives on Overlays._.overlaySpriteGroup which is rebuilt per city, so retaining the flag would
        /// leave a stale registration after a reload.
        /// </summary>
        public static void ResetButtonRegistration()
        {
            _buttonRegistered = false;
        }

        public static bool IsLogisticsOverlayActive()
        {
            return Overlays._ != null && (int)Overlays._.overlayType == ModIndicatorMin;
        }

        public static void GetBuildingBar_Postfix(LotUnit lu, Indicator indicator, ref float score, ref int occupants, ref bool __result)
        {
            if ((int)indicator < ModIndicatorMin || lu == null || lu.data == null)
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
        /// Harmony postfix on Overlays.TurnOffAllOverlays(): restores vanilla _areaDataTexture and
        /// _overlayRamp on _decalMaterial and clears SGModDraw corridor polylines.
        /// </summary>
        public static void TurnOffAllOverlays_Postfix(Overlays __instance)
        {
            BlobOverlay.RestoreVanilla(__instance);
            ClearCorridorLines();
        }

        /// <summary>
        /// Harmony postfix on Census.ShowLotData(LotUnit): draws a clean SGModDraw.Polyline
        /// supply corridor for the inspected lot when it is a logistics hub or material-gated lot.
        /// </summary>
        public static void ShowLotData_Postfix(LotUnit lu)
        {
            _inspectedLotId = (lu != null && lu.data != null) ? lu.data.lotIndex : -1;
            RefreshCorridorLines();
            if (!string.IsNullOrEmpty(_eraBadgeText))
            {
                SGModAPI.Notify("[Cross-DLC] " + _eraBadgeText, 3f);
            }
        }

        public static void RefreshActiveVisualization()
        {
            if (Overlays._ != null && IsLogisticsOverlayActive())
            {
                IReadOnlyCollection<int> serviceLots = _serviceLotsProvider?.Invoke() ?? Array.Empty<int>();
                IReadOnlyCollection<int> deferredLots = _deferredLotsProvider?.Invoke() ?? Array.Empty<int>();
                BlobOverlay.Activate(Overlays._, serviceLots, deferredLots, _logger ?? (_ => { }));
            }

            RefreshCorridorLines();
        }

        /// <summary>
        /// Safe to call only inside SGModAPI.TrafficUpdated. Draws an A* destination corridor
        /// polyline for the hovered/near-cursor agent when inspecting a lot or viewing Logistics.
        /// </summary>
        public static void RefreshCorridorLinesWithTraffic()
        {
            RefreshCorridorLines();

            if (!IsLogisticsOverlayActive() && _inspectedLotId < 0)
            {
                return;
            }

            if (!TrafficManager.agentsNearCursor.IsCreated || TrafficManager.agentsNearCursor.Length == 0 ||
                !TrafficManager.allAgents.IsCreated)
            {
                return;
            }

            NativeArray<TrafficAgent> agents = TrafficManager.allAgents;
            int hoveredIdx = TrafficManager.agentsNearCursor[0];
            if (hoveredIdx < 0 || hoveredIdx >= agents.Length)
            {
                return;
            }

            TrafficAgent agent = agents[hoveredIdx];
            if (agent.state == AgentState.Empty)
            {
                return;
            }

            int destNodeIdx = TrafficManager.GetAllNodesIndex(agent.destination.x, agent.destination.y);
            if (TrafficManager.allNodes == null || destNodeIdx < 0 || destNodeIdx >= TrafficManager.allNodes.Length)
            {
                return;
            }

            Vector3 startPos = (Vector3)agent.lanePosition + new Vector3(0f, 1.5f, 0f);
            Vector3 endPos = TrafficManager.allNodes[destNodeIdx].position + new Vector3(0f, 1.5f, 0f);
            if ((endPos - startPos).sqrMagnitude < 4f)
            {
                return;
            }

            SGModDraw draw = EnsureCorridorDraw();
            PolylineBuffer.Clear();
            PolylineBuffer.Add(startPos);
            PolylineBuffer.Add(Vector3.Lerp(startPos, endPos, 0.5f) + new Vector3(0f, 4f, 0f));
            PolylineBuffer.Add(endPos);
            draw.Polyline(PolylineBuffer, new Color(0.25f, 0.90f, 1f, 0.92f), width: 2.2f);
        }

        public static bool TryRegisterOverlayButton(Action<string> log)
        {
            _logger = log;
            if (_buttonRegistered)
            {
                return true;
            }

            Overlays? overlays = Overlays._;
            if (overlays == null || overlays.overlaySpriteGroup == null)
            {
                log("[Overlay] Overlays._ or overlaySpriteGroup is null; overlay button skipped.");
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
                log("[Overlay] template overlay button 'Efficiency' not found; overlay button skipped.");
                return false;
            }

            Button clone = UnityEngine.Object.Instantiate(template.button, template.button.transform.parent);
            clone.name = "Btn_" + ModOverlayId;
            clone.onClick.RemoveAllListeners();
            clone.onClick.AddListener(() => ShowModOverlay(overlays, log));

            var entry = new ButtonSpriteGroup.GroupButton
            {
                buttonID = ModOverlayId,
                button = clone,
                activeSprite = template.activeSprite,
                inactiveSprite = template.inactiveSprite,
            };

            var list = new List<ButtonSpriteGroup.GroupButton>(group.buttons ?? Array.Empty<ButtonSpriteGroup.GroupButton>());
            list.Add(entry);
            group.buttons = list.ToArray();
            _buttonRegistered = true;
            log("[Overlay] registered overlay button '" + ModOverlayId + "'.");
            return true;
        }

        private static void ShowModOverlay(Overlays overlays, Action<string> log)
        {
            try
            {
                System.Reflection.MethodInfo? display = AccessTools.Method(
                    typeof(Overlays), "DisplayBuildingBars", new[] { typeof(Indicator), typeof(string) });
                if (display == null)
                {
                    log("[Overlay] DisplayBuildingBars(Indicator, string) not found; click ignored.");
                    return;
                }

                Indicator modIndicator = (Indicator)ModIndicatorMin;
                display.Invoke(overlays, new object[] { modIndicator, ModOverlayId });

                if (overlays.overlayType == modIndicator)
                {
                    RefreshActiveVisualization();
                }
            }
            catch (Exception ex)
            {
                log("[Overlay] click failed: " + ex.Message);
            }
        }

        private static void RefreshCorridorLines()
        {
            ClearCorridorLines();

            bool overlayActive = IsLogisticsOverlayActive();
            if (!overlayActive && _inspectedLotId < 0)
            {
                return;
            }

            LotUnit[]? lots = LotManager.lots;
            if (lots == null)
            {
                return;
            }

            IReadOnlyCollection<int> serviceLots = _serviceLotsProvider?.Invoke() ?? Array.Empty<int>();
            IReadOnlyCollection<int> deferredLots = _deferredLotsProvider?.Invoke() ?? Array.Empty<int>();
            if (serviceLots.Count == 0 || deferredLots.Count == 0)
            {
                return;
            }

            if (overlayActive)
            {
                foreach (int deferredId in deferredLots)
                {
                    DrawNearestCorridor(lots, deferredId, serviceLots, new Color(0.95f, 0.65f, 0.15f, 0.85f));
                }
            }
            else if (_inspectedLotId >= 0)
            {
                DrawNearestCorridor(lots, _inspectedLotId, serviceLots, new Color(0.20f, 0.90f, 0.55f, 0.90f));
            }
        }

        private static void DrawNearestCorridor(LotUnit[] lots, int targetLotId, IReadOnlyCollection<int> hubLotIds, Color color)
        {
            if (targetLotId < 0 || targetLotId >= lots.Length)
            {
                return;
            }

            LotUnit target = lots[targetLotId];
            if (target == null || target.data == null)
            {
                return;
            }

            Vector3 dst = target.data.center;
            LotUnit? bestHub = null;
            float bestDistSq = float.MaxValue;
            foreach (int hubId in hubLotIds)
            {
                if (hubId == targetLotId || hubId < 0 || hubId >= lots.Length)
                {
                    continue;
                }

                LotUnit candidate = lots[hubId];
                if (candidate == null || candidate.data == null)
                {
                    continue;
                }

                float dSq = (candidate.data.center - dst).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestHub = candidate;
                }
            }

            if (bestHub == null || bestHub.data == null)
            {
                return;
            }

            Vector3 src = bestHub.data.center + new Vector3(0f, 2f, 0f);
            Vector3 end = dst + new Vector3(0f, 2f, 0f);
            Vector3 mid = Vector3.Lerp(src, end, 0.5f) + new Vector3(0f, 12f, 0f);

            SGModDraw draw = EnsureCorridorDraw();
            PolylineBuffer.Clear();
            PolylineBuffer.Add(src);
            PolylineBuffer.Add(mid);
            PolylineBuffer.Add(end);
            draw.Polyline(PolylineBuffer, color, width: 2.5f);
        }

        private static SGModDraw EnsureCorridorDraw()
        {
            _corridorDraw ??= new SGModDraw();
            _corridorDraw.visible = true;
            return _corridorDraw;
        }

        private static void ClearCorridorLines()
        {
            _corridorDraw?.Clear();
        }
    }
}
