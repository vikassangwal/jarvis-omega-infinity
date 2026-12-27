# JARVIS OMEGA ∞

## Jarvis One 3.6 beta

[Download Windows EXE and Android APK](https://github.com/vikassangwal/jarvis-omega-infinity/releases/tag/jarvis-one-v3.6-beta) · [Setup guide in Hindi and source](jarvis-one/README.md)

PC Control can switch between selected Windows apps, use their visible buttons, enter supplied lines and watch for changes. It shares the goal, selected window titles, active control labels, short text and step history with your manager. Press Esc to stop. Windows lets you choose one local manager using ChatGPT via Codex or Gemini via Google Antigravity CLI (beta, requires an eligible account). Screen help reads one shared frame with Windows OCR. Only the text you review and submit goes to the model. Android connects directly to your own HTTPS model endpoint. Windows includes a local PC Live companion. Run scheduled website checks on your own Cloudflare Worker or Python server. Keep the worker online to continue while your phone is closed. Review the [setup and testing limitations](jarvis-one/README.md) before using a personal account.

> Secure, modular, multimodal, **8 GB RAM–optimized**, 16-agent personal AI operating system.

JARVIS OMEGA ∞ upgrades `jarvis-omega` with defense-in-depth authentication & RBAC, zero-knowledge PII anonymization, fail-closed plugin sandboxing, adaptive 8 GB RAM resource scheduling, a typed 16-specialist agent roster with mandatory Human-in-the-Loop (HITL) safety gates, user-scoped 7-tier memory with export/deletion, Alembic schema migrations, and a React + Three.js 3D Holographic HUD.

---

## Architecture Overview

| Layer | Technology | Highlights |
| --- | --- | --- |
| **Backend API & WS** | FastAPI + Uvicorn + WebSockets | Centralized JWT/API-key auth (`require_auth=True`), RBAC (`user`/`operator`/`admin`), sliding-window rate limiting, outbound PII redaction, authenticated `/ws` & `/api/voice/ws` |
| **16-Agent Swarm** | `backend/agents/specialists.py` + `orchestrator.py` | 16 distinct specialist roles (`orchestrator`, `research`, `coding`, `debugger`, `browser`, `computer_automation`, `file_management`, `system_monitoring`, `security`, `data_analysis`, `voice`, `vision`, `memory`, `planning`, `personal_assistant`, `automation`) with Pydantic schemas, timeouts, audit logs & non-bypassable HITL gates |
| **8 GB RAM Scheduler** | `backend/core/resource_scheduler.py` | `psutil` hardware detection (`lightweight_8gb` / `balanced_16gb` / `performance_gpu`), lazy model loading, idle Ollama eviction, RAM-pressure concurrency throttling, local-first routing & offline queue |
| **Inference Router** | `backend/core/inference_providers.py` + `circuit_breaker.py` | Ollama, OpenAI-compatible, Anthropic, Gemini, and custom HTTP endpoints with circuit breakers and automatic fallback |
| **7-Tier Memory** | `backend/memory/*` | Short-Term, Working, Episodic, Semantic, Graph (entity co-occurrence relations), Procedural, Reflective + Code Memory with strict `user_id` isolation, deduplication, TTL retention, JSON/Markdown export & full-user wipe |
| **Voice & Vision** | `backend/senses/*` + `backend/vision/*` | Edge-TTS neural voices, CPU-friendly `faster-whisper` (`base`/`int8` on 8 GB hosts), `whisper.cpp` bridge, Vosk lock-safe offline recognizer, wake word & barge-in, explicit browser/desktop media consent dialogs & active-recording indicators |
| **Security Core** | `backend/security/*` + `backend/plugins/*` | Non-leaking opaque anonymizer tokens (`[EMAIL:tok_<hash>]`), fail-closed plugin import sandbox, SHA-256 checksum & HMAC/Ed25519 manifest verification, non-faked biometric liveness gating |
| **Database & Schema** | SQLAlchemy + `aiosqlite` + Alembic | Reproducible local SQLite schema migrations (`alembic upgrade head`) |
| **Frontend HUD** | React 18 + TypeScript + Tailwind + Three.js | 3D Holographic HUD (`HolographicHUD`), `ChatPanel`, `MemoryPanel`, `AgentTracePanel`, `DeviceControlPanel`, `SystemPanel`, `VisionPanel`, `TaskPanel`, `NotificationPanel`, `SettingsModal`, `CommandPalette` |
| **CLI** | `jarvis.py` | `chat`, `init`, `schedule`, `skills`, `efficiency`, `doctor`, `gui` |

---

## Security Defaults (P0 Hardening)

- **Authentication enabled by default**: `JarvisConfig.require_auth = True`. Only `/health/live`, `/api/v1/auth/login`, and `/api/v1/auth/token` are public (`POST /api/v1/auth/token` requires a valid `JARVIS_API_KEY` or `admin` JWT).
- **Development/Test Ephemeral Secrets**: When `ENVIRONMENT=development` or `testing` (or `DEBUG=true`) and neither `JWT_SECRET` nor `JARVIS_API_KEY` is provided, JARVIS generates ephemeral runtime secrets in memory and logs a warning. Production startup requires explicit secrets.
- **Zero-Knowledge PII Anonymizer**: Masks emails, keys, JWTs, passwords, paths, URLs, IPs, and sensitive dictionary fields with opaque hash tokens (`[EMAIL:tok_...]`) — zero prefix/domain substring leakage — and stores optional encrypted reverse mappings.
- **Tauri CSP**: Tightened in `src-tauri/tauri.conf.json` (no `'unsafe-eval'`, no wildcard `http: https:` script/connect sources).
- **Network Isolation**: `docker-compose.prod.yml` and `docker-compose.lightweight.yml` keep internal stores (`ollama`, `redis`, `neo4j`, `chromadb`) isolated on `jarvis-network` with no public host port bindings.
- **Human-in-the-Loop (HITL)**: Payment, email/messaging, data deletion, security changes, and privileged command execution always pause for explicit confirmation (`approved=True`) regardless of per-agent overrides.

See [docs/SECURITY.md](docs/SECURITY.md) and [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for deeper technical reference.

---

## 8 GB RAM Setup (Local-First CPU Profile)

### 1. Backend Environment (Python 3.11)
```bash
cd backend
python -m venv .venv
# Linux/macOS: source .venv/bin/activate
# Windows PowerShell: .\.venv\Scripts\Activate.ps1

pip install -r requirements-lightweight.txt   # CPU/8 GB RAM optimized
# Or full lockfile / stack:
# pip install -r requirements.lock
# pip install -r requirements.txt
```

### 2. Initialize Database Migrations
```bash
alembic -c backend/alembic.ini upgrade head
```

### 3. Configure Secrets & Run Backend
```bash
export ENVIRONMENT=production
export JARVIS_API_KEY="replace-with-strong-random-key"
export JWT_SECRET="replace-with-64-char-random-secret"
export CLOUD_API_ALLOWED=false   # Keep false for strict offline local mode

uvicorn backend.main:app --host 127.0.0.1 --port 8080
```

### 4. Recommended 8 GB RAM Local Models (Ollama)
```bash
ollama pull qwen2.5:3b      # Fast reasoning/chat (~2 GB RAM Q4)
ollama pull llama3.2:3b     # Lightweight general assistant (~2 GB RAM Q4)
```
When system RAM exceeds 80%, `AdaptiveResourceScheduler` automatically reduces concurrent LLM/tool workers, evicts idle Ollama models (`keep_alive=0`), selects `base` / `tiny` quantized CPU STT, and queues deferred tasks cleanly when offline.

### 5. Lightweight Docker Compose (CPU / 8 GB RAM)
```bash
docker compose -f docker-compose.lightweight.yml up -d --build
```
For full multi-container production deployment (PostgreSQL/Neo4j/ChromaDB/Redis/Nginx/Monitoring):
```bash
docker compose -f docker-compose.prod.yml up -d --build
```

---

## Frontend Development & Verification

```bash
cd frontend
npm ci
npm run dev          # Local Vite dev server (http://localhost:5173)
npm run lint         # Strict ESLint (fails on any error)
npx tsc --noEmit     # Strict TypeScript check
npm test             # Vitest suite
npm run build        # Production bundle
```

---

## CLI Usage

```bash
python jarvis.py doctor                  # Inspect active provider, skills, hardware profile
python jarvis.py chat "Status report"    # Single-turn or interactive chat
python jarvis.py schedule                # List/run scheduled agent routines
python jarvis.py skills                  # List loaded skills
python jarvis.py efficiency              # View execution telemetry & tokens/s summary
```

---

## Platform Support Matrix & Honest Verification Status

| Platform | Target / Path | Status | Notes |
| --- | --- | --- | --- |
| **Web / PWA** | `frontend/` | **Verified (Build & Unit Tests)** | Verified with ESLint, `tsc --noEmit`, Vitest, and `vite build` |
| **Backend API & Agents** | `backend/` | **Verified (Pytest + Alembic)** | FastAPI, WS, auth, RBAC, anonymizer, sandbox, scheduler, 16 specialists, memory tiers tested on Windows Python 3.11 |
| **Desktop (Windows/macOS/Linux)** | `src-tauri/` | **Partially Verified** | Tightened Tauri v2 CSP checked cleanly; `cargo check` validates Rust host (full installer signing & GUI bundle require OS desktop target toolchain) |
| **Android Mobile** | `frontend/android/` | **CI-Built (`app-debug.apk`) / Unverified on Physical Device** | Capacitor Android Gradle project builds cleanly in GitHub Actions; physical mic/camera/background hardware sensors require on-device testing |
| **iOS Mobile** | `frontend/ios/` | **Planned / Unsupported in This Build** | Not scaffolded in this repository; requires macOS + Xcode + Apple Developer signing |
| **Smart TV / Automotive / Wearables** | — | **Planned / Unsupported in This Build** | Smart-home panel connects via API/bridge (`Unconfigured — Demo Mode` until paired) |

---

## Troubleshooting

- **HTTP `401 Unauthorized` on `/api/v1/*` or `/api/voice/*`**: Authentication is enabled by default (`REQUIRE_AUTH=true`). Obtain a bearer token via `POST /api/v1/auth/token` using your `JARVIS_API_KEY` (`X-API-Key` header or `{"api_key": "..."}` JSON body), or connect WebSockets with an `Authorization: Bearer <token>` header or first `{"type": "auth", "token": "..."}` frame.
- **`All inference providers failed` offline**: Start Ollama (`ollama serve`) or configure a third-party provider under **Settings → Inference** (requires `CLOUD_API_ALLOWED=true` for cloud endpoints).
- **Microphone / Camera denied**: Click the consent modal when prompted and confirm your OS/browser grants same-origin media permissions. Active capture displays a glowing `MIC ACTIVE` / `CAM ACTIVE` / `SCREEN SHARE` indicator in the top bar.
- **High RAM pressure (>85%)**: Switch STT to `tiny`/`base` with `int8`, pull `qwen2.5:3b`, or trigger model unload via `POST /api/v1/resources/evict`.
