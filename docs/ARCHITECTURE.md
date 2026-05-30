> 🇺🇿 [O'zbekcha](#ozbekcha) • 🇬🇧 [English](#english)

---

# O'zbekcha

# DotMind arxitekturasi

Ushbu hujjat servislar grafigi, ma'lumot oqimi va kengaytirish nuqtalarini
ko'rsatadi. Birinchi marta loyihaga kirayotgan bo'lsangiz, avval
[`README.md`](../README.md) va [`CLAUDE.md`](../CLAUDE.md)ni o'qing.

## Yuqori darajadagi sxema

```
┌─────────────────────────────────────────────────────────────────────┐
│  Foydalanuvchi (sichqoncha / klaviatura)                            │
└──────────────────────────┬──────────────────────────────────────────┘
                           │
┌──────────────────────────▼──────────────────────────────────────────┐
│  Forms/ — UI qatlami (WinForms)                                     │
│  ShellForm → DashboardPage / OcrProcessingPage / SettingsPage / ... │
└──────────────────────────┬──────────────────────────────────────────┘
                           │ async API
┌──────────────────────────▼──────────────────────────────────────────┐
│  Services/LocalEngine.cs — yagona fasad                             │
│  - UploadDocumentAsync, ListDocumentsAsync                          │
│  - ExtractTextAsync, ExtractLayoutAsync, ProofreadAsync             │
│  - PackageBookAsync, ConvertDocxToBrailleAsync                      │
│  - ExtractTablesAsync, ExtractImagesAsync, ExtractCodesAsync        │
│  - EstimateAsync (token taxmini)                                    │
└──────┬──────────────┬─────────────┬─────────────┬───────────────────┘
       │              │             │             │
       ▼              ▼             ▼             ▼
┌──────────┐  ┌──────────────┐  ┌────────┐  ┌──────────────┐
│ Engine/  │  │ Engine/Cloud │  │ Engine │  │ Engine/      │
│ Liblouis │  │ AiClient     │  │ Ocr    │  │ DocxBuilder, │
│ (brayl)  │  │ Factory      │  │ Service│  │ Reader,      │
│          │  │              │  │        │  │ Packager     │
└────┬─────┘  └──────┬───────┘  └───┬────┘  └──────────────┘
     │               │              │
     ▼               ▼              ▼
┌──────────┐  ┌──────────────┐  ┌─────────────────┐
│ liblouis │  │ Anthropic/   │  │ Tesseract.exe   │
│ .dll     │  │ Gemini/OpenAI│  │ → Windows.Media │
│ (native) │  │ DeepSeek/    │  │   .Ocr → stub   │
│          │  │ Grok  HTTP   │  │                 │
└──────────┘  └──────────────┘  └─────────────────┘
```

## Qatlamlar (yuqoridan pastga)

### 1. UI qatlam (`Forms/`)

- **ShellForm** — asosiy oyna, sahifalar orasida o'tish (TabControl emas,
  Panel almashinuvi).
- **DashboardPage** — dropzone + so'nggi fayllar ListView.
- **OcrProcessingPage** — 3 ta asosiy + 4 ta tezkor ajratish tugmasi,
  AI tanlash paneli, log oynasi.
- **SettingsPage** — Umumiy / AI / Brayl tab'lari, status pills.
- **ExportPage** — BRF faylni printerga jo'natish.
- **BrailleTablePickerDialog** — DOCX → brayl konvertatsiyasidan oldin
  liblouis jadval tanlash modali.

UI qatlam **hech qachon HTTP yoki disk to'g'ridan-to'g'ri chaqirmaydi** —
hamma narsa `_api: LocalEngine` orqali o'tadi. Bu testga oson va UI'ni
ajratishga yordam beradi.

### 2. Fasad qatlam (`Services/LocalEngine.cs`)

Bitta sinf — UI uchun barcha API. Konstruktor `<exe>/data/` papkasini
ochadi (yoki birinchi marta uchun yaratadi), barcha kichik servislarni
quradi, eski `%LOCALAPPDATA%/DotMind` papkasidan migratsiya qiladi.

Operatsiyalarning aksariyati `Task<T>` qaytaradi va `IProgress<ProgressReport>`
parametrini qabul qiladi (UI uchun progress bar yangilanishi).

### 3. Engine qatlam (`Engine/`)

Domain logika. Hech qanday UI bog'liqligi yo'q (`System.Windows.Forms`
import qilmaydi). Testga osongina ajratiladi.

| Kichik papka / fayl | Vazifa |
|---|---|
| `Cloud/` | AI provayder abstraksiyasi (pastda batafsil) |
| `Liblouis/` | Brayl tarjima (P/Invoke + ichki C# fallback) |
| `BookPackager.cs` | Bob/bo'lim papkalari, brayl matn, tactile grafika |
| `DocxReader.cs` | DOCX → `LayoutDocument` (AI chaqiriqsiz) |
| `DocxBuilder.cs` | `LayoutDocument` → DBT-ga tayyor DOCX |
| `DocxBrailleConverter.cs` | DOCX matnini brayl Unicode'ga (oflayn) |
| `TableExtractor.cs` | Jadvallarni `.xlsx` + `_meaning.txt` qilib ajratish |
| `ImageExtractor.cs` | Rasmlarni description faylli ajratish |
| `CodeExtractor.cs` | Kod bloklarini har biri til-spetsifik faylga |
| `LayoutContext.cs` | Heading topish + atrofdagi kontekst (extractor'lar uchun) |
| `OcrService.cs` | Tesseract → Windows.Media.Ocr → stub fallback |
| `TesseractOcrService.cs` | `tesseract.exe` ga shell-out |
| `PrintService.cs` | BRF/BRL faylni Windows printerga jo'natish |

### 4. AI qatlami (`Engine/Cloud/`)

```
                  AiClientFactory
                        │
     ┌─────┬──────┬───┴───┬────────┬──────┐
     ▼     ▼      ▼       ▼        ▼      ▼
 Anthropic Gemini OpenAI DeepSeek Grok   ...
 Client    Client Client Client   Client

  Har biri: IAiClient
  - ProviderId, DisplayName, IsConfigured
  - Capabilities (Text | Image | Pdf)
  - ModelFor(AiTier)
  - CompleteAsync(content, tier, system, maxTokens, ct)
```

`IAiClient`'dan foydalanadigan servislar (provayderdan mustaqil):

- **`LayoutService`** — PDF/rasm → `LayoutDocument` (har sahifa, har
  block tipi: Heading, Paragraph, Table, Image, Code, Formula)
- **`ProofreadService`** — matn xato/yaxshilanishlar topish
- **`ImageService`** — rasm tasvirlash (qisqa nomi + ta'lim maqsadi)
- **`TableService`** — jadvalning ma'no/maqsadini tushuntirish
- **`CodeService`** — kod blokining vazifasini qisqacha aytish

Har bir servis `_factory.For(AiTask.Xxx)` orqali to'g'ri provayderni
oladi (foydalanuvchining marshrutlashiga muvofiq).

**Yon servislar:**

- **`AiTraceLog`** — har AI so'rovi va javobi `data/ai-trace/{kun}_{task}.md`
  ga yoziladi (debug, audit, token sarfini baholash uchun).
- **`AiUsageMonitor`** — har provayder uchun kunlik so'rov/token hisobi
  `data/usage.json` da. Foydalanuvchi qo'l bilan limit qo'yishi mumkin.
  Limit yetmasa, `AiClientFactory.WarningPrompt` orqali UI tasdiqlash
  so'raydi.
- **`SecretStore`** — `data/secrets.json` (plain JSON, **shifrlanmagan**).
  Har provayder uchun: API kalit, Fast/Smart model nomlari, kunlik limitlar.

### 5. Lokalizatsiya (`Localization/`)

- `Strings.Load(dir)` — ilova boshlanishida `languages/*.ini` ni o'qiydi.
- `Strings.T(key)` — joriy tilda matn qaytaradi; topmasa boshqa tilga
  fallback; u ham topmasa — raw kalit.
- Yangi til = yangi `.ini` fayl (kod o'zgarishi shart emas).

## Ma'lumot oqimi: "Brayl kitob to'plami" misol

```
Foydalanuvchi PDF tortib tushiradi
    ↓
DashboardPage.OnDrop
    → LocalEngine.UploadDocumentAsync(bytes, filename)
    → data/uploads/{guid}.pdf, state.json yangilanadi
    ↓
Foydalanuvchi "Brayl kitob to'plami" tugmasini bosadi
    ↓
OcrProcessingPage.PackageBookAsync
    → LocalEngine.ExtractLayoutAsync(docId, progress, ct)
        → LayoutService.ExtractFromPdfAsync(pdfBytes)
            → AiClientFactory.For(AiTask.Layout)
                → AnthropicClient.CompleteAsync(...)  // yoki Gemini
            → JSON javobni parse → LayoutDocument
        → AiTraceLog: data/ai-trace/2026-05-29_layout.md ga so'rov + javob
        → AiUsageMonitor.RecordCall(...)
    → LocalEngine.ProofreadAsync(layout)
        → ProofreadService.ProofreadAsync → tuzatishlar
    → LocalEngine.PackageBookAsync(layout)
        → BookPackager.PackageAsync
            → DocxBuilder: DBT-ga tayyor .docx
            → har bob uchun papka, ichida:
                - chapter.docx (matn)
                - chapter.brl (brayl Unicode)
                - images/ (rasm + _description.txt)
                - tables/ (.xlsx + _meaning.txt)
                - codes/ (.html, .py, ...)
                - tactile/ (BRF tactile grafika)
    ↓
Progress bar: har qadamda yangilanadi (Plans.cs)
    ↓
Tugagach: explorer.exe ochiladi
```

## Kengaytirish nuqtalari

### Yangi AI provayder
[`CLAUDE.md` → "Adding a new AI provider"](../CLAUDE.md#yangi-ai-provayder-qoshish-checklist).

Qisqa: `IAiClient`'ni implement qiling, `AiClientFactory.Create()` switch'iga
qatorbu, `SecretStore.Defaults`'ga yozuv, `KnownProviderIds`'ga ID. Servislar
o'zgarmaydi.

### Yangi interfeys tili
`Localization/Languages/<code>.ini` faylini yarating. Boshqa hech narsa
kerak emas — ilova qayta ishga tushganda avtomatik chiqadi.

### Yangi brayl jadvali
`<exe>/braille-tables/` ga `.utb`/`.ctb` ni tashlang. `LiblouisService.DiscoverTables()`
avtomatik topadi.

### Yangi UI tugma / quick-extract
1. `Services/Progress/Plans.cs` ga yangi `ProgressAction` enum qiymati va plan
2. `Engine/<Name>Extractor.cs` yoki mavjudini qayta ishlatish
3. `Services/LocalEngine.cs` ga public `Extract*Async` metodi
4. `Forms/OcrProcessingPage.cs` ga tugma va handler
5. 3 ta INI faylga tarjima kalitlari

### Yangi sozlama
1. `Engine/Cloud/SecretStore.cs` — `AppSecrets` yoki `ProviderSecrets`'ga
   maydon qo'shing; `Save()`/`Load()` avtomatik JSON serialize qiladi.
2. `Forms/SettingsPage.cs` — UI element (TextBox / CheckBox / ComboBox).
3. 3 ta INI faylga label tarjimasi.

## Testlar (`DotMind.Tests/`)

| Fayl | Nima sinaydi |
|---|---|
| `EndToEndTests.cs` | To'liq oqim: upload → extract → settings (mock AI bilan) |
| `LayoutPipelineTests.cs` | Layout JSON parse, code/table/image qaytishi |
| `LocalEngineTests.cs` | Fasad metodlari, error handling |
| `LocalizationTests.cs` | INI yuklash, fallback, escape |
| `DocxReuseTests.cs` | DocxReader → LayoutDocument → DocxBuilder loop |
| `Engine/DocxBrailleConverterTests.cs` | DOCX → brayl Unicode (4 ta test) |
| `Engine/*` | Extractor'lar, AiUsageMonitor |
| `ModelSerializationTests.cs` | Core DTO'lar JSON to'g'riligi |
| `UploadPerformanceTests.cs` | Yuklash tezligi (regression himoyasi) |
| `Services/Progress/PlansTests.cs` | Har action uchun to'g'ri qadam ro'yxati |

Hammasi oflayn. AI provayderlar mock orqali (real HTTP'siz).

```powershell
dotnet test desktop/src/DotMind.Tests/DotMind.Tests.csproj
```

## Tashqi bog'liqliklar

| Komponent | Manba | Talab |
|---|---|---|
| .NET 10 SDK | dotnet.microsoft.com | Build/run uchun |
| liblouis.dll | liblouis.io (ixtiyoriy) | Mavjud bo'lmasa, ichki C# fallback |
| tesseract.exe | tesseract-ocr.github.io | OCR uchun (ixtiyoriy) |
| API kalitlar | Provayder veb-sayti | Faqat AI funksiyalar uchun |

Build NuGet kutubxonalari (`DotMind.Desktop.csproj`):
- `Microsoft.Extensions.DependencyInjection` — DI konteyner
- `System.Speech` — TTS (ovozli o'qish)

Boshqa hech nima: PDF/DOCX/Image manipulyatsiya hammasi qo'lda
(ZipArchive + System.Xml.Linq), tashqi OpenXML SDK ishlatilmaydi.

---

# English

# DotMind architecture

This document covers the service map, data flow, and extension points.
If you're new to the project, start with [`README.md`](../README.md) and
[`CLAUDE.md`](../CLAUDE.md).

## High-level diagram

```
┌─────────────────────────────────────────────────────────────────────┐
│  User (mouse / keyboard)                                            │
└──────────────────────────┬──────────────────────────────────────────┘
                           │
┌──────────────────────────▼──────────────────────────────────────────┐
│  Forms/ — UI layer (WinForms)                                       │
│  ShellForm → DashboardPage / OcrProcessingPage / SettingsPage / ... │
└──────────────────────────┬──────────────────────────────────────────┘
                           │ async API
┌──────────────────────────▼──────────────────────────────────────────┐
│  Services/LocalEngine.cs — single facade                            │
│  - UploadDocumentAsync, ListDocumentsAsync                          │
│  - ExtractTextAsync, ExtractLayoutAsync, ProofreadAsync             │
│  - PackageBookAsync, ConvertDocxToBrailleAsync                      │
│  - ExtractTablesAsync, ExtractImagesAsync, ExtractCodesAsync        │
│  - EstimateAsync (token estimates)                                  │
└──────┬──────────────┬─────────────┬─────────────┬───────────────────┘
       │              │             │             │
       ▼              ▼             ▼             ▼
┌──────────┐  ┌──────────────┐  ┌────────┐  ┌──────────────┐
│ Engine/  │  │ Engine/Cloud │  │ Engine │  │ Engine/      │
│ Liblouis │  │ AiClient     │  │ Ocr    │  │ DocxBuilder, │
│ (braille)│  │ Factory      │  │ Service│  │ Reader,      │
│          │  │              │  │        │  │ Packager     │
└────┬─────┘  └──────┬───────┘  └───┬────┘  └──────────────┘
     │               │              │
     ▼               ▼              ▼
┌──────────┐  ┌──────────────┐  ┌─────────────────┐
│ liblouis │  │ Anthropic /  │  │ Tesseract.exe   │
│ .dll     │  │ Gemini /     │  │ → Windows.Media │
│ (native) │  │ OpenAI /     │  │   .Ocr → stub   │
│          │  │ DeepSeek HTTP│  │                 │
└──────────┘  └──────────────┘  └─────────────────┘
```

## Layers (top to bottom)

### 1. UI layer (`Forms/`)

- **ShellForm** — main window, navigates between pages (panel swap, not
  a TabControl).
- **DashboardPage** — dropzone + recent files ListView.
- **OcrProcessingPage** — 3 main + 4 quick-extract buttons, AI selection
  bar, log pane.
- **SettingsPage** — General / AI / Braille tabs, status pills.
- **ExportPage** — send a BRF file to a printer.
- **BrailleTablePickerDialog** — modal that picks a liblouis table
  before the DOCX → braille conversion.

The UI layer **never calls HTTP or disk directly** — everything goes
through `_api: LocalEngine`. Keeps tests easy and the UI thin.

### 2. Facade layer (`Services/LocalEngine.cs`)

One class — the whole API the UI talks to. Its constructor opens
`<exe>/data/` (or creates it on first run), builds every sub-service,
and migrates from the legacy `%LOCALAPPDATA%/DotMind` folder.

Most operations return `Task<T>` and accept an `IProgress<ProgressReport>`
parameter (so the UI can update its progress bar).

### 3. Engine layer (`Engine/`)

Domain logic. No UI dependency (doesn't import `System.Windows.Forms`).
Easy to isolate for tests.

| Sub-folder / file | What it does |
|---|---|
| `Cloud/` | AI provider abstraction (more below) |
| `Liblouis/` | Braille translation (P/Invoke + in-process C# fallback) |
| `BookPackager.cs` | Chapter/section folders, braille text, tactile graphics |
| `DocxReader.cs` | DOCX → `LayoutDocument` (no AI call) |
| `DocxBuilder.cs` | `LayoutDocument` → DBT-ready DOCX |
| `DocxBrailleConverter.cs` | Re-encode DOCX text to braille Unicode (offline) |
| `TableExtractor.cs` | Extract tables to `.xlsx` + `_meaning.txt` |
| `ImageExtractor.cs` | Extract images with optional descriptions |
| `CodeExtractor.cs` | Dump every code block to its own language-extension file |
| `LayoutContext.cs` | Heading lookup + surrounding context (used by extractors) |
| `OcrService.cs` | Tesseract → Windows.Media.Ocr → stub fallback chain |
| `TesseractOcrService.cs` | Shell-out wrapper around `tesseract.exe` |
| `PrintService.cs` | Send BRF/BRL to a Windows printer |

### 4. AI layer (`Engine/Cloud/`)

```
                  AiClientFactory
                        │
     ┌─────┬──────┬───┴───┬────────┬──────┐
     ▼     ▼      ▼       ▼        ▼      ▼
 Anthropic Gemini OpenAI DeepSeek Grok   ...
 Client    Client Client Client   Client

  Each implements IAiClient:
  - ProviderId, DisplayName, IsConfigured
  - Capabilities (Text | Image | Pdf)
  - ModelFor(AiTier)
  - CompleteAsync(content, tier, system, maxTokens, ct)
```

Provider-neutral services that use `IAiClient`:

- **`LayoutService`** — PDF/image → `LayoutDocument` (every page, every
  block type: Heading, Paragraph, Table, Image, Code, Formula)
- **`ProofreadService`** — find mistakes / improvements in text
- **`ImageService`** — describe images (short caption + teaching purpose)
- **`TableService`** — explain a table's meaning/purpose
- **`CodeService`** — explain what a code block does (1-3 sentences)

Each service grabs the right provider via `_factory.For(AiTask.Xxx)` (per
the user's routing).

**Cross-cutting services:**

- **`AiTraceLog`** — every AI request + response gets appended to
  `data/ai-trace/{date}_{task}.md` (debug, audit, token estimates).
- **`AiUsageMonitor`** — per-provider daily request/token count in
  `data/usage.json`. Users can set their own limits. When a limit is
  about to be exceeded, `AiClientFactory.WarningPrompt` pops a UI
  confirmation.
- **`SecretStore`** — `data/secrets.json` (plain JSON, **unencrypted**).
  Per provider: API key, Fast/Smart model names, daily limits.

### 5. Localization (`Localization/`)

- `Strings.Load(dir)` runs at startup; reads `languages/*.ini`.
- `Strings.T(key)` returns the translated string; falls back to another
  language if the key is missing; ultimately returns the raw key.
- New language = new `.ini` file (no code changes).

## Data flow example: "Braille book bundle"

```
User drops a PDF on the dashboard
    ↓
DashboardPage.OnDrop
    → LocalEngine.UploadDocumentAsync(bytes, filename)
    → data/uploads/{guid}.pdf, state.json updated
    ↓
User clicks "Braille book bundle"
    ↓
OcrProcessingPage.PackageBookAsync
    → LocalEngine.ExtractLayoutAsync(docId, progress, ct)
        → LayoutService.ExtractFromPdfAsync(pdfBytes)
            → AiClientFactory.For(AiTask.Layout)
                → AnthropicClient.CompleteAsync(...)  // or Gemini
            → parse JSON → LayoutDocument
        → AiTraceLog appends to data/ai-trace/2026-05-29_layout.md
        → AiUsageMonitor.RecordCall(...)
    → LocalEngine.ProofreadAsync(layout)
        → ProofreadService.ProofreadAsync → fixes
    → LocalEngine.PackageBookAsync(layout)
        → BookPackager.PackageAsync
            → DocxBuilder: DBT-ready .docx
            → folder per chapter, containing:
                - chapter.docx (text)
                - chapter.brl (braille Unicode)
                - images/ (image + _description.txt)
                - tables/ (.xlsx + _meaning.txt)
                - codes/ (.html, .py, ...)
                - tactile/ (BRF tactile graphic)
    ↓
Progress bar advances per step (Plans.cs)
    ↓
Done: explorer.exe opens the output folder
```

## Extension points

### New AI provider
See [`CLAUDE.md` → "Adding a new AI provider"](../CLAUDE.md#adding-a-new-ai-provider-checklist).

TL;DR: implement `IAiClient`, add one line to `AiClientFactory.Create()`,
add an entry to `SecretStore.Defaults`, append the ID to
`KnownProviderIds`. Services don't change.

### New interface language
Create `Localization/Languages/<code>.ini`. That's it — the app picks it
up on next launch.

### New braille table
Drop a `.utb`/`.ctb` into `<exe>/braille-tables/`. `LiblouisService.DiscoverTables()`
finds it automatically.

### New UI button / quick-extract
1. Add a `ProgressAction` enum value and plan in `Services/Progress/Plans.cs`.
2. New `Engine/<Name>Extractor.cs` or reuse an existing one.
3. Public `Extract*Async` method on `Services/LocalEngine.cs`.
4. Button + handler in `Forms/OcrProcessingPage.cs`.
5. Translation keys in all 3 INI files.

### New setting
1. Add the field to `Engine/Cloud/SecretStore.cs` (`AppSecrets` or
   `ProviderSecrets`); `Save()`/`Load()` serializes automatically.
2. UI element in `Forms/SettingsPage.cs` (TextBox / CheckBox / ComboBox).
3. Label translations in all 3 INI files.

## Tests (`DotMind.Tests/`)

| File | What it covers |
|---|---|
| `EndToEndTests.cs` | Full flow: upload → extract → settings (with mocked AI) |
| `LayoutPipelineTests.cs` | Layout JSON parse, code/table/image round-trip |
| `LocalEngineTests.cs` | Facade methods, error handling |
| `LocalizationTests.cs` | INI loading, fallback, escape sequences |
| `DocxReuseTests.cs` | DocxReader → LayoutDocument → DocxBuilder round-trip |
| `Engine/DocxBrailleConverterTests.cs` | DOCX → braille Unicode (4 tests) |
| `Engine/*` | Extractors, AiUsageMonitor |
| `ModelSerializationTests.cs` | Core DTO JSON shape stability |
| `UploadPerformanceTests.cs` | Upload speed (regression guard) |
| `Services/Progress/PlansTests.cs` | Right step list per action |

All offline. AI providers are mocked (no real HTTP).

```powershell
dotnet test desktop/src/DotMind.Tests/DotMind.Tests.csproj
```

## External dependencies

| Component | Source | Required for |
|---|---|---|
| .NET 10 SDK | dotnet.microsoft.com | Build/run |
| liblouis.dll | liblouis.io (optional) | Falls back to in-process C# if missing |
| tesseract.exe | tesseract-ocr.github.io | Optional OCR engine |
| API keys | Provider websites | Only for AI features |

NuGet packages in `DotMind.Desktop.csproj`:
- `Microsoft.Extensions.DependencyInjection` — DI container
- `System.Speech` — TTS

Nothing else: PDF/DOCX/Image manipulation is all hand-rolled (ZipArchive
+ System.Xml.Linq), no external OpenXML SDK in use.
