# DotMind — AI-Powered Braille Accessibility Platform

## Loyiha maqsadi
Ko'zi ojiz foydalanuvchilar uchun AI-asosidagi Braille platforma. PDF/rasm → OCR → AI tozalash → formula/jadval aniqlash → Braille tarjima → eksport (BRF/TXT/DOCX/PDF/MP3). Tillar: O'zbek Lotin, O'zbek Kirill, English Grade 1/2, Math (Nemeth).

## Arxitektura
```
D:\Code\
├── backend/          # Python 3.11+ FastAPI
├── desktop/          # C# .NET 10 Windows Forms
├── docker-compose.yml
├── README.md
└── .gitignore
```

---

## BACKEND (`backend/`)

**Stack:** FastAPI, SQLAlchemy (async), Alembic, Pydantic, python-louis (optional)

### Asosiy servislar
- **`app/services/braille_service.py`** — Liblouis mavjud bo'lsa ishlatadi, aks holda pure-Python fallback. Ikkalasi ham Unicode Braille (U+2800) qaytaradi. `BrailleService.translate()`, `unicode_braille_to_brf()`, `brf_to_unicode_braille()`. TABLE_MAP: uz-latn, uz-cyrl, en-us-g1, en-us-g2, math.
- **`app/services/ai_service.py`** — `StubAiService` (typo fix) / `OpenAiAiService` (GPT). Env-driven: `OPENAI_API_KEY` bo'lsa real, aks holda stub.
- **`app/services/ocr_service.py`** — Tesseract (pytesseract) / stub. pypdf avval, keyin OCR.
- **`app/services/formula_service.py`** — Regex: E=mc^2, integral, LaTeX, kimyo formulalar.
- **`app/services/table_service.py`** — Pipe/tab jadval aniqlash, linearize ("Row N. header: value").
- **`app/services/tts_service.py`** — edge-tts → pyttsx3 → silent WAV stub.
- **`app/services/export_service.py`** — BRF (40-char wrap), TXT, BRL, DOCX, PDF, MP3.

### Pipeline
**`app/pipelines/braille_pipeline.py`** — Upload → OCR → AI clean → formula detect → table detect → Braille translate → job done. Har bir bosqich `BrailleJob.stage` ni yangilaydi.

### DB (`app/db.py`)
**Lazy init** — `get_engine()` funksiya, import vaqtida DB yaratmaydi. psycopg o'rnatilmasa ham import ishlaydi.

### Modellar
- `Document` (UUID, filename, mime_type, storage_path, size_bytes, language, source_text)
- `BrailleJob` (UUID, document_id FK, status enum, stage enum, language, grade, result_unicode, result_brf, error)
- `UserSettings` (voice_speed, contrast_mode, font_scale, default_language, default_grade)

### Routerlar (10 ta, `/api/` prefix)
health, documents, ocr, analyze, image, tables, braille, tts, export, settings

### O'zbekcha Braille jadvallar
- `braille_tables/uz-latn.utb` — 26 lotin harf + O', G', Sh, Ch, Ng digraflar
- `braille_tables/uz-cyrl.utb` — Rus bazasi +Ў, Ғ, Қ, Ҳ, Ҷ

### Testlar (15 ta, barchasi PASSED)
- `test_braille_service.py` (5) — uz-latn, uz-cyrl, en-us-g1, empty, BRF round-trip
- `test_formula_service.py` (4) — Einstein, chemistry, subscript, integral
- `test_table_service.py` (2) — markdown table, no false positive
- `test_export_service.py` (2) — BRF wrap, TXT unicode
- `test_api_smoke.py` (2) — health endpoint, translate endpoint

---

## DESKTOP (`desktop/`)

**Stack:** .NET 10, Windows Forms, Microsoft.Extensions.DependencyInjection, System.Speech

### Loyiha strukturasi
```
desktop/src/
├── DotMind.Core/         # Shared DTOs (Models.cs, JsonContext)
├── DotMind.Desktop/      # WinForms app
│   ├── Program.cs        # Entry point + DI registration
│   ├── Forms/            # 10 UserControl pages + 1 ShellForm
│   ├── Controls/         # DotMatrixPanel (Braille dot renderer)
│   └── Services/         # ApiClient, SpeechService, AppStateService
└── DotMind.Tests/        # xUnit tests (4 ta, barchasi PASSED)
```

### Program.cs
DI container: appsettings.json dan backend URL o'qiydi, `HttpClient<DotMindApiClient>`, `SpeechService`, `AppStateService` singleton, barcha page'lar transient.

### ShellForm (asosiy oyna)
- Chap sidebar: qora (#0E0B1F), 10 ta nav button, backend status dot (yashil/qizil)
- Content panel: tanlangan page yuklaydi
- Ctrl+1..9 klaviatura navigatsiya

### Sahifalar (10 ta UserControl)
| # | Sahifa | Vazifasi |
|---|--------|----------|
| 1 | DashboardPage | Hero gradient, 3 stat card, documents/jobs ListView |
| 2 | UploadPage | Drag-drop zone, file picker, multipart upload |
| 3 | OcrProcessingPage | Language/grade/options, pipeline runner, console log |
| 4 | BrailleReaderPage | Text input → Braille translate, DotMatrix, zoom, TTS |
| 5 | ImageDescribePage | Image picker, AI describe, objects, Braille output |
| 6 | TablePage | Table detection, linearized + Braille cards |
| 7 | AudioPlayerPage | TextBox, voice selector, speed slider, play/stop |
| 8 | ExportPage | Format ListBox (brf/brl/txt/docx/pdf/mp3), SaveFileDialog |
| 9 | AccessibilityPage | Font scale, contrast, voice, language/grade, load/save API |
| 10 | SettingsPage | Backend URL, integrations status, offline/cloud toggles |

### DotMindApiClient (`Services/DotMindApiClient.cs`)
HttpClient wrapper, snake_case JSON. Metodlar: GetHealthAsync, ListDocumentsAsync, UploadDocumentAsync, TranslateAsync, RunPipelineAsync, GetJobAsync, ListJobsAsync, DescribeImageAsync, DetectTablesAsync, GetSettingsAsync, UpdateSettingsAsync, ExportAsync, SynthesizeAsync.

### DotMatrixPanel (`Controls/DotMatrixPanel.cs`)
GDI+ bilan Unicode Braille ni 2x3 nuqta pattern sifatida chizadi. Har bir Braille belgisi 6 ta nuqta — to'ldirilgan (binafsha) yoki bo'sh (kulrang).

### Core DTOs (`DotMind.Core/Models.cs`)
C# record'lar: HealthResponse, DocumentRead, BrailleTranslateRequest/Response, PipelineRunRequest, BrailleJobRead, ImageDescriptionResponse, DetectedTable, UserSettingsRead/Update. `JsonContext.Default` — SnakeCaseLower naming.

### Testlar (4 ta, barchasi PASSED)
- `ModelSerializationTests` — snake_case JSON deserialize/serialize
- `ApiClientTests` — StubHandler bilan POST path va response parsing

---

## Dizayn
- **Ranglar:** Primary `#6E48F0` (binafsha), Secondary `#5BB8F5` (ko'k), Background `#F6F4FE`, Dark `#0E0B1F`
- **Font:** Segoe UI (UI), Segoe UI Symbol (Braille, 36px)
- **Accessibility:** AccessibleName, keyboard nav, screen-reader support

## Git tarixi
```
f30e46b Fix SplitContainer crash on Dashboard startup
725b8a8 Rewrite desktop from WPF to Windows Forms
381255f Fix desktop build: target .NET 10, correct Wpf.Ui 3.x API
61946e7 Fix lazy DB engine init so tests pass without psycopg
ea0e642 Remove .env.example
37d5710 Initial DotMind scaffold: FastAPI backend + WPF desktop
```

## Muhim tuzatishlar
1. **DB lazy init** — `create_async_engine` import vaqtida emas, `get_engine()` orqali chaqiriladi (psycopg shart emas)
2. **WPF → WinForms** — Butun desktop XAML/MVVM o'chirildi, Windows Forms ga qayta yozildi
3. **SplitContainer crash** — `SplitterDistance` ni `SizeChanged` event da lazy o'rnatish
4. **Braille cell_count** — Bo'shliq Braille cell emas (10 >= 10, emas 10 >= 11)
5. **Uzbek Braille jadval** — `en-chardefs.cti` olib tashlandi (conflict), mustaqil letter definitions

## Stub strategiya
Har bir tashqi integratsiya (Liblouis, OpenAI, Tesseract, edge-tts) uchun deterministic stub bor. API kalitsiz dastur to'liq ishlaydi — real kalitlar qo'shilganda avtomatik o'tadi.
