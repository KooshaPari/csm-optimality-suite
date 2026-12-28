using System;
using Csm.Optimality.Core.Eras;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Csm.Optimality.Shared
{
    /// <summary>Native-bar era controls. All callers read the same immutable city contract.</summary>
    public static class EraProgressionControls
    {
        public static int ObservedMaturityTier { get; set; } = 1;
        public static int ObservedIndustryCount { get; set; }

        public static string Describe()
        {
            var era = CrossModBus.GetEraProgressionSnapshot();
            return $"{era.Mode}: {era.ActiveEra} / {era.SettlementLevel}, maturity ≤{era.DistrictMaturityTierCap}";
        }

        public static void Install(Transform parent, Action<string> log, bool includeMode = false)
        {
            GameObject? indicator = null;
            void Refresh()
            {
                var text = indicator?.GetComponentInChildren<TextMeshProUGUI>(true);
                if (text != null) text.text = Describe();
            }
            indicator = NativeBottomBarKit.AddClonedButton(parent, "EraIndicator", Describe(), 280f, Refresh, log);
            if (indicator != null) indicator.AddComponent<EraIndicatorRevisionSync>();
            NativeBottomBarKit.AddClonedButton(parent, "EraAdvance", "Era: Advance", 150f, () =>
            {
                int population = CityMacroCollector.Collect().Macro.Population;
                var industries = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                foreach (var lot in LotManager.lots ?? Array.Empty<LotUnit>())
                {
                    if (lot?.data == null || (lot.data.state != LotState.Built && lot.data.state != LotState.Upgrading)) continue;
                    var estate = (EstateType)lot.data.estate;
                    if ((estate == EstateType.BI || estate == EstateType.AI) && !string.IsNullOrEmpty(lot.data.buildingSetID))
                        industries.Add(lot.data.buildingSetID);
                }
                ObservedIndustryCount = industries.Count;
                var before = CrossModBus.GetEraProgressionSnapshot();
                var after = CrossModBus.AdvanceEraProgression(population, ObservedMaturityTier, ObservedIndustryCount);
                Refresh();
                string message = after.SettlementLevel == before.SettlementLevel
                    ? "Era locked: meet population, maturity and industry requirements. " + Describe()
                    : "Era advanced: " + Describe();
                ShowFeedback(parent.gameObject, message, log);
            }, log);
            if (includeMode)
                NativeBottomBarKit.AddClonedButton(parent, "EraMode", "Era: Toggle Mode", 170f, () =>
                {
                    var current = CrossModBus.GetEraProgressionSnapshot();
                    CrossModBus.PublishEraProgression(current.Mode == EraProgressionMode.LegacyUnlocked
                        ? new EraProgressionSnapshot(EraProgressionMode.EraCoupled, EraId.Era0_Encampment, SettlementLevel.Encampment)
                        : EraProgressionSnapshot.LegacyUnlocked);
                    Refresh();
                    ShowFeedback(parent.gameObject, Describe(), log);
                }, log);
        }

        public static void ShowFeedback(GameObject anchor, string message, Action<string> log)
        {
            log(message);
            var feedback = anchor.GetComponent<EraGateTooltip>();
            if (feedback == null) feedback = anchor.AddComponent<EraGateTooltip>();
            feedback.Show(message);
        }
    }

    public sealed class EraIndicatorRevisionSync : MonoBehaviour
    {
        private long _seenRevision = -1;
        private void OnEnable() { Refresh(); }
        private void Update() { Refresh(); }
        private void Refresh()
        {
            long revision = CrossModBus.EraRevision;
            if (_seenRevision == revision) return;
            var text = GetComponentInChildren<TextMeshProUGUI>(true);
            if (text == null) return;
            text.text = EraProgressionControls.Describe();
            _seenRevision = revision;
        }
    }

    /// <summary>Short-lived, native-canvas tooltip feedback for a rejected era-gated click.</summary>
    public sealed class EraGateTooltip : MonoBehaviour, IPointerExitHandler
    {
        private GameObject? _bubble;
        private float _hideAt;
        public void Show(string message)
        {
            if (_bubble == null)
            {
                _bubble = new GameObject("EraGateFeedback", typeof(RectTransform), typeof(TextMeshProUGUI));
                _bubble.transform.SetParent(transform, false);
                var rect = (RectTransform)_bubble.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 0f);
                rect.anchoredPosition = new Vector2(0f, 12f);
                rect.sizeDelta = new Vector2(600f, 90f);
                var text = _bubble.GetComponent<TextMeshProUGUI>();
                text.fontSize = 18f;
                text.color = Color.white;
                text.raycastTarget = false;
            }
            _bubble.GetComponent<TextMeshProUGUI>().text = message;
            _bubble.SetActive(true);
            _hideAt = Time.unscaledTime + 5f;
        }
        private void Update()
        {
            if (_bubble != null && Time.unscaledTime >= _hideAt) _bubble.SetActive(false);
        }
        public void OnPointerExit(PointerEventData eventData)
        {
            if (_bubble != null) _bubble.SetActive(false);
        }
    }
}
