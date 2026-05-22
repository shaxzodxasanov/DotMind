# DotMind

**AI-powered Braille accessibility platform** for visually impaired users.

DotMind converts books, PDFs, scanned documents, mathematical formulas, scientific
materials, images, and tables into **Uzbek Braille** (Latin + Cyrillic), English
Braille, Nemeth math, and scientific notation — fully automated, no human in the loop.

## Architecture

```
┌────────────────────┐      REST      ┌─────────────────────────────┐
│  DotMind.Desktop   │ ─────────────▶ │  FastAPI backend            │
│  (C# / WPF / Fluent│                │                             │
│   accessibility-   │                │  ┌────────────────────────┐ │
│   first UI)        │                │  │ AI pipeline            │ │
└────────────────────┘                │  │  OCR → clean → formula │ │
                                      │  │  → Liblouis → export   │ │
                                      │  └────────────────────────┘ │
                                      │                             │
                                      │  PostgreSQL · Liblouis      │
                                      └─────────────────────────────┘
```

- **Backend** — Python 3.11+, FastAPI, SQLAlchemy, Alembic, Liblouis (`louis`
  binding), Tesseract OCR, OpenAI (optional), pyttsx3/edge-tts.
- **Desktop** — .NET 8 WPF + [Wpf.Ui](https://wpfui.lepo.co) (Fluent), MVVM via
  CommunityToolkit.Mvvm. Accessibility-first: full UI Automation, keyboard-first
  navigation, NVDA/Narrator/JAWS tested.
- **Braille** — Liblouis is the translation engine. Custom Uzbek Latin and
  Cyrillic tables ship under `backend/braille_tables/`.

## Features

1. **PDF / scanned-book OCR** → editable Word
2. **AI document analysis** — spelling, grammar, formulas, scientific terms
3. **AI image understanding** — describes scenes, objects, layout for the blind
4. **Table → text** — preserves logical meaning
5. **Image → audio + text + Braille**
6. **AI visual description** — colors, positions, emotions
7. **Educational & scientific Braille** — math, chemistry, physics
8. **Audio** — TTS, Uzbek narration, speed control, background playback
9. **Export** — BRF, TXT, DOCX, PDF, MP3, emboss printer formats
10. **Advanced** — real-time camera scan, offline mode, voice navigation, cloud sync

## Quick start

### 1. Backend

```powershell
# Install Liblouis (Windows): scoop install liblouis  OR  conda install -c conda-forge liblouis
# Install Tesseract:  choco install tesseract  OR  scoop install tesseract

cd backend
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -e .
copy ..\.env.example ..\.env       # edit DATABASE_URL, optional OPENAI_API_KEY

# Start Postgres (or point DATABASE_URL at any existing instance)
docker compose up -d postgres

alembic upgrade head
uvicorn app.main:app --reload
```

Backend is live at <http://localhost:8000>. Swagger UI: <http://localhost:8000/docs>.

### 2. Smoke test the Braille engine

```powershell
curl -X POST http://localhost:8000/api/braille/translate `
  -H "Content-Type: application/json" `
  -d '{\"text\":\"Salom Dunyo\",\"language\":\"uz-latn\"}'
```

Expected output:

```json
{ "unicode": "⠎⠁⠇⠕⠍ ⠙⠥⠝⠽⠕", "brf": "salom dunyo", ... }
```

### 3. Desktop app

```powershell
cd desktop
dotnet restore
dotnet build
dotnet run --project src\DotMind.Desktop
```

Or open `desktop\DotMind.Desktop.sln` in Visual Studio / Rider and press F5.

## Configuration

All settings via environment variables (`.env`):

| Variable | Purpose | Default |
|---|---|---|
| `DATABASE_URL` | PostgreSQL DSN | `postgresql+psycopg://dotmind:dotmind@localhost:5432/dotmind` |
| `OPENAI_API_KEY` | Enables real GPT analysis & vision (else stub) | _(unset → stub)_ |
| `OPENAI_MODEL` | Chat model | `gpt-4o-mini` |
| `OPENAI_VISION_MODEL` | Vision model | `gpt-4o-mini` |
| `TESSERACT_CMD` | Path to tesseract.exe (Windows) | auto |
| `LOUIS_TABLEPATH` | Extra Liblouis table dirs (colon-sep) | bundled |
| `STORAGE_DIR` | Where uploaded files live | `./storage` |

The backend is **fully runnable with no API keys** — every AI integration has a
deterministic stub implementation. `GET /api/health` reports which integrations
are live vs stubbed.

## Project layout

```
.
├── backend/                  FastAPI + Liblouis + AI pipeline
│   ├── app/                  service code
│   ├── braille_tables/       custom Uzbek Braille tables
│   ├── alembic/              DB migrations
│   └── tests/                pytest
├── desktop/                  C# WPF client
│   └── src/
│       ├── DotMind.Desktop/  WPF app
│       ├── DotMind.Core/     shared DTOs
│       └── DotMind.Tests/    xUnit tests
├── docker-compose.yml        Postgres for local dev
└── .env.example
```

## Braille pipeline

```
upload → OCR (Tesseract) → AI clean+correct (OpenAI/stub) → formula+table detect
       → Liblouis translate (lang-aware) → Unicode Braille + BRF
       → export (BRF/TXT/DOCX/PDF/MP3)
```

Each stage is persisted as a `BrailleJob` row so the desktop can poll progress in
real time.

## Supported Braille tables

| Language | Liblouis table |
|---|---|
| English Grade 1 | `en-us-g1.ctb` (bundled with Liblouis) |
| English Grade 2 | `en-us-g2.ctb` |
| Uzbek Latin | `uz-latn.utb` (custom, in this repo) |
| Uzbek Cyrillic | `uz-cyrl.utb` (custom, in this repo) |
| Math (Nemeth) | `nemeth.ctb` |

## DBT (Duxbury) integration

DBT is commercial; we emit DBT-compatible **BRF** files so they can be imported
into Duxbury for embossing. See `backend/app/services/export_service.py` for the
integration hook.

## License

Proprietary — DotMind. Liblouis is LGPLv2.1, Tesseract is Apache-2.0.
