"""Comprehensive unit & integration tests for tools/civic-advisor/civic_advisor.py.

Uses only Python 3 stdlib (unittest + http.server) so it runs cleanly under both
`python -m unittest discover -s tools/civic-advisor/tests -v` and `pytest`.
"""

from __future__ import annotations

import contextlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import io
import json
import os
from pathlib import Path
import socket
import sys
import threading
from typing import Any, Dict, List, Optional
import unittest

ADVISOR_DIR = Path(__file__).resolve().parent.parent
if str(ADVISOR_DIR) not in sys.path:
    sys.path.insert(0, str(ADVISOR_DIR))

import civic_advisor as ca  # noqa: E402


def make_snapshot(
    *,
    population: int = 125_000,
    balance: float = 1_200_000.0,
    monthly_cash_flow: float = 65_000.0,
    debt_total: float = 150_000.0,
    debt_to_gdp_bp: int = 2400,
    inflation_pct: float = 2.1,
    unemployment_bp: int = 380,
    approval_bp: int = 7200,
    credit_rating: str = "AA",
    unrest_level: str = "Calm",
    unrest_score_bp: int = 900,
    gov_type: str = "SocialDemocracy",
    gov_name: str = "Social Democracy",
    ruling_coalition: str = "CenterLeft",
    months_until_election: int = 18,
    power_rel: float = 99.5,
    water_rel: float = 99.0,
    waste_rel: float = 98.5,
    avg_congestion_pct: float = 24.0,
    trash_piles: int = 0,
    warfare: Optional[Dict[str, Any]] = None,
    causal_alerts: Optional[List[Dict[str, Any]]] = None,
) -> Dict[str, Any]:
    snap: Dict[str, Any] = {
        "core": {
            "schemaVersion": 1,
            "monthIndex": 24,
            "year": 2030,
            "macro": {
                "population": population,
                "lowClassCount": int(population * 0.3),
                "middleClassCount": int(population * 0.5),
                "upperClassCount": int(population * 0.2),
                "unemploymentBp": unemployment_bp,
                "averageTaxBp": 1150,
                "debtToGdpBp": debt_to_gdp_bp,
                "reservesMinor": 50_000_000,
                "gdpMinor": 400_000_000,
                "averageQoLBp": 7600,
                "educationBp": 7400,
                "securityBp": 7800,
                "rentAffordabilityBp": 6900,
            },
            "statecraft": {
                "governmentType": gov_type,
                "governmentTypeName": gov_name,
                "economicAxisBp": -1200,
                "civilLibertiesAxisBp": 2400,
                "rulingCoalition": ruling_coalition,
                "monthsUntilElection": months_until_election,
                "isAutocracy": False,
                "policyRateBp": 325,
                "annualizedInflationBp": int(inflation_pct * 100),
                "creditRating": credit_rating,
                "giniBp": 3300,
                "unrestLevel": unrest_level,
                "unrestScoreBp": unrest_score_bp,
                "activeNonNeutralPolicies": 5,
                "approval": {
                    "baseBp": 5000,
                    "totalBp": approval_bp,
                },
            },
            "causalAlerts": causal_alerts or [],
        },
        "live": {
            "dayOfMonth": 14,
            "activeBuiltLots": 3800,
            "balance": balance,
            "monthlyCashFlow": monthly_cash_flow,
            "totalTaxRevenue": 340_000.0,
            "totalExpenses": 340_000.0 - monthly_cash_flow,
            "debtTotal": debt_total,
            "reservesTotal": 600_000.0,
            "inflationRatePct": inflation_pct,
            "activeWorkforce": 68_000,
            "unemployedWorkforce": int(68_000 * unemployment_bp / 10_000),
            "utilities": {
                "powerCap": 1400.0,
                "powerUse": 1000.0,
                "powerRel": power_rel,
                "waterCap": 1200.0,
                "waterUse": 850.0,
                "waterRel": water_rel,
                "wasteCap": 900.0,
                "wasteUse": 600.0,
                "wasteRel": waste_rel,
                "trashPiles": trash_piles,
                "landfillFill": 0.2,
            },
            "traffic": {
                "avgCongestionPct": avg_congestion_pct,
                "peakCongestionPct": min(100.0, avg_congestion_pct + 28.0),
                "activeAgents": 14_200,
                "visibleAgents": 2_100,
                "hoursLost": 95.0,
            },
        },
    }
    if warfare is not None:
        snap["warfare"] = warfare
    return snap


def make_statecraft_summary(snapshot: Dict[str, Any]) -> Dict[str, Any]:
    sc = snapshot.get("core", {}).get("statecraft", {})
    return {
        "linked": True,
        "governmentType": sc.get("governmentType", "Unknown"),
        "governmentTypeName": sc.get("governmentTypeName", "Unknown"),
        "economicAxisBp": sc.get("economicAxisBp", 0),
        "civilLibertiesAxisBp": sc.get("civilLibertiesAxisBp", 0),
        "approvalBp": sc.get("approval", {}).get("totalBp", 5000),
        "rulingCoalition": sc.get("rulingCoalition", "Unknown"),
        "monthsUntilElection": sc.get("monthsUntilElection", 12),
        "isAutocracy": sc.get("isAutocracy", False),
        "creditRating": sc.get("creditRating", "AA"),
        "annualizedInflationBp": sc.get("annualizedInflationBp", 200),
        "giniBp": sc.get("giniBp", 3300),
        "unrestLevel": sc.get("unrestLevel", "Calm"),
        "unrestScoreBp": sc.get("unrestScoreBp", 900),
        "activePolicies": sc.get("activeNonNeutralPolicies", 5),
        "districtCount": 6,
    }


def make_cross_dlc(
    *,
    civis_warfare: Optional[Dict[str, Any]] = None,
    era: int = 3,
    severity: str = "Severe",
    unrest_delta_bp: int = 640,
    approval_delta_bp: int = -320,
    approval_bp: int = 7200,
    unrest_score_bp: int = 1800,
    maturity_pressure_bp: int = -160,
    growth_throttled: bool = False,
) -> Dict[str, Any]:
    return {
        "logistics": {
            "era": era,
            "severity": severity,
            "unrestDeltaBp": unrest_delta_bp,
            "approvalDeltaBp": approval_delta_bp,
            "headline": f"Supply Bottleneck (Era {era}): 12 stalled builds",
            "recommendation": "Restore bottlenecked material chains.",
        },
        "governance": {
            "approvalBp": approval_bp,
            "unrestScoreBp": unrest_score_bp,
            "activeEra": era,
            "maturityPressureBp": maturity_pressure_bp,
            "growthThrottled": growth_throttled,
        },
        "civisWarfare": civis_warfare or {
            "diplomacyState": "Peace",
            "conflictSeverityBp": 0,
            "supplyDemandUnits": 0,
            "mobilizedRatioBp": 0,
        },
    }


class MockCivicPulseState:
    def __init__(self) -> None:
        self.snapshot: Dict[str, Any] = make_snapshot()
        self.causal: Dict[str, Any] = {"count": 0, "alerts": []}
        self.statecraft: Dict[str, Any] = make_statecraft_summary(self.snapshot)
        self.cross_dlc: Dict[str, Any] = make_cross_dlc()
        self.allow_headline_injection: bool = True
        self.injected_headlines: List[Dict[str, Any]] = []
        self.request_log: List[str] = []

    def set_scenario(
        self,
        snapshot: Dict[str, Any],
        alerts: Optional[List[Dict[str, Any]]] = None,
        cross_dlc: Optional[Dict[str, Any]] = None,
    ) -> None:
        self.snapshot = snapshot
        alert_list = alerts if alerts is not None else snapshot.get("core", {}).get("causalAlerts", [])
        self.causal = {"count": len(alert_list), "alerts": alert_list}
        self.statecraft = make_statecraft_summary(snapshot)
        self.cross_dlc = cross_dlc if cross_dlc is not None else make_cross_dlc()


class MockCivicPulseServer:
    """Ephemeral-port mock HTTP + JSON-RPC 2.0 MCP server matching CivicPulseTcpServer.cs."""

    def __init__(self) -> None:
        self.state = MockCivicPulseState()
        state_ref = self.state

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, format: str, *args: Any) -> None:  # noqa: A002
                pass

            def _send_json(self, code: int, obj: Dict[str, Any]) -> None:
                raw = json.dumps(obj).encode("utf-8")
                self.send_response(code)
                self.send_header("Content-Type", "application/json; charset=utf-8")
                self.send_header("Content-Length", str(len(raw)))
                self.end_headers()
                self.wfile.write(raw)

            def do_GET(self) -> None:  # noqa: N802
                state_ref.request_log.append(f"GET {self.path}")
                if self.path == "/health":
                    self._send_json(
                        200,
                        {
                            "ok": True,
                            "service": "csm-civic-pulse",
                            "version": "0.1.0",
                            "bind": "127.0.0.1",
                            "port": self.server.server_port,
                            "requests": len(state_ref.request_log),
                            "queuedHeadlines": len(state_ref.injected_headlines),
                            "statecraftLinked": bool(state_ref.statecraft.get("linked", False)),
                            "crossDlcAvailable": bool(state_ref.cross_dlc.get("logistics") or state_ref.cross_dlc.get("governance")),
                            "allowHeadlineInjection": state_ref.allow_headline_injection,
                        },
                    )
                    return
                if self.path == "/api/v1/snapshot":
                    self._send_json(200, state_ref.snapshot)
                    return
                if self.path == "/api/v1/causal":
                    self._send_json(200, state_ref.causal)
                    return
                if self.path == "/api/v1/cross-dlc":
                    self._send_json(200, state_ref.cross_dlc)
                    return
                self._send_json(404, {"ok": False, "error": f"Unknown route: GET {self.path}"})

            def do_POST(self) -> None:  # noqa: N802
                state_ref.request_log.append(f"POST {self.path}")
                length = int(self.headers.get("Content-Length", "0"))
                raw = self.rfile.read(length).decode("utf-8") if length > 0 else "{}"
                try:
                    body = json.loads(raw)
                except json.JSONDecodeError:
                    self._send_json(400, {"accepted": False, "error": "Invalid JSON"})
                    return

                if self.path == "/api/v1/news/headline":
                    if not state_ref.allow_headline_injection:
                        self._send_json(403, {"accepted": False, "error": "Disabled"})
                        return
                    title = str(body.get("title", "")).strip()
                    text_body = str(body.get("body", "")).strip()
                    source = str(body.get("source", "rest")).strip()
                    if not title or not text_body:
                        self._send_json(400, {"accepted": False, "error": "Missing title/body"})
                        return
                    state_ref.injected_headlines.append(
                        {"transport": "rest", "title": title, "body": text_body, "source": source}
                    )
                    self._send_json(202, {"accepted": True, "queuedCount": len(state_ref.injected_headlines)})
                    return

                if self.path == "/mcp":
                    rpc_id = body.get("id")
                    method = body.get("method")
                    if method == "tools/list":
                        self._send_json(
                            200,
                            {
                                "jsonrpc": "2.0",
                                "id": rpc_id,
                                "result": {
                                    "tools": [
                                        {"name": "get_city_snapshot", "description": "Snapshot"},
                                        {"name": "get_causal_diagnostics", "description": "Causal"},
                                        {"name": "get_statecraft_summary", "description": "Statecraft"},
                                        {"name": "get_cross_dlc_status", "description": "Cross-DLC"},
                                        {"name": "inject_city_headline", "description": "Inject"},
                                    ]
                                },
                            },
                        )
                        return

                    if method == "tools/call":
                        params = body.get("params", {})
                        tool_name = params.get("name")
                        args = params.get("arguments", {})

                        def wrap_tool(payload: Dict[str, Any], is_error: bool = False) -> Dict[str, Any]:
                            return {
                                "jsonrpc": "2.0",
                                "id": rpc_id,
                                "result": {
                                    "content": [{"type": "text", "text": json.dumps(payload)}],
                                    "isError": is_error,
                                },
                            }

                        if tool_name == "get_city_snapshot":
                            self._send_json(200, wrap_tool(state_ref.snapshot))
                            return
                        if tool_name == "get_causal_diagnostics":
                            self._send_json(200, wrap_tool(state_ref.causal))
                            return
                        if tool_name == "get_statecraft_summary":
                            self._send_json(200, wrap_tool(state_ref.statecraft))
                            return
                        if tool_name == "get_cross_dlc_status":
                            self._send_json(200, wrap_tool(state_ref.cross_dlc))
                            return
                        if tool_name == "inject_city_headline":
                            if not state_ref.allow_headline_injection:
                                self._send_json(200, wrap_tool({"accepted": False, "error": "Disabled"}, True))
                                return
                            title = str(args.get("title", "")).strip()
                            text_body = str(args.get("body", "")).strip()
                            source = str(args.get("source", "mcp")).strip()
                            if not title or not text_body:
                                self._send_json(200, wrap_tool({"accepted": False, "error": "Empty"}, True))
                                return
                            state_ref.injected_headlines.append(
                                {"transport": "mcp", "title": title, "body": text_body, "source": source}
                            )
                            self._send_json(
                                200,
                                wrap_tool({"accepted": True, "queuedCount": len(state_ref.injected_headlines)}),
                            )
                            return

                        self._send_json(
                            200,
                            {
                                "jsonrpc": "2.0",
                                "id": rpc_id,
                                "error": {"code": -32602, "message": f"Unknown tool: {tool_name}"},
                            },
                        )
                        return

                    self._send_json(
                        200,
                        {
                            "jsonrpc": "2.0",
                            "id": rpc_id,
                            "error": {"code": -32601, "message": f"Unknown method: {method}"},
                        },
                    )
                    return

                self._send_json(404, {"ok": False, "error": f"Unknown route: POST {self.path}"})

        self._httpd = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.port = self._httpd.server_port
        self.url = f"http://127.0.0.1:{self.port}"
        self._thread = threading.Thread(target=self._httpd.serve_forever, daemon=True)

    def start(self) -> None:
        self._thread.start()

    def stop(self) -> None:
        self._httpd.shutdown()
        self._httpd.server_close()
        self._thread.join(timeout=2.0)


class MockLlmServer:
    """Ephemeral-port mock OpenAI-compatible chat completions server."""

    def __init__(self, response_title: str, response_body: str) -> None:
        self.received_headers: Dict[str, str] = {}
        self.received_payload: Dict[str, Any] = {}
        parent = self

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, format: str, *args: Any) -> None:  # noqa: A002
                pass

            def do_POST(self) -> None:  # noqa: N802
                length = int(self.headers.get("Content-Length", "0"))
                raw = self.rfile.read(length).decode("utf-8") if length > 0 else "{}"
                parent.received_headers = {k.lower(): v for k, v in self.headers.items()}
                parent.received_payload = json.loads(raw)
                content = json.dumps(
                    {
                        "title": response_title,
                        "body": response_body,
                        "advisories": ["Invest surplus into regional rail.", "Maintain reserve buffer."],
                    }
                )
                out = json.dumps(
                    {
                        "id": "chatcmpl-test",
                        "choices": [{"index": 0, "message": {"role": "assistant", "content": content}}],
                    }
                ).encode("utf-8")
                self.send_response(200)
                self.send_header("Content-Type", "application/json")
                self.send_header("Content-Length", str(len(out)))
                self.end_headers()
                self.wfile.write(out)

        self._httpd = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.url = f"http://127.0.0.1:{self._httpd.server_port}/v1/chat/completions"
        self._thread = threading.Thread(target=self._httpd.serve_forever, daemon=True)

    def start(self) -> None:
        self._thread.start()

    def stop(self) -> None:
        self._httpd.shutdown()
        self._httpd.server_close()
        self._thread.join(timeout=2.0)


def _unused_loopback_port() -> int:
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
        sock.bind(("127.0.0.1", 0))
        return int(sock.getsockname()[1])


class TestCivicAdvisor(unittest.TestCase):
    def setUp(self) -> None:
        self.server = MockCivicPulseServer()
        self.server.start()

    def tearDown(self) -> None:
        self.server.stop()

    def test_health_and_status_dashboard_formatting(self) -> None:
        client = ca.CivicPulseClient(self.server.url, transport="mcp")
        health = client.health()
        self.assertTrue(health["ok"])
        self.assertEqual(health["service"], "csm-civic-pulse")
        self.assertTrue(health["statecraftLinked"])

        buf = io.StringIO()
        with contextlib.redirect_stdout(buf):
            rc = ca.main(["--url", self.server.url, "--status"])
        self.assertEqual(rc, 0)
        output = buf.getvalue()
        self.assertIn("CSM: CIVIC PULSE ADVISOR", output)
        self.assertIn("Social Democracy", output)
        self.assertIn("125,000", output)
        self.assertIn("NEXT EDITION PREVIEW", output)
        self.assertEqual(len(self.server.state.injected_headlines), 0)

    def test_mcp_tools_list_and_calls(self) -> None:
        client = ca.CivicPulseClient(self.server.url, transport="mcp")
        tools = client.list_mcp_tools()
        names = {t["name"] for t in tools}
        self.assertEqual(
            names,
            {
                "get_city_snapshot",
                "get_causal_diagnostics",
                "get_statecraft_summary",
                "get_cross_dlc_status",
                "inject_city_headline",
            },
        )

        telemetry = client.fetch_telemetry()
        self.assertFalse(telemetry.warming_up)
        self.assertEqual(telemetry.population, 125_000)
        self.assertEqual(telemetry.credit_rating, "AA")
        self.assertAlmostEqual(telemetry.approval_pct, 72.0, places=1)
        self.assertTrue(telemetry.statecraft_linked)

    def test_rest_transport_fetch_and_inject(self) -> None:
        alerts = [
            {
                "id": "power_grid_stress",
                "title": "Power Grid Nearing Capacity",
                "severity": "Warning",
                "rootCause": "Peak industrial draw exceeds substation headroom",
                "chainSteps": ["Industrial boom", "Grid load >95%"],
                "suggestedAction": "Build a solar or combined-cycle plant.",
                "impactScoreBp": 6400,
            }
        ]
        self.server.state.set_scenario(make_snapshot(power_rel=81.0, causal_alerts=alerts), alerts=alerts)

        client = ca.CivicPulseClient(self.server.url, transport="rest")
        telemetry = client.fetch_telemetry()
        self.assertEqual(telemetry.population, 125_000)
        self.assertEqual(len(telemetry.causal_alerts), 1)
        self.assertEqual(telemetry.causal_alerts[0].id, "power_grid_stress")

        resp = client.inject_headline("REST Test Headline", "REST body payload.", source="rest-test")
        self.assertTrue(resp["accepted"])
        self.assertEqual(len(self.server.state.injected_headlines), 1)
        self.assertEqual(self.server.state.injected_headlines[0]["transport"], "rest")
        self.assertEqual(self.server.state.injected_headlines[0]["title"], "REST Test Headline")

    def test_local_edition_fiscal_crisis(self) -> None:
        snap = make_snapshot(
            balance=-180_000.0,
            monthly_cash_flow=-48_000.0,
            debt_to_gdp_bp=11500,
            inflation_pct=11.4,
            credit_rating="CCC",
            approval_bp=3800,
        )
        telemetry = ca.normalize_telemetry(snap)
        edition = ca.LocalEditionGenerator().generate(telemetry)
        self.assertEqual(edition.category, "fiscal_crisis")
        self.assertTrue(
            any(k in edition.title.upper() for k in ("INFLATION", "DEBT", "FISCAL")),
            msg=f"Unexpected fiscal crisis title: {edition.title}",
        )
        self.assertLessEqual(len(edition.title), ca.MAX_TITLE_LEN)
        self.assertTrue(edition.advisories)

    def test_local_edition_unrest_and_strike(self) -> None:
        snap = make_snapshot(
            unrest_level="Strike",
            unrest_score_bp=7400,
            approval_bp=3100,
            unemployment_bp=1120,
        )
        telemetry = ca.normalize_telemetry(snap)
        edition = ca.LocalEditionGenerator().generate(telemetry)
        self.assertEqual(edition.category, "unrest")
        self.assertIn("UNREST", edition.title.upper())
        self.assertIn("Strike", edition.title)
        self.assertTrue(any("unrest" in tip.lower() for tip in edition.advisories))

    def test_local_edition_boom_and_surplus(self) -> None:
        snap = make_snapshot(
            balance=2_500_000.0,
            monthly_cash_flow=145_000.0,
            inflation_pct=1.8,
            unemployment_bp=290,
            approval_bp=8100,
            unrest_level="Calm",
            unrest_score_bp=500,
        )
        telemetry = ca.normalize_telemetry(snap)
        edition = ca.LocalEditionGenerator().generate(telemetry)
        self.assertEqual(edition.category, "boom")
        self.assertIn("BOOM", edition.title.upper())
        self.assertIn("81%", edition.title)

    def test_local_edition_wartime_state(self) -> None:
        snap = make_snapshot(
            warfare={
                "polityName": "Republic of Aurelia",
                "atWar": True,
                "activeWars": 2,
                "enemies": ["Iron Dominion", "Valkyr Pact"],
                "warExhaustionPct": 58.0,
                "militaryReadinessPct": 74.0,
                "mobilizationLevel": "Partial Mobilization",
            }
        )
        telemetry = ca.normalize_telemetry(snap)
        self.assertTrue(telemetry.at_war)
        self.assertEqual(telemetry.war_count, 2)
        edition = ca.LocalEditionGenerator().generate(telemetry)
        self.assertEqual(edition.category, "wartime")
        self.assertIn("WARTIME", edition.title.upper())
        self.assertIn("Republic of Aurelia", edition.title)
        self.assertTrue(any("war exhaustion" in tip.lower() for tip in edition.advisories))

    def test_deduplication_cache_prevents_repeated_identical_headlines(self) -> None:
        dedup = ca.HeadlineDeduplicator(window_size=4)
        self.assertFalse(dedup.is_duplicate("METROPOLIS BOOM: Surplus Hits +$145K/mo!"))
        dedup.record("METROPOLIS BOOM: Surplus Hits +$145K/mo!")
        # Case/punctuation insensitive duplicate detection
        self.assertTrue(dedup.is_duplicate("metropolis boom surplus hits 145kmo"))

        # Integration test across repeated passes on unchanged city state
        client = ca.CivicPulseClient(self.server.url, transport="mcp")
        live_dedup = ca.HeadlineDeduplicator(window_size=16)

        injected_titles: List[str] = []
        skipped_seen = False
        for _ in range(10):
            res = ca.run_advisor_pass(client, live_dedup, mode="local", dry_run=False)
            if res["injected"]:
                self.assertNotIn(res["title"], injected_titles)
                injected_titles.append(res["title"])
            elif res["skipped_duplicate"]:
                skipped_seen = True
                break

        self.assertGreaterEqual(len(injected_titles), 2)
        self.assertTrue(skipped_seen, "Expected deduplication to stop injecting once all variants were used.")
        self.assertEqual(len(self.server.state.injected_headlines), len(injected_titles))

    def test_live_mcp_injection_and_dry_run_non_mutation(self) -> None:
        # 1. --dry-run must NOT mutate the server's headline queue
        buf = io.StringIO()
        with contextlib.redirect_stdout(buf):
            rc = ca.main(["--url", self.server.url, "--once", "--dry-run"])
        self.assertEqual(rc, 0)
        self.assertIn("[DRY-RUN]", buf.getvalue())
        self.assertEqual(len(self.server.state.injected_headlines), 0)

        # 2. Live --once via MCP MUST inject into the server's headline queue
        buf2 = io.StringIO()
        with contextlib.redirect_stdout(buf2):
            rc2 = ca.main(["--url", self.server.url, "--once", "--transport", "mcp"])
        self.assertEqual(rc2, 0)
        self.assertIn("[INJECTED]", buf2.getvalue())
        self.assertEqual(len(self.server.state.injected_headlines), 1)
        injected = self.server.state.injected_headlines[0]
        self.assertEqual(injected["transport"], "mcp")
        self.assertTrue(injected["title"])
        self.assertTrue(injected["body"])

    def test_llm_mode_graceful_fallback_when_unreachable(self) -> None:
        dead_port = _unused_loopback_port()
        old_env = {
            k: os.environ.get(k)
            for k in ("CIVIC_ADVISOR_API_URL", "CIVIC_ADVISOR_API_KEY", "CIVIC_ADVISOR_MODEL")
        }
        try:
            os.environ["CIVIC_ADVISOR_API_URL"] = f"http://127.0.0.1:{dead_port}/v1/chat/completions"
            os.environ["CIVIC_ADVISOR_MODEL"] = "test-model"
            os.environ.pop("CIVIC_ADVISOR_API_KEY", None)

            client = ca.CivicPulseClient(self.server.url, transport="mcp")
            dedup = ca.HeadlineDeduplicator()
            res = ca.run_advisor_pass(
                client,
                dedup,
                mode="llm",
                dry_run=False,
                llm_timeout=1.5,
            )
            self.assertEqual(res["generator"], "local")
            self.assertIsNotNone(res["fallback_reason"])
            self.assertTrue(res["injected"])
            self.assertEqual(len(self.server.state.injected_headlines), 1)
        finally:
            for k, v in old_env.items():
                if v is None:
                    os.environ.pop(k, None)
                else:
                    os.environ[k] = v

    def test_llm_mode_success_with_mock_openai_compatible_endpoint(self) -> None:
        llm = MockLlmServer(
            response_title="AI Desk: Metropolis Surplus Sparks Transit Expansion",
            response_body="Strong treasury reserves and 72% approval give City Hall room to fund rapid rail.",
        )
        llm.start()
        old_env = {
            k: os.environ.get(k)
            for k in ("CIVIC_ADVISOR_API_URL", "CIVIC_ADVISOR_API_KEY", "CIVIC_ADVISOR_MODEL")
        }
        try:
            os.environ["CIVIC_ADVISOR_API_URL"] = llm.url
            os.environ["CIVIC_ADVISOR_MODEL"] = "local-ollama-test"
            os.environ["CIVIC_ADVISOR_API_KEY"] = "test-ephemeral-token"

            client = ca.CivicPulseClient(self.server.url, transport="mcp")
            dedup = ca.HeadlineDeduplicator()
            res = ca.run_advisor_pass(client, dedup, mode="llm", dry_run=False, llm_timeout=3.0)
            self.assertEqual(res["generator"], "llm")
            self.assertIsNone(res["fallback_reason"])
            self.assertTrue(res["injected"])
            self.assertEqual(res["title"], "AI Desk: Metropolis Surplus Sparks Transit Expansion")
            self.assertEqual(llm.received_payload.get("model"), "local-ollama-test")
            self.assertEqual(llm.received_headers.get("authorization"), "Bearer test-ephemeral-token")
            self.assertEqual(len(self.server.state.injected_headlines), 1)
        finally:
            llm.stop()
            for k, v in old_env.items():
                if v is None:
                    os.environ.pop(k, None)
                else:
                    os.environ[k] = v


    def test_local_edition_logistics_and_infrastructure_bottleneck(self) -> None:
        # 1. Pure logistics/utility strain (high congestion, grid droop, trash backlog) without causal alerts
        snap_grid = make_snapshot(
            power_rel=74.0,
            water_rel=82.0,
            waste_rel=78.0,
            avg_congestion_pct=73.0,
            trash_piles=28,
        )
        telemetry_grid = ca.normalize_telemetry(snap_grid)
        edition_grid = ca.LocalEditionGenerator().generate(telemetry_grid)
        self.assertEqual(edition_grid.category, "bottleneck")
        self.assertIn("Logistics", edition_grid.title)
        self.assertTrue(any("power" in tip.lower() for tip in edition_grid.advisories))
        self.assertTrue(any("congestion" in tip.lower() or "sanitation" in tip.lower() for tip in edition_grid.advisories))

        # 2. Causal bottleneck alert combined with logistics pressure produces both candidates for dedup rotation
        alerts = [
            {
                "id": "freight_corridor_jam",
                "title": "Industrial Freight Corridor Gridlock",
                "severity": "Critical",
                "rootCause": "Highway off-ramp saturation stalls port deliveries",
                "chainSteps": ["Port throughput surge", "Arterial congestion >70%"],
                "suggestedAction": "Add cargo rail spur and widen arterial interchanges.",
                "impactScoreBp": 8200,
            }
        ]
        snap_causal = make_snapshot(avg_congestion_pct=76.0, causal_alerts=alerts)
        telemetry_causal = ca.normalize_telemetry(snap_causal, causal={"count": 1, "alerts": alerts})
        edition_causal = ca.LocalEditionGenerator().generate(telemetry_causal)
        self.assertEqual(edition_causal.category, "bottleneck")
        self.assertIn("BOTTLENECK [CRITICAL]", edition_causal.title)
        self.assertIn("Industrial Freight Corridor Gridlock", edition_causal.title)
        bottleneck_candidates = [c for c in edition_causal.candidates if c.category == "bottleneck"]
        self.assertGreaterEqual(len(bottleneck_candidates), 2)

    def test_warming_up_and_unset_llm_env_fallback(self) -> None:
        # 1. Warming-up snapshot should not inject and should render cleanly in --status
        self.server.state.snapshot = {"status": "warming_up"}
        self.server.state.causal = {"count": 0, "alerts": []}

        client = ca.CivicPulseClient(self.server.url, transport="mcp")
        dedup = ca.HeadlineDeduplicator()
        warm_res = ca.run_advisor_pass(client, dedup, mode="local", dry_run=False)
        self.assertEqual(warm_res["status"], "warming_up")
        self.assertFalse(warm_res["injected"])
        self.assertEqual(len(self.server.state.injected_headlines), 0)

        buf = io.StringIO()
        with contextlib.redirect_stdout(buf):
            rc = ca.main(["--url", self.server.url, "--status"])
        self.assertEqual(rc, 0)
        self.assertIn("WARMING UP", buf.getvalue())

        # 2. Restoring live snapshot with unset CIVIC_ADVISOR_API_URL falls back cleanly to local mode
        self.server.state.set_scenario(make_snapshot())
        old_env = {
            k: os.environ.get(k)
            for k in ("CIVIC_ADVISOR_API_URL", "CIVIC_ADVISOR_API_KEY", "CIVIC_ADVISOR_MODEL")
        }
        try:
            for k in old_env:
                os.environ.pop(k, None)
            res = ca.run_advisor_pass(client, dedup, mode="llm", dry_run=True)
            self.assertEqual(res["generator"], "local")
            self.assertIn("CIVIC_ADVISOR_API_URL", res["fallback_reason"] or "")
            self.assertEqual(res["status"], "dry_run")
        finally:
            for k, v in old_env.items():
                if v is None:
                    os.environ.pop(k, None)
                else:
                    os.environ[k] = v

    def test_injection_disabled_returns_rejected_without_recording_dedup(self) -> None:
        self.server.state.allow_headline_injection = False
        client = ca.CivicPulseClient(self.server.url, transport="mcp")
        dedup = ca.HeadlineDeduplicator()
        res = ca.run_advisor_pass(client, dedup, mode="local", dry_run=False)
        self.assertEqual(res["status"], "rejected")
        self.assertFalse(res["injected"])
        self.assertEqual(len(dedup), 0)
        self.assertEqual(len(self.server.state.injected_headlines), 0)


class TestCrossDlcFeedback(unittest.TestCase):
    """Cross-DLC era/governance telemetry surfaced through Civic Advisor."""

    @classmethod
    def setUpClass(cls) -> None:
        cls.server = MockCivicPulseServer()
        cls.server.start()

    @classmethod
    def tearDownClass(cls) -> None:
        cls.server.stop()

    def setUp(self) -> None:
        self.server.state.set_scenario(make_snapshot())

    def test_cross_dlc_health_and_tools_listing(self) -> None:
        client = ca.CivicPulseClient(self.server.url, transport="mcp")
        health = client.health()
        self.assertTrue(health["crossDlcAvailable"])
        tools = [t["name"] for t in client.list_mcp_tools()]
        self.assertIn("get_cross_dlc_status", tools)
        status = client.get_cross_dlc_status()
        self.assertEqual(status["logistics"]["severity"], "Severe")

    def test_cross_dlc_telemetry_normalization_and_compact_dict(self) -> None:
        client = ca.CivicPulseClient(self.server.url, transport="mcp")
        t = client.fetch_telemetry()
        self.assertTrue(t.cross_dlc_linked)
        self.assertEqual(t.cross_dlc_era, "3")
        self.assertEqual(t.cross_dlc_shortage, "Severe")
        self.assertEqual(t.cross_dlc_unrest_delta_bp, 640)
        self.assertEqual(t.cross_dlc_approval_delta_bp, -320)
        self.assertEqual(t.cross_dlc_approval_bp, 7200)
        self.assertEqual(t.cross_dlc_unrest_score_bp, 1800)
        self.assertEqual(t.cross_dlc_maturity_pressure_bp, -160)
        self.assertFalse(t.cross_dlc_growth_throttled)
        compact = t.to_compact_dict()
        self.assertTrue(compact["cross_dlc"]["linked"])
        self.assertEqual(compact["cross_dlc"]["era"], "3")
        self.assertEqual(compact["cross_dlc"]["shortageSeverity"], "Severe")
        self.assertEqual(compact["cross_dlc"]["eraStatus"]["era"], "3")

    def test_cross_dlc_rest_transport_and_status_dashboard(self) -> None:
        client = ca.CivicPulseClient(self.server.url, transport="rest")
        payload = client.get_cross_dlc_status()
        self.assertEqual(payload["governance"]["activeEra"], 3)
        t = client.fetch_telemetry()
        self.assertTrue(t.cross_dlc_linked)
        health = client.health()
        dashboard = ca.render_status_dashboard(health, t)
        self.assertIn("Cross-DLC: LINKED", dashboard)
        self.assertIn("Shortage: Severe", dashboard)

    def test_cross_dlc_throttled_growth_and_shortage_alerts(self) -> None:
        self.server.state.set_scenario(
            make_snapshot(),
            cross_dlc=make_cross_dlc(
                era=4,
                severity="Critical",
                unrest_delta_bp=1200,
                approval_delta_bp=-800,
                maturity_pressure_bp=-300,
                growth_throttled=True,
            ),
        )
        client = ca.CivicPulseClient(self.server.url, transport="mcp")
        t = client.fetch_telemetry()
        self.assertEqual(t.cross_dlc_shortage, "Critical")
        self.assertTrue(t.cross_dlc_growth_throttled)
        compact = t.to_compact_dict()
        self.assertEqual(compact["cross_dlc"]["shortageAlerts"], "Critical")
        self.assertTrue(compact["cross_dlc"]["growthThrottled"])


    def test_civis_warfare_absent_defaults_to_peace(self) -> None:
        payload = make_cross_dlc()
        payload.pop("civisWarfare", None)
        snapshot = make_snapshot()
        snapshot["crossDlc"] = payload
        t = ca.normalize_telemetry(snapshot)
        self.assertEqual(t.civis_warfare_diplomacy_state, "Peace")
        self.assertEqual(t.civis_warfare_conflict_severity_bp, 0)
        compact = t.to_compact_dict()
        self.assertEqual(compact["cross_dlc"]["civisWarfare"]["diplomacyState"], "Peace")

    def test_civis_warfare_active_normalization_and_dashboard(self) -> None:
        self.server.state.set_scenario(
            make_snapshot(),
            cross_dlc=make_cross_dlc(
                civis_warfare={
                    "diplomacyState": "War",
                    "conflictSeverityBp": 6250,
                    "supplyDemandUnits": 4200,
                    "mobilizedRatioBp": 4800,
                }
            ),
        )
        client = ca.CivicPulseClient(self.server.url, transport="mcp")
        t = client.fetch_telemetry()
        self.assertEqual(t.civis_warfare_diplomacy_state, "War")
        self.assertEqual(t.civis_warfare_conflict_severity_bp, 6250)
        self.assertEqual(t.civis_warfare_supply_demand_units, 4200)
        self.assertEqual(t.civis_warfare_mobilized_ratio_bp, 4800)
        compact = t.to_compact_dict()
        self.assertEqual(compact["cross_dlc"]["civisWarfare"]["conflictSeverityBp"], 6250)
        health = client.health()
        dashboard = ca.render_status_dashboard(health, t)
        self.assertIn("Civis Warfare:", dashboard)
        self.assertIn("Supply Draw: 4200 units", dashboard)


if __name__ == "__main__":
    unittest.main()
