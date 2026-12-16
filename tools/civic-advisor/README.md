# CSM: Civic Pulse Advisor

Pure Python 3 standard-library CLI & polling daemon for **`Csm.CivicPulse.Mod`** (`http://127.0.0.1:18642`).  
Zero `pip` installs required -- works out of the box on any Python 3.9+ installation.

## Features

- **Dual Transport:** Speaks both **JSON-RPC 2.0 MCP** (`/mcp`: `tools/list`, `tools/call` for `get_city_snapshot`, `get_causal_diagnostics`, `get_statecraft_summary`, `inject_city_headline`) and **REST** (`/health`, `/api/v1/snapshot`, `/api/v1/causal`, `/api/v1/news/headline`).
- **Offline `--mode local` (default):** Analyzes live population, treasury/debt/inflation, approval & political compass/regime, unrest alerts, causal bottlenecks, and optional warfare/polity telemetry to publish crisp city newspaper editions & policy advisories.
- **Sliding-Window Deduplication:** Prevents the same breaking headline from being spammed twice into the in-game news feed.
- **Optional `--mode llm`:** Sends compact structured telemetry to any local **Ollama** or **OpenAI-compatible** chat completions endpoint via environment variables, automatically falling back to `--mode local` if the endpoint is unreachable or unconfigured.

---

## Quickstart

### 1. Live Terminal City Dashboard (`--status`)

```bash
python tools/civic-advisor/civic_advisor.py --status
```

Use REST instead of MCP, or target a custom loopback port:

```bash
python tools/civic-advisor/civic_advisor.py --status --transport rest --url http://127.0.0.1:18642
```

### 2. Single-Shot Edition & Headline Injection (`--once`)

Preview without mutating the in-game news queue (`--dry-run`):

```bash
python tools/civic-advisor/civic_advisor.py --once --dry-run
```

Inject the top breaking headline into CSM News via MCP:

```bash
python tools/civic-advisor/civic_advisor.py --once
```

### 3. Polling Daemon (`--watch <seconds>`)

Poll every 60 seconds and publish non-repetitive breaking editions as the city evolves:

```bash
python tools/civic-advisor/civic_advisor.py --watch 60
```

Dry-run daemon mode:

```bash
python tools/civic-advisor/civic_advisor.py --watch 60 --dry-run
```

---

## Optional LLM Mode (`--mode llm`)

`civic_advisor.py` never hardcodes API keys or endpoints. Configure `--mode llm` strictly via environment variables at runtime:

| Variable | Required | Description |
|---|---|---|
| `CIVIC_ADVISOR_API_URL` | Yes (for LLM) | Chat completions endpoint URL (e.g., Ollama or OpenAI-compatible `/v1/chat/completions`) |
| `CIVIC_ADVISOR_MODEL` | No | Model identifier (default: `llama3.2`) |
| `CIVIC_ADVISOR_API_KEY` | No | Optional Bearer token sent in `Authorization` header (omit for local Ollama) |

If `CIVIC_ADVISOR_API_URL` is unset or the endpoint is unreachable/times out, the advisor automatically falls back to `--mode local` and still produces a sanitized headline.

### Local Ollama Example (PowerShell)

```powershell
$env:CIVIC_ADVISOR_API_URL = "http://127.0.0.1:11434/v1/chat/completions"
$env:CIVIC_ADVISOR_MODEL   = "llama3.2"
python tools/civic-advisor/civic_advisor.py --once --mode llm
```

### OpenAI-Compatible Endpoint Example (PowerShell)

```powershell
$env:CIVIC_ADVISOR_API_URL = "https://api.openai.com/v1/chat/completions"
$env:CIVIC_ADVISOR_MODEL   = "gpt-4o-mini"
$env:CIVIC_ADVISOR_API_KEY = "<resolved-at-runtime-from-vault>"
python tools/civic-advisor/civic_advisor.py --watch 60 --mode llm
```

---

## Running Tests

Works with both standard-library `unittest` and `pytest`:

```bash
python -m unittest discover -s tools/civic-advisor/tests -v
```

Or with `pytest` (if installed):

```bash
pytest tools/civic-advisor/tests/ -v
```
