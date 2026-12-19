#!/usr/bin/env python3
"""CSM: Civic Pulse Advisor -- Loopback HTTP/MCP newspaper & policy advisor CLI.

Pure Python 3 standard-library client for Csm.CivicPulse.Mod (default: http://127.0.0.1:18642).
Supports both JSON-RPC 2.0 MCP (/mcp) and REST (/health, /api/v1/*) transports, an offline
local edition generator with sliding-window headline deduplication, an optional env-configured
OpenAI-compatible / Ollama LLM mode with automatic fallback to local mode, a live terminal
status dashboard (--status), single-shot (--once), and polling daemon (--watch <seconds>).
"""

from __future__ import annotations

import argparse
from collections import deque
from dataclasses import dataclass, field
import hashlib
import json
import os
import re
import sys
import textwrap
import time
from typing import Any, Dict, List, Optional, Sequence, Tuple
import urllib.error
import urllib.request

DEFAULT_URL = "http://127.0.0.1:18642"
DEFAULT_SOURCE = "Civic Advisor"
DEFAULT_TIMEOUT = 5.0
DEFAULT_LLM_TIMEOUT = 15.0
DEFAULT_LLM_MODEL = "llama3.2"
DEFAULT_DEDUP_WINDOW = 32

MAX_TITLE_LEN = 120
MAX_BODY_LEN = 1000
MAX_SOURCE_LEN = 48

SEVERITY_RANK = {
    "critical": 4,
    "warning": 3,
    "watch": 2,
    "info": 1,
}

HIGH_UNREST_LEVELS = {
    "protest",
    "protests",
    "strike",
    "strikes",
    "riot",
    "riots",
    "revolt",
    "uprising",
    "crisis",
    "critical",
    "high",
    "severe",
    "martial",
}

DISTRESSED_CREDIT_RATINGS = {
    "bb+",
    "bb",
    "bb-",
    "b+",
    "b",
    "b-",
    "ccc",
    "cc",
    "c",
    "d",
    "sd",
    "junk",
    "default",
}


class CivicPulseError(RuntimeError):
    """Raised when communication with Csm.CivicPulse.Mod fails."""


def sanitize_text(text: str, max_len: int, single_line: bool = False) -> str:
    """Strip control characters and enforce HeadlineIngressQueue length limits."""
    if not text:
        return ""
    cleaned_chars: List[str] = []
    for ch in text:
        code = ord(ch)
        if ch in ("\r", "\n"):
            cleaned_chars.append(" " if single_line else "\n")
        elif ch == "\t":
            cleaned_chars.append(" ")
        elif code < 0x20 or code == 0x7F:
            continue
        else:
            cleaned_chars.append(ch)
    cleaned = "".join(cleaned_chars)
    if single_line:
        cleaned = re.sub(r"\s+", " ", cleaned).strip()
    else:
        cleaned = re.sub(r"[ \t]+", " ", cleaned)
        cleaned = re.sub(r"\n{3,}", "\n\n", cleaned).strip()
    if len(cleaned) > max_len:
        if max_len > 3:
            cleaned = cleaned[: max_len - 3].rstrip() + "..."
        else:
            cleaned = cleaned[:max_len]
    return cleaned


def _as_dict(value: Any) -> Dict[str, Any]:
    return value if isinstance(value, dict) else {}


def _as_list(value: Any) -> List[Any]:
    return value if isinstance(value, list) else []


def _as_float(value: Any, default: float = 0.0) -> float:
    if isinstance(value, bool):
        return default
    if isinstance(value, (int, float)):
        return float(value)
    if isinstance(value, str):
        try:
            return float(value.strip())
        except ValueError:
            return default
    return default


def _as_int(value: Any, default: int = 0) -> int:
    if isinstance(value, bool):
        return default
    if isinstance(value, int):
        return value
    if isinstance(value, float):
        return int(value)
    if isinstance(value, str):
        try:
            return int(float(value.strip()))
        except ValueError:
            return default
    return default


def _as_bool(value: Any, default: bool = False) -> bool:
    if isinstance(value, bool):
        return value
    if isinstance(value, (int, float)):
        return value != 0
    if isinstance(value, str):
        lowered = value.strip().lower()
        if lowered in ("true", "1", "yes", "on"):
            return True
        if lowered in ("false", "0", "no", "off"):
            return False
    return default


def _as_str(value: Any, default: str = "") -> str:
    if value is None:
        return default
    return str(value).strip()


def _fmt_money(amount: float) -> str:
    sign = "-" if amount < 0 else ""
    val = abs(amount)
    if val >= 1_000_000_000:
        return f"{sign}${val / 1_000_000_000:.2f}B"
    if val >= 1_000_000:
        return f"{sign}${val / 1_000_000:.2f}M"
    if val >= 1_000:
        return f"{sign}${val / 1_000:.1f}K"
    return f"{sign}${val:,.0f}"


def _fmt_signed_money(amount: float) -> str:
    prefix = "+" if amount > 0 else ""
    return f"{prefix}{_fmt_money(amount)}"


@dataclass
class CausalAlert:
    id: str
    title: str
    severity: str
    root_cause: str
    chain_steps: List[str] = field(default_factory=list)
    suggested_action: str = ""
    impact_score_bp: int = 0

    @property
    def severity_rank(self) -> int:
        return SEVERITY_RANK.get(self.severity.lower(), 0)


@dataclass
class CityTelemetry:
    warming_up: bool = False
    year: int = 0
    month_index: int = 0
    day_of_month: int = 1
    population: int = 0
    unemployment_pct: float = 0.0
    average_tax_pct: float = 0.0
    qol_pct: float = 0.0
    education_pct: float = 0.0
    security_pct: float = 0.0
    rent_affordability_pct: float = 0.0

    balance: float = 0.0
    monthly_cash_flow: float = 0.0
    total_tax_revenue: float = 0.0
    total_expenses: float = 0.0
    debt_total: float = 0.0
    reserves_total: float = 0.0
    debt_to_gdp_pct: float = 0.0
    inflation_pct: float = 0.0
    policy_rate_pct: float = 0.0
    credit_rating: str = "N/A"

    statecraft_linked: bool = False
    government_type: str = "Unknown"
    government_type_name: str = "Unknown"
    economic_axis: float = 0.0
    civil_liberties_axis: float = 0.0
    approval_pct: float = 50.0
    ruling_coalition: str = "Unknown"
    months_until_election: int = 0
    is_autocracy: bool = False
    gini_pct: float = 0.0
    unrest_level: str = "Calm"
    unrest_score_pct: float = 0.0
    active_policies: int = 0
    district_count: int = 0

    power_rel: float = 100.0
    power_load_pct: float = 0.0
    water_rel: float = 100.0
    water_load_pct: float = 0.0
    waste_rel: float = 100.0
    trash_piles: int = 0
    avg_congestion_pct: float = 0.0
    peak_congestion_pct: float = 0.0

    polity_name: str = ""
    at_war: bool = False
    war_count: int = 0
    war_enemies: List[str] = field(default_factory=list)
    war_exhaustion_pct: float = 0.0
    military_readiness_pct: float = 100.0
    mobilization_level: str = "Peacetime"
    diplomatic_stance: str = "Neutral"

    # Cross-DLC shared state (DLC 1 logistics -> DLC 2 governance -> DLC 3 maturity)
    cross_dlc_linked: bool = False
    cross_dlc_era: str = ""
    cross_dlc_shortage: str = ""
    cross_dlc_unrest_delta_bp: int = 0
    cross_dlc_approval_delta_bp: int = 0
    cross_dlc_approval_bp: int = 0
    cross_dlc_unrest_score_bp: int = 0
    cross_dlc_maturity_pressure_bp: int = 0
    cross_dlc_growth_throttled: bool = False
    # Optional Civis warfare bus payload (civisWarfare in /api/v1/cross-dlc).
    civis_warfare_diplomacy_state: str = "Peace"
    civis_warfare_conflict_severity_bp: int = 0
    civis_warfare_supply_demand_units: int = 0
    civis_warfare_mobilized_ratio_bp: int = 0

    causal_alerts: List[CausalAlert] = field(default_factory=list)

    def to_compact_dict(self) -> Dict[str, Any]:
        """Compact JSON-serializable summary suitable for LLM prompts or --json output."""
        data: Dict[str, Any] = {
            "warming_up": self.warming_up,
            "date": {
                "year": self.year,
                "month_index": self.month_index,
                "day": self.day_of_month,
            },
            "population": self.population,
            "macro": {
                "unemployment_pct": round(self.unemployment_pct, 2),
                "average_tax_pct": round(self.average_tax_pct, 2),
                "qol_pct": round(self.qol_pct, 2),
                "security_pct": round(self.security_pct, 2),
                "rent_affordability_pct": round(self.rent_affordability_pct, 2),
            },
            "fiscal": {
                "balance": round(self.balance, 2),
                "monthly_cash_flow": round(self.monthly_cash_flow, 2),
                "debt_total": round(self.debt_total, 2),
                "debt_to_gdp_pct": round(self.debt_to_gdp_pct, 2),
                "inflation_pct": round(self.inflation_pct, 2),
                "credit_rating": self.credit_rating,
                "policy_rate_pct": round(self.policy_rate_pct, 2),
            },
            "politics": {
                "statecraft_linked": self.statecraft_linked,
                "regime": self.government_type_name or self.government_type,
                "economic_axis": round(self.economic_axis, 1),
                "civil_liberties_axis": round(self.civil_liberties_axis, 1),
                "approval_pct": round(self.approval_pct, 1),
                "ruling_coalition": self.ruling_coalition,
                "months_until_election": self.months_until_election,
                "is_autocracy": self.is_autocracy,
                "unrest_level": self.unrest_level,
                "unrest_score_pct": round(self.unrest_score_pct, 1),
                "gini_pct": round(self.gini_pct, 1),
            },
            "infrastructure": {
                "power_rel": round(self.power_rel, 1),
                "water_rel": round(self.water_rel, 1),
                "waste_rel": round(self.waste_rel, 1),
                "trash_piles": self.trash_piles,
                "avg_congestion_pct": round(self.avg_congestion_pct, 1),
                "peak_congestion_pct": round(self.peak_congestion_pct, 1),
            },
            "warfare": {
                "polity_name": self.polity_name,
                "at_war": self.at_war,
                "war_count": self.war_count,
                "war_enemies": self.war_enemies,
                "war_exhaustion_pct": round(self.war_exhaustion_pct, 1),
                "mobilization_level": self.mobilization_level,
            },
            "cross_dlc": {
                "linked": self.cross_dlc_linked,
                "era": self.cross_dlc_era,
                "shortageSeverity": self.cross_dlc_shortage,
                "shortageAlerts": self.cross_dlc_shortage if self.cross_dlc_shortage not in ("", "None") else [],
                "unrestDeltaBp": self.cross_dlc_unrest_delta_bp,
                "approvalDeltaBp": self.cross_dlc_approval_delta_bp,
                "approvalBp": self.cross_dlc_approval_bp,
                "unrestScoreBp": self.cross_dlc_unrest_score_bp,
                "maturityPressureBp": self.cross_dlc_maturity_pressure_bp,
                "growthThrottled": self.cross_dlc_growth_throttled,
                "eraStatus": {"era": self.cross_dlc_era, "linked": self.cross_dlc_linked},
                "civisWarfare": {
                    "diplomacyState": self.civis_warfare_diplomacy_state,
                    "conflictSeverityBp": self.civis_warfare_conflict_severity_bp,
                    "supplyDemandUnits": self.civis_warfare_supply_demand_units,
                    "mobilizedRatioBp": self.civis_warfare_mobilized_ratio_bp,
                },
            },
            "top_causal_alerts": [
                {
                    "id": a.id,
                    "title": a.title,
                    "severity": a.severity,
                    "root_cause": a.root_cause,
                    "suggested_action": a.suggested_action,
                    "impact_score_bp": a.impact_score_bp,
                }
                for a in self.causal_alerts[:5]
            ],
        }
        return data


@dataclass
class HeadlineCandidate:
    category: str
    title: str
    body: str


@dataclass
class CivicEdition:
    category: str
    title: str
    body: str
    source: str
    advisories: List[str] = field(default_factory=list)
    generator: str = "local"
    fallback_reason: Optional[str] = None
    candidates: List[HeadlineCandidate] = field(default_factory=list)


def normalize_telemetry(
    snapshot: Dict[str, Any],
    causal: Optional[Dict[str, Any]] = None,
    statecraft: Optional[Dict[str, Any]] = None,
) -> CityTelemetry:
    """Normalize raw CivicPulse snapshot + causal + statecraft payloads into CityTelemetry."""
    if not snapshot or snapshot.get("status") == "warming_up":
        return CityTelemetry(warming_up=True)

    core = _as_dict(snapshot.get("core")) if "core" in snapshot else snapshot
    live = _as_dict(snapshot.get("live"))
    macro = _as_dict(core.get("macro"))
    sc = _as_dict(core.get("statecraft"))
    sc_summary = _as_dict(statecraft)
    approval = _as_dict(sc.get("approval"))
    utilities = _as_dict(live.get("utilities"))
    traffic = _as_dict(live.get("traffic"))

    # Parse causal alerts from /api/v1/causal (or MCP get_causal_diagnostics), falling back to core.causalAlerts
    raw_alerts = _as_list(_as_dict(causal).get("alerts"))
    if not raw_alerts:
        raw_alerts = _as_list(core.get("causalAlerts"))

    alerts: List[CausalAlert] = []
    seen_alert_ids = set()
    for item in raw_alerts:
        if not isinstance(item, dict):
            continue
        alert_id = _as_str(item.get("id"), "alert")
        title = _as_str(item.get("title"), "City Alert")
        dedup_key = (alert_id, title)
        if dedup_key in seen_alert_ids:
            continue
        seen_alert_ids.add(dedup_key)
        alerts.append(
            CausalAlert(
                id=alert_id,
                title=title,
                severity=_as_str(item.get("severity"), "Info"),
                root_cause=_as_str(item.get("rootCause") or item.get("root_cause")),
                chain_steps=[
                    _as_str(step)
                    for step in _as_list(item.get("chainSteps") or item.get("chain_steps"))
                    if _as_str(step)
                ],
                suggested_action=_as_str(item.get("suggestedAction") or item.get("suggested_action")),
                impact_score_bp=_as_int(item.get("impactScoreBp") or item.get("impact_score_bp"), 0),
            )
        )
    alerts.sort(key=lambda a: (a.severity_rank, a.impact_score_bp), reverse=True)

    # Unemployment: basis points or live workforce ratio
    unemployment_bp = _as_int(macro.get("unemploymentBp"), -1)
    if unemployment_bp >= 0:
        unemployment_pct = unemployment_bp / 100.0
    else:
        active_wf = _as_int(live.get("activeWorkforce"), 0)
        unemp_wf = _as_int(live.get("unemployedWorkforce"), 0)
        unemployment_pct = (unemp_wf / active_wf * 100.0) if active_wf > 0 else 0.0

    # Inflation: prefer live percentage if present, else statecraft annualizedInflationBp
    if "inflationRatePct" in live:
        inflation_pct = _as_float(live.get("inflationRatePct"), 0.0)
    else:
        infl_bp = _as_int(
            sc_summary.get("annualizedInflationBp", sc.get("annualizedInflationBp", 0)),
            0,
        )
        inflation_pct = infl_bp / 100.0

    # Approval: statecraft summary or core.statecraft.approval.totalBp
    if "approvalBp" in sc_summary:
        approval_pct = _as_int(sc_summary.get("approvalBp"), 5000) / 100.0
    elif "totalBp" in approval:
        approval_pct = _as_int(approval.get("totalBp"), 5000) / 100.0
    else:
        approval_pct = _as_float(sc.get("approvalPct"), 50.0)

    # Power/Water load percentages
    power_cap = _as_float(utilities.get("powerCap"), 0.0)
    power_use = _as_float(utilities.get("powerUse"), 0.0)
    power_load = (power_use / power_cap * 100.0) if power_cap > 0 else 0.0

    water_cap = _as_float(utilities.get("waterCap"), 0.0)
    water_use = _as_float(utilities.get("waterUse"), 0.0)
    water_load = (water_use / water_cap * 100.0) if water_cap > 0 else 0.0

    # Optional Warfare / Polity telemetry (from Mod 8 CivisMetropolis or CrossModBus)
    warfare = (
        _as_dict(snapshot.get("warfare"))
        or _as_dict(live.get("warfare"))
        or _as_dict(core.get("warfare"))
        or _as_dict(snapshot.get("civis"))
        or _as_dict(live.get("civis"))
    )
    polity = (
        _as_dict(snapshot.get("polity"))
        or _as_dict(live.get("polity"))
        or _as_dict(core.get("polity"))
        or _as_dict(warfare.get("polity"))
    )

    war_enemies_raw = _as_list(warfare.get("enemies") or warfare.get("activeEnemies") or polity.get("enemies"))
    war_enemies = [_as_str(e) for e in war_enemies_raw if _as_str(e)]
    war_count = _as_int(warfare.get("activeWars", warfare.get("warCount", len(war_enemies))), len(war_enemies))
    at_war = _as_bool(warfare.get("atWar", warfare.get("isAtWar", False)), False) or war_count > 0 or bool(war_enemies)

    # Also detect warfare via external causal alerts if structured warfare block is absent
    if not at_war:
        for alert in alerts:
            blob = f"{alert.id} {alert.title} {alert.root_cause}".lower()
            if any(tok in blob for tok in ("warfare", "wartime", "at war", "siege", "invasion", "frontline", "mobilization")):
                at_war = True
                war_count = max(war_count, 1)
                break

    # Cross-DLC shared bus payload (from /api/v1/cross-dlc or snapshot.core.crossDlc)
    cross = (
        _as_dict(snapshot.get("crossDlc"))
        or _as_dict(core.get("crossDlc"))
        or _as_dict(live.get("crossDlc"))
    )
    logistics = _as_dict(cross.get("logistics"))
    governance = _as_dict(cross.get("governance"))
    cross_linked = bool(logistics or governance)
    cross_era = _as_str(
        logistics.get("era") or governance.get("activeEra") or sc_summary.get("activeEra"), ""
    )
    cross_shortage = _as_str(logistics.get("severity"), "")
    cross_unrest_delta = _as_int(logistics.get("unrestDeltaBp"), 0)
    cross_approval_delta = _as_int(logistics.get("approvalDeltaBp"), 0)
    cross_approval_bp = _as_int(governance.get("approvalBp"), 0)
    cross_unrest_score_bp = _as_int(governance.get("unrestScoreBp"), 0)
    cross_maturity_bp = _as_int(governance.get("maturityPressureBp"), 0)
    cross_throttled = _as_bool(governance.get("growthThrottled"), False)
    civis_warfare = _as_dict(cross.get("civisWarfare"))
    cw_diplomacy = _as_str(civis_warfare.get("diplomacyState"), "Peace") or "Peace"
    cw_severity = _as_int(civis_warfare.get("conflictSeverityBp"), 0)
    cw_supply = _as_int(civis_warfare.get("supplyDemandUnits"), 0)
    cw_mobilized = _as_int(civis_warfare.get("mobilizedRatioBp"), 0)
    # Reflect a mobilized conflict as at-war for advisor copy when no explicit warfare block exists.
    if cw_severity >= 5000 and not at_war:
        at_war = True
        war_count = max(war_count, 1)

    gov_type = _as_str(sc_summary.get("governmentType") or sc.get("governmentType"), "Unknown")
    gov_name = _as_str(sc_summary.get("governmentTypeName") or sc.get("governmentTypeName"), gov_type)

    return CityTelemetry(
        warming_up=False,
        year=_as_int(core.get("year"), 0),
        month_index=_as_int(core.get("monthIndex"), 0),
        day_of_month=_as_int(live.get("dayOfMonth"), 1),
        population=_as_int(macro.get("population", snapshot.get("population", 0)), 0),
        unemployment_pct=unemployment_pct,
        average_tax_pct=_as_int(macro.get("averageTaxBp"), 0) / 100.0,
        qol_pct=_as_int(macro.get("averageQoLBp"), 0) / 100.0,
        education_pct=_as_int(macro.get("educationBp"), 0) / 100.0,
        security_pct=_as_int(macro.get("securityBp"), 0) / 100.0,
        rent_affordability_pct=_as_int(macro.get("rentAffordabilityBp"), 0) / 100.0,
        balance=_as_float(live.get("balance"), 0.0),
        monthly_cash_flow=_as_float(live.get("monthlyCashFlow"), 0.0),
        total_tax_revenue=_as_float(live.get("totalTaxRevenue"), 0.0),
        total_expenses=_as_float(live.get("totalExpenses"), 0.0),
        debt_total=_as_float(live.get("debtTotal"), 0.0),
        reserves_total=_as_float(live.get("reservesTotal"), 0.0),
        debt_to_gdp_pct=_as_int(macro.get("debtToGdpBp"), 0) / 100.0,
        inflation_pct=inflation_pct,
        policy_rate_pct=_as_int(sc.get("policyRateBp"), 0) / 100.0,
        credit_rating=_as_str(sc_summary.get("creditRating") or sc.get("creditRating"), "N/A"),
        statecraft_linked=_as_bool(sc_summary.get("linked"), bool(sc)),
        government_type=gov_type,
        government_type_name=gov_name,
        economic_axis=_as_int(sc_summary.get("economicAxisBp", sc.get("economicAxisBp", 0)), 0) / 100.0,
        civil_liberties_axis=_as_int(
            sc_summary.get("civilLibertiesAxisBp", sc.get("civilLibertiesAxisBp", 0)),
            0,
        )
        / 100.0,
        approval_pct=approval_pct,
        ruling_coalition=_as_str(sc_summary.get("rulingCoalition") or sc.get("rulingCoalition"), "Unknown"),
        months_until_election=_as_int(
            sc_summary.get("monthsUntilElection", sc.get("monthsUntilElection", 0)),
            0,
        ),
        is_autocracy=_as_bool(sc_summary.get("isAutocracy", sc.get("isAutocracy", False)), False),
        gini_pct=_as_int(sc_summary.get("giniBp", sc.get("giniBp", 0)), 0) / 100.0,
        unrest_level=_as_str(sc_summary.get("unrestLevel") or sc.get("unrestLevel"), "Calm"),
        unrest_score_pct=_as_int(sc_summary.get("unrestScoreBp", sc.get("unrestScoreBp", 0)), 0) / 100.0,
        active_policies=_as_int(
            sc_summary.get("activePolicies", sc.get("activeNonNeutralPolicies", 0)),
            0,
        ),
        district_count=_as_int(sc_summary.get("districtCount"), 0),
        power_rel=_as_float(utilities.get("powerRel"), 100.0),
        power_load_pct=power_load,
        water_rel=_as_float(utilities.get("waterRel"), 100.0),
        water_load_pct=water_load,
        waste_rel=_as_float(utilities.get("wasteRel"), 100.0),
        trash_piles=_as_int(utilities.get("trashPiles"), 0),
        avg_congestion_pct=_as_float(traffic.get("avgCongestionPct"), 0.0),
        peak_congestion_pct=_as_float(traffic.get("peakCongestionPct"), 0.0),
        polity_name=_as_str(polity.get("name") or warfare.get("polityName")),
        at_war=at_war,
        war_count=war_count,
        war_enemies=war_enemies,
        war_exhaustion_pct=_as_float(
            warfare.get("warExhaustionPct", _as_int(warfare.get("warExhaustionBp"), 0) / 100.0),
            0.0,
        ),
        military_readiness_pct=_as_float(warfare.get("militaryReadinessPct"), 100.0),
        mobilization_level=_as_str(
            warfare.get("mobilizationLevel"),
            "Wartime" if at_war else "Peacetime",
        ),
        diplomatic_stance=_as_str(polity.get("stance") or warfare.get("diplomaticStance"), "Neutral"),
        cross_dlc_linked=cross_linked,
        cross_dlc_era=cross_era,
        cross_dlc_shortage=cross_shortage,
        cross_dlc_unrest_delta_bp=cross_unrest_delta,
        cross_dlc_approval_delta_bp=cross_approval_delta,
        cross_dlc_approval_bp=cross_approval_bp,
        cross_dlc_unrest_score_bp=cross_unrest_score_bp,
        cross_dlc_maturity_pressure_bp=cross_maturity_bp,
        cross_dlc_growth_throttled=cross_throttled,
        civis_warfare_diplomacy_state=cw_diplomacy,
        civis_warfare_conflict_severity_bp=cw_severity,
        civis_warfare_supply_demand_units=cw_supply,
        civis_warfare_mobilized_ratio_bp=cw_mobilized,
        causal_alerts=alerts,
    )


class CivicPulseClient:
    """Loopback HTTP + JSON-RPC 2.0 MCP client for Csm.CivicPulse.Mod."""

    def __init__(
        self,
        base_url: str = DEFAULT_URL,
        transport: str = "mcp",
        timeout: float = DEFAULT_TIMEOUT,
    ) -> None:
        self.base_url = base_url.rstrip("/")
        if transport not in ("mcp", "rest"):
            raise ValueError(f"Unsupported transport '{transport}'. Expected 'mcp' or 'rest'.")
        self.transport = transport
        self.timeout = timeout
        self._rpc_id = 0

    def _http_json(
        self,
        method: str,
        path: str,
        payload: Optional[Dict[str, Any]] = None,
    ) -> Tuple[int, Dict[str, Any]]:
        url = f"{self.base_url}{path}"
        data: Optional[bytes] = None
        headers = {"Accept": "application/json"}
        if payload is not None:
            data = json.dumps(payload, separators=(",", ":")).encode("utf-8")
            headers["Content-Type"] = "application/json"

        req = urllib.request.Request(url, data=data, headers=headers, method=method)
        try:
            with urllib.request.urlopen(req, timeout=self.timeout) as resp:
                raw = resp.read().decode("utf-8", errors="replace")
                status = getattr(resp, "status", 200)
        except urllib.error.HTTPError as exc:
            raw = exc.read().decode("utf-8", errors="replace") if exc.fp else ""
            try:
                parsed_err = json.loads(raw) if raw else {"error": str(exc)}
            except json.JSONDecodeError:
                parsed_err = {"error": raw or str(exc)}
            return exc.code, parsed_err
        except (urllib.error.URLError, TimeoutError, OSError) as exc:
            raise CivicPulseError(f"Cannot reach CivicPulse at {url}: {exc}") from exc

        try:
            parsed = json.loads(raw) if raw else {}
        except json.JSONDecodeError as exc:
            raise CivicPulseError(f"Invalid JSON from {method} {url}: {exc}") from exc
        if not isinstance(parsed, dict):
            raise CivicPulseError(f"Unexpected non-object JSON from {method} {url}")
        return status, parsed

    def health(self) -> Dict[str, Any]:
        status, body = self._http_json("GET", "/health")
        if status >= 400:
            raise CivicPulseError(f"Health check failed (HTTP {status}): {body}")
        return body

    def mcp_request(self, method: str, params: Optional[Dict[str, Any]] = None) -> Dict[str, Any]:
        self._rpc_id += 1
        rpc_payload: Dict[str, Any] = {
            "jsonrpc": "2.0",
            "id": self._rpc_id,
            "method": method,
        }
        if params is not None:
            rpc_payload["params"] = params

        status, body = self._http_json("POST", "/mcp", rpc_payload)
        if status >= 400:
            raise CivicPulseError(f"MCP HTTP error {status} for {method}: {body}")
        if "error" in body and body["error"]:
            err = body["error"]
            raise CivicPulseError(f"MCP JSON-RPC error for {method}: {err}")
        result = body.get("result")
        if not isinstance(result, dict):
            raise CivicPulseError(f"MCP response missing 'result' object for {method}: {body}")
        return result

    def list_mcp_tools(self) -> List[Dict[str, Any]]:
        result = self.mcp_request("tools/list", {})
        tools = result.get("tools", [])
        return [t for t in tools if isinstance(t, dict)]

    def call_mcp_tool(self, name: str, arguments: Optional[Dict[str, Any]] = None) -> Tuple[Dict[str, Any], bool]:
        result = self.mcp_request(
            "tools/call",
            {"name": name, "arguments": arguments or {}},
        )
        is_error = bool(result.get("isError", False))
        content = result.get("content", [])
        text_payload = ""
        if isinstance(content, list):
            for item in content:
                if isinstance(item, dict) and item.get("type") == "text":
                    text_payload = str(item.get("text", ""))
                    break
        if not text_payload:
            return {}, is_error
        try:
            parsed = json.loads(text_payload)
            if isinstance(parsed, dict):
                return parsed, is_error
            return {"data": parsed}, is_error
        except json.JSONDecodeError:
            return {"text": text_payload}, is_error

    def get_snapshot(self) -> Dict[str, Any]:
        if self.transport == "mcp":
            payload, is_err = self.call_mcp_tool("get_city_snapshot")
            if is_err:
                raise CivicPulseError(f"MCP get_city_snapshot error: {payload}")
            return payload
        status, body = self._http_json("GET", "/api/v1/snapshot")
        if status >= 400:
            raise CivicPulseError(f"GET /api/v1/snapshot failed (HTTP {status}): {body}")
        return body

    def get_causal(self) -> Dict[str, Any]:
        if self.transport == "mcp":
            payload, is_err = self.call_mcp_tool("get_causal_diagnostics")
            if is_err:
                raise CivicPulseError(f"MCP get_causal_diagnostics error: {payload}")
            return payload
        status, body = self._http_json("GET", "/api/v1/causal")
        if status >= 400:
            raise CivicPulseError(f"GET /api/v1/causal failed (HTTP {status}): {body}")
        return body

    def get_statecraft_summary(self) -> Dict[str, Any]:
        if self.transport == "mcp":
            payload, is_err = self.call_mcp_tool("get_statecraft_summary")
            if is_err:
                raise CivicPulseError(f"MCP get_statecraft_summary error: {payload}")
            return payload
        return {}

    def get_cross_dlc_status(self) -> Dict[str, Any]:
        """Fetch the shared cross-DLC era logistics + governance snapshot."""
        if self.transport == "mcp":
            payload, is_err = self.call_mcp_tool("get_cross_dlc_status")
            if is_err:
                raise CivicPulseError(f"MCP get_cross_dlc_status error: {payload}")
            return payload
        status, body = self._http_json("GET", "/api/v1/cross-dlc")
        if status >= 400:
            raise CivicPulseError(f"GET /api/v1/cross-dlc failed (HTTP {status}): {body}")
        return body

    def fetch_telemetry(self) -> CityTelemetry:
        snapshot = self.get_snapshot()
        causal = self.get_causal()
        statecraft = self.get_statecraft_summary() if self.transport == "mcp" else {}
        cross = self.get_cross_dlc_status()
        if "crossDlc" not in snapshot and "core" not in snapshot:
            merged = dict(snapshot)
            merged["crossDlc"] = cross
            snapshot = merged
        telemetry = normalize_telemetry(snapshot, causal=causal, statecraft=statecraft)
        if not telemetry.cross_dlc_linked and cross:
            # Fallback parse from the dedicated endpoint payload.
            logistics = _as_dict(cross.get("logistics"))
            governance = _as_dict(cross.get("governance"))
            telemetry.cross_dlc_linked = bool(logistics or governance)
            telemetry.cross_dlc_era = _as_str(
                logistics.get("era") or governance.get("activeEra"), ""
            )
            telemetry.cross_dlc_shortage = _as_str(logistics.get("severity"), "")
            telemetry.cross_dlc_unrest_delta_bp = _as_int(logistics.get("unrestDeltaBp"), 0)
            telemetry.cross_dlc_approval_delta_bp = _as_int(logistics.get("approvalDeltaBp"), 0)
            telemetry.cross_dlc_approval_bp = _as_int(governance.get("approvalBp"), 0)
            telemetry.cross_dlc_unrest_score_bp = _as_int(governance.get("unrestScoreBp"), 0)
            telemetry.cross_dlc_maturity_pressure_bp = _as_int(
                governance.get("maturityPressureBp"), 0
            )
            telemetry.cross_dlc_growth_throttled = _as_bool(
                governance.get("growthThrottled"), False
            )
        warfare = _as_dict(cross.get("civisWarfare"))
        if warfare:
            telemetry.civis_warfare_diplomacy_state = _as_str(
                warfare.get("diplomacyState"), "Peace"
            ) or "Peace"
            telemetry.civis_warfare_conflict_severity_bp = _as_int(
                warfare.get("conflictSeverityBp"), 0
            )
            telemetry.civis_warfare_supply_demand_units = _as_int(
                warfare.get("supplyDemandUnits"), 0
            )
            telemetry.civis_warfare_mobilized_ratio_bp = _as_int(
                warfare.get("mobilizedRatioBp"), 0
            )
        return telemetry

    def inject_headline(
        self,
        title: str,
        body: str,
        source: str = DEFAULT_SOURCE,
    ) -> Dict[str, Any]:
        clean_title = sanitize_text(title, MAX_TITLE_LEN, single_line=True)
        clean_body = sanitize_text(body, MAX_BODY_LEN, single_line=False)
        clean_source = sanitize_text(source or DEFAULT_SOURCE, MAX_SOURCE_LEN, single_line=True) or DEFAULT_SOURCE
        if not clean_title or not clean_body:
            raise CivicPulseError("Headline title and body must be non-empty after sanitization.")

        if self.transport == "mcp":
            payload, is_err = self.call_mcp_tool(
                "inject_city_headline",
                {"title": clean_title, "body": clean_body, "source": clean_source},
            )
            if is_err or not payload.get("accepted", False):
                return {"accepted": False, "transport": "mcp", **payload}
            return {"accepted": True, "transport": "mcp", **payload}

        status, resp = self._http_json(
            "POST",
            "/api/v1/news/headline",
            {"title": clean_title, "body": clean_body, "source": clean_source},
        )
        accepted = status in (200, 201, 202) and bool(resp.get("accepted", True))
        return {"accepted": accepted, "status": status, "transport": "rest", **resp}


class HeadlineDeduplicator:
    """Sliding-window deduplication cache preventing repeated identical headlines."""

    def __init__(self, window_size: int = DEFAULT_DEDUP_WINDOW) -> None:
        if window_size <= 0:
            raise ValueError("window_size must be positive.")
        self.window_size = window_size
        self._queue: deque[str] = deque()
        self._seen: set[str] = set()

    @staticmethod
    def fingerprint(title: str) -> str:
        normalized = re.sub(r"\s+", " ", (title or "").strip().lower())
        normalized = re.sub(r"[^a-z0-9 ]+", "", normalized).strip()
        return hashlib.sha256(normalized.encode("utf-8")).hexdigest()[:16]

    def is_duplicate(self, title: str) -> bool:
        return self.fingerprint(title) in self._seen

    def record(self, title: str) -> None:
        fp = self.fingerprint(title)
        if fp in self._seen:
            return
        if len(self._queue) >= self.window_size:
            evicted = self._queue.popleft()
            self._seen.discard(evicted)
        self._queue.append(fp)
        self._seen.add(fp)

    def select_fresh(self, candidates: Sequence[HeadlineCandidate]) -> Optional[HeadlineCandidate]:
        for cand in candidates:
            if not self.is_duplicate(cand.title):
                return cand
        return None

    def __len__(self) -> int:
        return len(self._seen)


class LocalEditionGenerator:
    """100% offline newspaper edition & policy advisory engine."""

    def generate(self, telemetry: CityTelemetry, source: str = DEFAULT_SOURCE) -> CivicEdition:
        if telemetry.warming_up:
            return CivicEdition(
                category="warming_up",
                title="Civic Pulse Telemetry Warming Up",
                body="Waiting for live city simulation data before publishing the first edition.",
                source=source,
                advisories=["Load or unpause a city save so Civic Pulse can capture telemetry."],
                generator="local",
            )

        advisories = self._build_advisories(telemetry)
        candidates = self._build_candidates(telemetry, advisories)
        primary = candidates[0]
        return CivicEdition(
            category=primary.category,
            title=sanitize_text(primary.title, MAX_TITLE_LEN, single_line=True),
            body=sanitize_text(primary.body, MAX_BODY_LEN, single_line=False),
            source=sanitize_text(source, MAX_SOURCE_LEN, single_line=True),
            advisories=advisories,
            generator="local",
            candidates=[
                HeadlineCandidate(
                    category=c.category,
                    title=sanitize_text(c.title, MAX_TITLE_LEN, single_line=True),
                    body=sanitize_text(c.body, MAX_BODY_LEN, single_line=False),
                )
                for c in candidates
            ],
        )

    def _is_unrest_crisis(self, t: CityTelemetry) -> bool:
        if t.unrest_level.lower() in HIGH_UNREST_LEVELS:
            return True
        if t.unrest_score_pct >= 50.0:
            return True
        for alert in t.causal_alerts:
            blob = f"{alert.id} {alert.title}".lower()
            if any(k in blob for k in ("unrest", "strike", "riot", "protest", "revolt")):
                if alert.severity_rank >= SEVERITY_RANK["warning"]:
                    return True
        return False

    def _is_fiscal_crisis(self, t: CityTelemetry) -> bool:
        if t.balance < 0:
            return True
        if t.monthly_cash_flow <= -10_000.0:
            return True
        if t.debt_to_gdp_pct >= 90.0:
            return True
        if t.inflation_pct >= 8.0:
            return True
        if t.credit_rating.lower() in DISTRESSED_CREDIT_RATINGS:
            return True
        for alert in t.causal_alerts:
            blob = f"{alert.id} {alert.title}".lower()
            if any(k in blob for k in ("debt", "deficit", "inflation", "bankrupt", "fiscal", "default")):
                if alert.severity_rank >= SEVERITY_RANK["warning"]:
                    return True
        return False

    def _is_bottleneck(self, t: CityTelemetry) -> bool:
        if any(a.severity_rank >= SEVERITY_RANK["warning"] for a in t.causal_alerts):
            return True
        if t.power_rel < 85.0 or t.water_rel < 85.0 or t.waste_rel < 85.0:
            return True
        if t.avg_congestion_pct >= 65.0 or t.trash_piles >= 15:
            return True
        return False

    def _is_boom(self, t: CityTelemetry) -> bool:
        return (
            t.monthly_cash_flow > 0
            and t.balance >= 0
            and t.approval_pct >= 60.0
            and t.unemployment_pct <= 6.0
            and t.inflation_pct < 5.0
            and t.unrest_score_pct < 25.0
        )

    def _build_advisories(self, t: CityTelemetry) -> List[str]:
        tips: List[str] = []

        if t.at_war:
            if t.war_exhaustion_pct >= 45.0:
                tips.append(
                    f"War exhaustion is elevated ({t.war_exhaustion_pct:.0f}%); prioritize peace talks or rotate front-line supply budgets."
                )
            else:
                tips.append(
                    "Maintain strategic reserves and shield domestic power/transit grids from wartime budget strain."
                )

        if self._is_unrest_crisis(t):
            tips.append(
                f"De-escalate {t.unrest_level.lower()} unrest ({t.unrest_score_pct:.0f}%): ease tax pressure ({t.average_tax_pct:.1f}%) or fund housing/public services."
            )

        if t.monthly_cash_flow < 0 or t.balance < 0:
            tips.append(
                f"Close the {_fmt_money(abs(t.monthly_cash_flow))}/mo deficit by trimming non-essential outlays or expanding commercial tax base."
            )
        if t.inflation_pct >= 6.0:
            tips.append(
                f"Curb {t.inflation_pct:.1f}% inflation: raise the central bank policy rate and halt deficit money printing."
            )
        if t.debt_to_gdp_pct >= 80.0:
            tips.append(
                f"Stabilize sovereign debt ({t.debt_to_gdp_pct:.0f}% of GDP, rating {t.credit_rating}) to avoid higher bond yields."
            )

        for alert in t.causal_alerts[:2]:
            if alert.suggested_action:
                tips.append(f"[{alert.severity}] {alert.title}: {alert.suggested_action}")

        if t.power_rel < 90.0:
            tips.append(f"Expand power generation immediately (grid reliability {t.power_rel:.0f}%).")
        if t.water_rel < 90.0:
            tips.append(f"Add water pumping/treatment capacity (reliability {t.water_rel:.0f}%).")
        if t.waste_rel < 85.0 or t.trash_piles >= 15:
            tips.append(
                f"Clear sanitation backlog (waste reliability {t.waste_rel:.0f}%, {t.trash_piles} trash piles) with added depots or incinerators."
            )
        if t.avg_congestion_pct >= 55.0:
            tips.append(f"Relieve arterial congestion ({t.avg_congestion_pct:.0f}% avg) with transit lines or signal timing.")

        if not tips:
            if self._is_boom(t):
                tips.append(
                    f"Channel the {_fmt_signed_money(t.monthly_cash_flow)}/mo surplus into reserves, transit upgrades, or long-term education."
                )
            else:
                tips.append(
                    f"Monitor approval ({t.approval_pct:.0f}%) ahead of the next election cycle ({t.months_until_election} mo) and keep inflation anchored."
                )
        return tips[:4]

    def _build_candidates(
        self,
        t: CityTelemetry,
        advisories: Sequence[str],
    ) -> List[HeadlineCandidate]:
        candidates: List[HeadlineCandidate] = []
        top_tip = advisories[0] if advisories else "Maintain balanced fiscal and civic fundamentals."
        pop_str = f"{t.population:,}"
        regime = t.government_type_name or t.government_type

        if t.at_war:
            enemies_str = ", ".join(t.war_enemies[:2]) if t.war_enemies else "hostile forces"
            polity_label = t.polity_name or "Metropolis"
            candidates.extend(
                [
                    HeadlineCandidate(
                        "wartime",
                        f"WARTIME ALERT: {polity_label} Mobilizes Amid Conflict With {enemies_str}",
                        (
                            f"Active hostilities ({t.war_count} front(s), {t.mobilization_level}) are testing "
                            f"the {pop_str}-strong city as war exhaustion reaches {t.war_exhaustion_pct:.0f}% "
                            f"and approval stands at {t.approval_pct:.0f}%. Advisory: {top_tip}"
                        ),
                    ),
                    HeadlineCandidate(
                        "wartime",
                        f"Defense Desk: War Exhaustion Hits {t.war_exhaustion_pct:.0f}% Under {regime}",
                        (
                            f"Treasury cash flow sits at {_fmt_signed_money(t.monthly_cash_flow)}/mo while "
                            f"military readiness holds at {t.military_readiness_pct:.0f}%. Advisory: {top_tip}"
                        ),
                    ),
                ]
            )

        if self._is_unrest_crisis(t):
            candidates.extend(
                [
                    HeadlineCandidate(
                        "unrest",
                        f"CIVIC UNREST: {t.unrest_level} Grips Streets as Approval Slips to {t.approval_pct:.0f}%",
                        (
                            f"Unrest has climbed to {t.unrest_score_pct:.0f}% across the {pop_str}-resident "
                            f"{regime} with unemployment at {t.unemployment_pct:.1f}% and taxes at {t.average_tax_pct:.1f}%. "
                            f"Advisory: {top_tip}"
                        ),
                    ),
                    HeadlineCandidate(
                        "unrest",
                        f"Labor & Protest Watch: {t.ruling_coalition} Faces Mounting Street Pressure",
                        (
                            f"Citizens cite cost-of-living and governance tensions (unrest {t.unrest_level}, "
                            f"rent affordability {t.rent_affordability_pct:.0f}%). Advisory: {top_tip}"
                        ),
                    ),
                ]
            )

        if self._is_fiscal_crisis(t):
            if t.inflation_pct >= 8.0:
                title1 = f"INFLATION SQUEEZE: Prices Surge {t.inflation_pct:.1f}% as Credit Rating Sits at {t.credit_rating}"
            elif t.debt_to_gdp_pct >= 90.0:
                title1 = f"DEBT ALARM: Obligations Hit {t.debt_to_gdp_pct:.0f}% of GDP ({t.credit_rating} Rating)"
            else:
                title1 = f"FISCAL CRISIS: Treasury Bleeds {_fmt_money(abs(t.monthly_cash_flow))}/mo"

            candidates.extend(
                [
                    HeadlineCandidate(
                        "fiscal_crisis",
                        title1,
                        (
                            f"City balance stands at {_fmt_money(t.balance)} with monthly cash flow "
                            f"{_fmt_signed_money(t.monthly_cash_flow)}, inflation at {t.inflation_pct:.1f}%, "
                            f"and debt/GDP at {t.debt_to_gdp_pct:.0f}%. Advisory: {top_tip}"
                        ),
                    ),
                    HeadlineCandidate(
                        "fiscal_crisis",
                        f"Treasury Watch: Bond Markets Eye {t.credit_rating} Rating Amid {_fmt_signed_money(t.monthly_cash_flow)}/mo Flow",
                        (
                            f"Tax receipts ({_fmt_money(t.total_tax_revenue)}) vs outlays ({_fmt_money(t.total_expenses)}) "
                            f"leave tight fiscal headroom under {regime}. Advisory: {top_tip}"
                        ),
                    ),
                ]
            )

        if self._is_bottleneck(t):
            top_alert = t.causal_alerts[0] if t.causal_alerts else None
            if top_alert:
                candidates.append(
                    HeadlineCandidate(
                        "bottleneck",
                        f"BOTTLENECK [{top_alert.severity.upper()}]: {top_alert.title}",
                        (
                            f"Root cause: {top_alert.root_cause or 'system strain'}. "
                            f"Recommended action: {top_alert.suggested_action or top_tip}"
                        ),
                    )
                )
            has_logistics_strain = (
                t.power_rel < 85.0
                or t.water_rel < 85.0
                or t.waste_rel < 85.0
                or t.avg_congestion_pct >= 65.0
                or t.trash_piles >= 15
            )
            if has_logistics_strain or not top_alert:
                candidates.append(
                    HeadlineCandidate(
                        "bottleneck",
                        f"Logistics & Grid Strain: Power {t.power_rel:.0f}%, Water {t.water_rel:.0f}%, Traffic {t.avg_congestion_pct:.0f}%",
                        (
                            f"Utility reliability or arterial logistics congestion is dragging city throughput "
                            f"(waste {t.waste_rel:.0f}%, trash piles: {t.trash_piles}). Advisory: {top_tip}"
                        ),
                    )
                )

        if self._is_boom(t):
            candidates.extend(
                [
                    HeadlineCandidate(
                        "boom",
                        f"METROPOLIS BOOM: Surplus Hits {_fmt_signed_money(t.monthly_cash_flow)}/mo With {t.approval_pct:.0f}% Approval",
                        (
                            f"A thriving {pop_str}-strong {regime} posts {t.unemployment_pct:.1f}% unemployment, "
                            f"{t.inflation_pct:.1f}% inflation, and {_fmt_money(t.balance)} in treasury reserves. "
                            f"Advisory: {top_tip}"
                        ),
                    ),
                    HeadlineCandidate(
                        "boom",
                        f"Growth Dividend: {t.credit_rating}-Rated City Enjoys High Confidence Under {t.ruling_coalition}",
                        (
                            f"Strong QoL ({t.qol_pct:.0f}%) and calm streets ({t.unrest_level}) open room for "
                            f"strategic capital investment. Advisory: {top_tip}"
                        ),
                    ),
                ]
            )

        # Always include steady civic-watch fallbacks so deduplication has clean rotation options
        election_note = (
            "autocratic rule"
            if t.is_autocracy
            else f"{t.months_until_election} months to next election"
        )
        candidates.extend(
            [
                HeadlineCandidate(
                    "civic_watch",
                    f"Civic Pulse Report: {pop_str} Citizens, {t.approval_pct:.0f}% Approval Under {regime}",
                    (
                        f"Treasury cash flow is {_fmt_signed_money(t.monthly_cash_flow)}/mo "
                        f"(balance {_fmt_money(t.balance)}), inflation {t.inflation_pct:.1f}%, "
                        f"unemployment {t.unemployment_pct:.1f}%, {election_note}. Advisory: {top_tip}"
                    ),
                ),
                HeadlineCandidate(
                    "civic_watch",
                    f"City Hall Brief: {t.ruling_coalition} Coalition Tracks {t.credit_rating} Credit & {t.unrest_level} Streets",
                    (
                        f"Quality of life sits at {t.qol_pct:.0f}% with traffic averaging {t.avg_congestion_pct:.0f}% "
                        f"and {t.active_policies} active policies. Advisory: {top_tip}"
                    ),
                ),
            ]
        )
        return candidates


class LlmEditionGenerator:
    """Optional OpenAI-compatible / Ollama edition generator with automatic local fallback."""

    def __init__(
        self,
        local_fallback: Optional[LocalEditionGenerator] = None,
        timeout: float = DEFAULT_LLM_TIMEOUT,
    ) -> None:
        self.local_fallback = local_fallback or LocalEditionGenerator()
        self.timeout = timeout

    def generate(self, telemetry: CityTelemetry, source: str = DEFAULT_SOURCE) -> CivicEdition:
        if telemetry.warming_up:
            return self.local_fallback.generate(telemetry, source=source)

        api_url = os.environ.get("CIVIC_ADVISOR_API_URL", "").strip()
        api_key = os.environ.get("CIVIC_ADVISOR_API_KEY", "").strip()
        model = os.environ.get("CIVIC_ADVISOR_MODEL", "").strip() or DEFAULT_LLM_MODEL

        if not api_url:
            edition = self.local_fallback.generate(telemetry, source=source)
            edition.fallback_reason = "CIVIC_ADVISOR_API_URL is not set; fell back to local mode."
            return edition

        compact = telemetry.to_compact_dict()
        system_prompt = (
            "You are the editorial desk and chief policy advisor for a Citystate Metropolis city newspaper. "
            "Respond ONLY with a valid JSON object containing keys: "
            "'title' (string, max 110 chars, punchy newspaper headline), "
            "'body' (string, max 450 chars, 2-3 sentences combining news and a concrete policy recommendation), "
            "and 'advisories' (array of 2-3 concise policy strings)."
        )
        user_prompt = "Live city telemetry JSON:\n" + json.dumps(compact, separators=(",", ":"))

        req_payload = {
            "model": model,
            "temperature": 0.4,
            "messages": [
                {"role": "system", "content": system_prompt},
                {"role": "user", "content": user_prompt},
            ],
        }
        headers = {
            "Content-Type": "application/json",
            "Accept": "application/json",
        }
        if api_key:
            headers["Authorization"] = f"Bearer {api_key}"

        req = urllib.request.Request(
            api_url,
            data=json.dumps(req_payload).encode("utf-8"),
            headers=headers,
            method="POST",
        )
        try:
            with urllib.request.urlopen(req, timeout=self.timeout) as resp:
                raw = resp.read().decode("utf-8", errors="replace")
            parsed = json.loads(raw)
            content = self._extract_completion_text(parsed)
            llm_obj = self._extract_json_object(content)
            title = sanitize_text(_as_str(llm_obj.get("title")), MAX_TITLE_LEN, single_line=True)
            body = sanitize_text(_as_str(llm_obj.get("body")), MAX_BODY_LEN, single_line=False)
            advisories = [
                sanitize_text(_as_str(a), 240, single_line=True)
                for a in _as_list(llm_obj.get("advisories"))
                if _as_str(a)
            ]
            if not title or not body:
                raise ValueError("LLM response missing non-empty 'title' or 'body'.")

            local_backup = self.local_fallback.generate(telemetry, source=source)
            candidates = [HeadlineCandidate("llm", title, body)] + list(local_backup.candidates)
            return CivicEdition(
                category="llm",
                title=title,
                body=body,
                source=sanitize_text(source, MAX_SOURCE_LEN, single_line=True),
                advisories=advisories or local_backup.advisories,
                generator="llm",
                candidates=candidates,
            )
        except Exception as exc:  # noqa: BLE001 -- any network/parse error falls back cleanly
            edition = self.local_fallback.generate(telemetry, source=source)
            edition.fallback_reason = f"LLM endpoint unavailable ({exc}); fell back to local mode."
            return edition

    @staticmethod
    def _extract_completion_text(parsed: Dict[str, Any]) -> str:
        choices = parsed.get("choices")
        if isinstance(choices, list) and choices:
            first = choices[0]
            if isinstance(first, dict):
                msg = first.get("message")
                if isinstance(msg, dict) and "content" in msg:
                    return str(msg["content"])
                if "text" in first:
                    return str(first["text"])
        if "message" in parsed and isinstance(parsed["message"], dict):
            return str(parsed["message"].get("content", ""))
        if "response" in parsed:
            return str(parsed["response"])
        raise ValueError("Unrecognized LLM completion schema.")

    @staticmethod
    def _extract_json_object(text: str) -> Dict[str, Any]:
        stripped = text.strip()
        fence_match = re.search(r"```(?:json)?\s*(\{.*?\})\s*```", stripped, flags=re.DOTALL)
        if fence_match:
            stripped = fence_match.group(1)
        else:
            start = stripped.find("{")
            end = stripped.rfind("}")
            if start != -1 and end > start:
                stripped = stripped[start : end + 1]
        obj = json.loads(stripped)
        if not isinstance(obj, dict):
            raise ValueError("LLM JSON payload is not an object.")
        return obj


def render_status_dashboard(
    health: Dict[str, Any],
    telemetry: CityTelemetry,
    edition: Optional[CivicEdition] = None,
    url: str = DEFAULT_URL,
    transport: str = "mcp",
) -> str:
    """Render a crisp terminal dashboard of the live city."""
    lines: List[str] = []
    bar = "=" * 72
    sep = "-" * 72

    service = _as_str(health.get("service"), "csm-civic-pulse")
    version = _as_str(health.get("version"), "?")
    sc_link = "LINKED" if health.get("statecraftLinked") else "STANDALONE"
    cross_link = "LINKED" if health.get("crossDlcAvailable") else "STANDALONE"
    inj_state = "ENABLED" if health.get("allowHeadlineInjection", True) else "DISABLED"
    queued = _as_int(health.get("queuedHeadlines"), 0)

    lines.append(bar)
    lines.append(f"  CSM: CIVIC PULSE ADVISOR  |  {service} v{version} ({transport.upper()})")
    lines.append(f"  Endpoint: {url}  |  Statecraft: {sc_link}  |  Cross-DLC: {cross_link}  |  Headlines: {inj_state} (queued: {queued})")
    lines.append(bar)

    if telemetry.warming_up:
        lines.append("  Status: WARMING UP -- waiting for a loaded city snapshot.")
        lines.append(bar)
        return "\n".join(lines)

    date_str = f"Year {telemetry.year}, Month {telemetry.month_index}, Day {telemetry.day_of_month}"
    election_str = "Autocracy" if telemetry.is_autocracy else f"{telemetry.months_until_election} mo to election"

    lines.append(f"  Date: {date_str:<34} Population: {telemetry.population:,}")
    lines.append(
        f"  Regime: {telemetry.government_type_name:<32} Coalition:  {telemetry.ruling_coalition}"
    )
    lines.append(
        f"  Compass: Econ {telemetry.economic_axis:+.1f} / Lib {telemetry.civil_liberties_axis:+.1f}   "
        f"Approval: {telemetry.approval_pct:.1f}%  ({election_str})"
    )
    lines.append(sep)
    lines.append(
        f"  Treasury: {_fmt_money(telemetry.balance):<12}  Cash Flow: {_fmt_signed_money(telemetry.monthly_cash_flow):<12}/mo  "
        f"Credit: {telemetry.credit_rating}"
    )
    lines.append(
        f"  Debt/GDP: {telemetry.debt_to_gdp_pct:5.1f}%        Inflation: {telemetry.inflation_pct:5.2f}%          "
        f"Unemp:  {telemetry.unemployment_pct:5.2f}%"
    )
    lines.append(
        f"  Unrest:   {telemetry.unrest_level:<12} ({telemetry.unrest_score_pct:4.1f}%)    "
        f"QoL: {telemetry.qol_pct:5.1f}%  Security: {telemetry.security_pct:5.1f}%"
    )
    if telemetry.cross_dlc_linked:
        era_label = f"Era {telemetry.cross_dlc_era}" if telemetry.cross_dlc_era else "Era ?"
        shortage = telemetry.cross_dlc_shortage or "None"
        throttle = "THROTTLED" if telemetry.cross_dlc_growth_throttled else "normal"
        lines.append(
            f"  Cross-DLC: {era_label:<10} Shortage: {shortage:<10} "
            f"Growth: {throttle} ({telemetry.cross_dlc_maturity_pressure_bp:+d} bp)"
        )
    if (telemetry.civis_warfare_conflict_severity_bp > 0
            or telemetry.civis_warfare_supply_demand_units > 0):
        lines.append(
            f"  Civis Warfare: {telemetry.civis_warfare_diplomacy_state:<10} "
            f"Severity: {telemetry.civis_warfare_conflict_severity_bp} bp  "
            f"Supply Draw: {telemetry.civis_warfare_supply_demand_units} units  "
            f"Mobilized: {telemetry.civis_warfare_mobilized_ratio_bp / 100.0:.0f}%"
        )
    lines.append(
        f"  Grid:     Power {telemetry.power_rel:4.1f}% | Water {telemetry.water_rel:4.1f}% | "
        f"Waste {telemetry.waste_rel:4.1f}% | Traffic {telemetry.avg_congestion_pct:4.1f}% avg"
    )

    if telemetry.at_war or telemetry.polity_name:
        enemies = ", ".join(telemetry.war_enemies) if telemetry.war_enemies else "None"
        status_label = f"AT WAR ({telemetry.war_count})" if telemetry.at_war else "PEACE"
        lines.append(sep)
        lines.append(
            f"  Polity:   {telemetry.polity_name or 'Metropolis':<20} Status: {status_label:<14} "
            f"Exhaustion: {telemetry.war_exhaustion_pct:.1f}%"
        )
        if telemetry.at_war:
            lines.append(f"  Enemies:  {enemies}  |  Mobilization: {telemetry.mobilization_level}")

    lines.append(sep)
    lines.append(f"  CAUSAL DIAGNOSTICS ({len(telemetry.causal_alerts)} active)")
    if not telemetry.causal_alerts:
        lines.append("    (No active causal bottlenecks detected)")
    else:
        for alert in telemetry.causal_alerts[:4]:
            lines.append(f"    [{alert.severity.upper():8}] {alert.title}")
            if alert.root_cause:
                lines.append(f"              Cause:  {alert.root_cause}")
            if alert.suggested_action:
                lines.append(f"              Action: {alert.suggested_action}")

    if edition:
        lines.append(sep)
        lines.append(f"  NEXT EDITION PREVIEW ({edition.category.upper()} / {edition.generator})")
        lines.append(f"    Headline: {edition.title}")
        for wrapped in textwrap.wrap(edition.body, width=66):
            lines.append(f"              {wrapped}")
        if edition.advisories:
            lines.append("  POLICY ADVISORIES:")
            for tip in edition.advisories:
                lines.append(f"    - {tip}")

    lines.append(bar)
    return "\n".join(lines)


def run_advisor_pass(
    client: CivicPulseClient,
    dedup: HeadlineDeduplicator,
    mode: str = "local",
    dry_run: bool = False,
    source: str = DEFAULT_SOURCE,
    llm_timeout: float = DEFAULT_LLM_TIMEOUT,
) -> Dict[str, Any]:
    """Execute one poll -> analyze -> deduplicate -> (inject | dry-run) cycle."""
    telemetry = client.fetch_telemetry()
    if telemetry.warming_up:
        return {
            "status": "warming_up",
            "injected": False,
            "skipped_duplicate": False,
        }

    local_gen = LocalEditionGenerator()
    if mode == "llm":
        edition = LlmEditionGenerator(local_fallback=local_gen, timeout=llm_timeout).generate(
            telemetry, source=source
        )
    else:
        edition = local_gen.generate(telemetry, source=source)

    candidates = edition.candidates or [HeadlineCandidate(edition.category, edition.title, edition.body)]
    fresh = dedup.select_fresh(candidates)
    if fresh is None:
        return {
            "status": "duplicate_skipped",
            "category": edition.category,
            "generator": edition.generator,
            "fallback_reason": edition.fallback_reason,
            "title": edition.title,
            "injected": False,
            "skipped_duplicate": True,
        }

    selected_title = fresh.title
    selected_body = fresh.body

    result: Dict[str, Any] = {
        "status": "dry_run" if dry_run else "injected",
        "category": fresh.category,
        "generator": edition.generator,
        "fallback_reason": edition.fallback_reason,
        "title": selected_title,
        "body": selected_body,
        "source": edition.source,
        "advisories": edition.advisories,
        "injected": False,
        "skipped_duplicate": False,
    }

    if dry_run:
        dedup.record(selected_title)
        return result

    dispatch = client.inject_headline(selected_title, selected_body, source=edition.source)
    result["dispatch"] = dispatch
    if dispatch.get("accepted"):
        dedup.record(selected_title)
        result["injected"] = True
        result["status"] = "injected"
    else:
        result["status"] = "rejected"
    return result


def build_arg_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="civic_advisor.py",
        description="CSM: Civic Pulse Advisor -- Loopback HTTP/MCP city newspaper & policy advisor.",
    )
    parser.add_argument(
        "--url",
        default=DEFAULT_URL,
        help=f"Base URL of Csm.CivicPulse.Mod bridge (default: {DEFAULT_URL})",
    )
    parser.add_argument(
        "--transport",
        choices=("mcp", "rest"),
        default="mcp",
        help="Bridge transport protocol: JSON-RPC 2.0 'mcp' (default) or 'rest'",
    )
    parser.add_argument(
        "--mode",
        choices=("local", "llm"),
        default="local",
        help="Edition generator: offline 'local' (default) or env-configured 'llm' with local fallback",
    )
    parser.add_argument(
        "--status",
        action="store_true",
        help="Print a live terminal dashboard of the city and exit",
    )
    parser.add_argument(
        "--once",
        action="store_true",
        help="Run a single telemetry analysis and headline dispatch pass and exit",
    )
    parser.add_argument(
        "--watch",
        type=float,
        metavar="SECONDS",
        help="Run as a polling daemon every SECONDS seconds",
    )
    parser.add_argument(
        "--dry-run",
        action="store_true",
        help="Generate and print headlines without injecting them into the game",
    )
    parser.add_argument(
        "--source",
        default=DEFAULT_SOURCE,
        help=f"Headline source tag (max {MAX_SOURCE_LEN} chars, default: '{DEFAULT_SOURCE}')",
    )
    parser.add_argument(
        "--timeout",
        type=float,
        default=DEFAULT_TIMEOUT,
        help=f"HTTP timeout in seconds for CivicPulse bridge (default: {DEFAULT_TIMEOUT})",
    )
    parser.add_argument(
        "--dedup-window",
        type=int,
        default=DEFAULT_DEDUP_WINDOW,
        help=f"Sliding-window deduplication cache size (default: {DEFAULT_DEDUP_WINDOW})",
    )
    parser.add_argument(
        "--json",
        action="store_true",
        dest="as_json",
        help="Emit machine-readable JSON output for --once / --watch",
    )
    return parser


def _print_pass_result(res: Dict[str, Any], as_json: bool = False) -> None:
    if as_json:
        print(json.dumps(res, indent=2))
        return
    if res.get("fallback_reason"):
        print(f"[fallback] {res['fallback_reason']}", file=sys.stderr)
    status = res.get("status", "unknown")
    if status == "warming_up":
        print("[warming_up] CivicPulse snapshot is warming up; nothing injected.")
        return
    if status == "duplicate_skipped":
        print(f"[dedup] Skipped duplicate headline: {res.get('title', '')}")
        return
    tag = "DRY-RUN" if status == "dry_run" else ("INJECTED" if res.get("injected") else "REJECTED")
    print(f"[{tag}] ({res.get('category')}/{res.get('generator')}) {res.get('title')}")
    print(f"  {res.get('body')}")
    if status == "rejected":
        print(f"  dispatch error: {res.get('dispatch')}", file=sys.stderr)


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = build_arg_parser()
    args = parser.parse_args(argv)

    if not args.status and not args.once and args.watch is None:
        args.status = True

    if args.watch is not None and args.watch <= 0:
        parser.error("--watch SECONDS must be greater than 0.")

    client = CivicPulseClient(
        base_url=args.url,
        transport=args.transport,
        timeout=args.timeout,
    )
    dedup = HeadlineDeduplicator(window_size=args.dedup_window)

    try:
        if args.status:
            health = client.health()
            telemetry = client.fetch_telemetry()
            local_edition = LocalEditionGenerator().generate(telemetry, source=args.source)
            print(
                render_status_dashboard(
                    health=health,
                    telemetry=telemetry,
                    edition=local_edition,
                    url=args.url,
                    transport=args.transport,
                )
            )
            return 0

        if args.once:
            res = run_advisor_pass(
                client=client,
                dedup=dedup,
                mode=args.mode,
                dry_run=args.dry_run,
                source=args.source,
            )
            _print_pass_result(res, as_json=args.as_json)
            return 0 if res.get("status") != "rejected" else 1

        if args.watch is not None:
            print(
                f"Watching CivicPulse at {args.url} every {args.watch:.1f}s "
                f"(transport={args.transport}, mode={args.mode}, dry_run={args.dry_run}). Press Ctrl+C to stop."
            )
            while True:
                try:
                    res = run_advisor_pass(
                        client=client,
                        dedup=dedup,
                        mode=args.mode,
                        dry_run=args.dry_run,
                        source=args.source,
                    )
                    _print_pass_result(res, as_json=args.as_json)
                except CivicPulseError as exc:
                    print(f"[warn] {exc}", file=sys.stderr)
                time.sleep(args.watch)
    except KeyboardInterrupt:
        print("\nStopped Civic Advisor.")
        return 0
    except CivicPulseError as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 1

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
