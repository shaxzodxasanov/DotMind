> 🇺🇿 [O'zbekcha](#ozbekcha) • 🇬🇧 [English](#english)

---

# O'zbekcha

# DotMind

**Ko'zi ojizlar uchun Brayl yordamchi** — PDF, DOCX va rasm fayllarni Brayl
Unicode hujjati, embosserga jo'natiladigan BRF fayli yoki bob-bob qilib
joylangan papkaga aylantiruvchi ish stoli ilovasi. Hech qanday backend yo'q
— hammasi shu kompyuterda ishlaydi. To'liq **portativ**: USB flesh kartaga
oling, har qanday Windows mashinada ishlaydi.

## Tezkor boshlash

```powershell
# Kerakli: Windows + .NET 10 SDK
cd desktop
dotnet build
dotnet run --project src\DotMind.Desktop
```

Yoki `desktop\DotMind.Desktop.sln` ni Visual Studio / Rider'da ochib **F5**.

Birinchi ishga tushganda:
1. **Sozlamalar → AI** — kamida bitta provayder kalitini yozing (Anthropic,
   Google Gemini, OpenAI, DeepSeek yoki Grok). Birortasi ham bo'lmasa, faqat
   lokal funksiyalar ishlaydi (Tesseract OCR, DOCX → Brayl Unicode).
2. **Sozlamalar → Brayl** — ixtiyoriy: tizimda alohida liblouis o'rnatgan
   bo'lsangiz, papka yo'lini ko'rsating. Bo'lmasa, ilova bilan keladigan
   o'rnatma ishlatiladi (`<exe>/braille-tables/`).
3. **Bosh sahifa** — fayl tortib tushiring yoki **Ctrl+O** bilan tanlang.

## Asosiy imkoniyatlar

| Tugma | Nima qiladi | AI kerakmi |
|---|---|---|
| 📝 **Matnni ajratish** | PDF/DOCX/rasmdan matn olib chiqadi | Skanerlangan PDF/rasm uchun ha |
| 📘 **Word'ga aylantirish** | Tuzilmali DOCX yaratadi (sarlavhalar, jadvallar, rasmlar) | Ha (Layout vazifasi) |
| ⠿ **Brayl kitob to'plami** | Bob/bo'lim papkalari, brayl matn, rasm tasvirlari, tactile grafika | Ha (Layout + Proofread + Image) |
| 📊 Jadvallarni ajratish | Har jadval uchun `.xlsx` + `_meaning.txt` | Tushuntirish uchun ixtiyoriy |
| 🖼 Rasmlarni ajratish | Har rasm uchun original fayl + `_description.txt` | Tasvir uchun ixtiyoriy |
| 💻 Kodlarni ajratish | HTML/JS/Python/SQL kodlarni alohida `.html`/`.py`/... fayllarga | Tushuntirish uchun ixtiyoriy |
| ⠿ DOCX → Brayl Unicode | DOCX matnini brayl Unicode'ga o'giradi, formatlash saqlanadi | **Yo'q (oflayn)** |

## Portativlik

Barcha ma'lumotlar `<exe>/data/` papkasiga yoziladi:

```
DotMind.exe
data/
├── secrets.json              ← API kalitlar (oddiy JSON — ESLATMA pastda)
├── state.json                ← hujjatlar ro'yxati
├── uploads/                  ← yuklangan PDF/DOCX/rasmlar
├── exports/                  ← yaratilgan DOCX/BRF/papkalar
├── ai-trace/2026-05-29_*.md  ← har AI so'rovi va javobi
├── usage.json                ← kunlik AI so'rov hisobi
└── log/                      ← ilova log fayli
languages/                    ← interfeys tili .ini fayllari
braille-tables/               ← liblouis .utb/.ctb jadvallari
```

> ⚠️ **Xavfsizlik eslatmasi:** `secrets.json` **shifrlanmagan**. USB flesh
> kartani yo'qotsangiz, topgan har kim API kalitlarni ko'ra oladi.
> Portativlikka qarshi xavfsizlik tanlovi: foydalanuvchi shu xulosaga
> kelgan (qarang: `CLAUDE.md`).

## Loyiha tuzilishi

```
desktop/
├── DotMind.Desktop.sln
└── src/
    ├── DotMind.Core/               umumiy DTO modellar (Document, LayoutBlock, ...)
    ├── DotMind.Desktop/            WinForms ilova
    │   ├── Engine/
    │   │   ├── Cloud/              AI provayderlar abstraksiyasi
    │   │   │   ├── IAiClient.cs    har provayder amalga oshiradigan interfeys
    │   │   │   ├── Providers/      Anthropic, Gemini, OpenAI, DeepSeek, Grok
    │   │   │   ├── AiTraceLog      har AI so'rovi/javobi .md faylga
    │   │   │   ├── AiUsageMonitor  kunlik token/so'rov hisobi
    │   │   │   ├── LayoutService   PDF/rasm → LayoutDocument
    │   │   │   ├── ProofreadService imlo/grammatik tekshiruv
    │   │   │   ├── ImageService    rasm tasvirlash
    │   │   │   ├── TableService    jadval ma'nosini tushuntirish
    │   │   │   └── CodeService     kod bloklarini tushuntirish
    │   │   ├── Liblouis/           brayl tarjima (native DLL + C# fallback)
    │   │   ├── BookPackager        bob/bo'lim papkalarini tuzish
    │   │   ├── DocxBuilder         DBT-ga tayyor DOCX yozish
    │   │   ├── DocxBrailleConverter DOCX → brayl Unicode DOCX (oflayn)
    │   │   ├── TableExtractor      jadvallarni .xlsx + _meaning.txt qilib ajratish
    │   │   ├── ImageExtractor      rasmlarni description bilan
    │   │   ├── CodeExtractor       kod bloklarini fayllarga
    │   │   ├── TesseractOcrService tesseract.exe shell-out wrapper
    │   │   ├── OcrService          Tesseract → Windows.Media.Ocr → stub
    │   │   └── PrintService        BRF faylini Windows printerga
    │   ├── Forms/                  UI sahifalari (Dashboard, OCR, Settings, …)
    │   ├── Services/
    │   │   ├── LocalEngine.cs      barcha servislarni jamlovchi fasad
    │   │   ├── AppStateService.cs  ochilgan hujjat, sahifa holati
    │   │   └── Progress/           progress bar plan'lari
    │   └── Localization/
    │       ├── Strings.cs          T(key) lookup
    │       ├── IniReader.cs        oddiy .ini parser
    │       └── Languages/uz.ini en.ini ru.ini
    └── DotMind.Tests/              xUnit testlari (62 ta, lokal — internet kerak emas)
```

## AI provayderlar

| Provayder | Matn | Rasm | PDF | Kunlik bepul |
|---|---|---|---|---|
| **Anthropic Claude** | ✓ | ✓ | ✓ | — (pulli) |
| **Google Gemini** | ✓ | ✓ | ✓ | **bepul tier (Flash)** |
| **OpenAI ChatGPT** | ✓ | ✓ | ✗ | — (pulli) |
| **DeepSeek** | ✓ | ✗ | ✗ | — (pulli) |
| **xAI Grok** | ✓ | ✓ | ✗ | — (pulli) |

5 ta vazifa har biriga alohida provayder belgilanadi (Settings → AI →
Vazifa marshrutlash): **Layout** (hujjat tuzilmasi), **Proofread**
(tekshiruv), **Image** (rasm), **Table** (jadval), **Code** (kod). Bitta
loyihada Gemini Flash (bepul) bilan layout, Claude Opus bilan rasm
tasvirlash aralash ishlash mumkin.

## Lokal funksiyalar (internet kerak emas)

- **Tesseract OCR** — `<exe>/tesseract/tesseract.exe` joylasangiz, OCR
  Anthropic/Gemini vision o'rniga Tesseract orqali ishlaydi.
- **Liblouis brayl tarjima** — `<exe>/braille-tables/` da 450+ til mavjud.
- **DOCX → Brayl Unicode** — AI'siz, hujjat tuzilmasi (sarlavha, jadval,
  alignment, footnote) saqlanadi, matn brayl Unicode'ga o'tadi.
- **Windows.Media.Ocr** — Tesseract topilmasa, fallback.

## Test va build

```powershell
dotnet build desktop/DotMind.Desktop.sln                       # 5-10 soniya
dotnet test desktop/src/DotMind.Tests/DotMind.Tests.csproj     # 62 test, ~1 soniya
```

Test'lar **butunlay oflayn** — hech qanday API kalit yoki internet kerak
emas. AI provayderlar mock orqali sinaladi.

## Kengaytirish

- Yangi AI provayder → `CLAUDE.md` ichidagi "Adding a new AI provider" bo'limi.
- Yangi til (interfeys) → `Localization/Languages/*.ini` ga yangi fayl qo'shing
  (masalan, `tr.ini`); ilova qayta ishga tushganda avtomatik chiqadi.
- Yangi brayl jadvali → `.utb`/`.ctb` faylni `<exe>/braille-tables/` ga
  tashlang; picker uni o'zi topadi.

To'liq arxitektura xaritasi va kengaytirish nuqtalari uchun:
[`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

Domain atamalari (BRF, BRL, PEF, DBT, contraction, grade...):
[`docs/GLOSSARY.md`](docs/GLOSSARY.md).

## Litsenziya

GPLv3 — DotMind. To'liq matn: [`LICENSE`](LICENSE).
Liblouis alohida DLL sifatida keladi (LGPLv2.1).

---

# English

# DotMind

**Braille assistant for the blind** — a desktop app that turns PDF, DOCX,
and image files into braille Unicode documents, BRF files ready for an
embosser, or chapter-folder packages. No backend — everything runs on this
machine. Fully **portable**: drop it on a USB stick, run on any Windows box.

## Quick start

```powershell
# Requires: Windows + .NET 10 SDK
cd desktop
dotnet build
dotnet run --project src\DotMind.Desktop
```

Or open `desktop\DotMind.Desktop.sln` in Visual Studio / Rider and press
**F5**.

First run:
1. **Settings → AI** — paste at least one provider key (Anthropic, Google
   Gemini, OpenAI, DeepSeek, or Grok). With none configured, only local
   features work (Tesseract OCR, DOCX → braille Unicode).
2. **Settings → Braille** — optional: if you have a system-wide liblouis
   install, point Settings at its folder. Otherwise the bundled tables
   under `<exe>/braille-tables/` are used.
3. **Dashboard** — drag a file onto the dropzone or press **Ctrl+O**.

## Main features

| Button | What it does | Needs AI? |
|---|---|---|
| 📝 **Extract text** | Pulls plain text from PDF/DOCX/image | Yes for scanned PDF/image |
| 📘 **Convert to Word** | Builds a structured DOCX (headings, tables, images) | Yes (Layout task) |
| ⠿ **Braille book bundle** | Chapter/section folders, braille text, image descriptions, tactile graphics | Yes (Layout + Proofread + Image) |
| 📊 Extract tables | `.xlsx` + `_meaning.txt` per table | Optional for AI explanation |
| 🖼 Extract images | Original bytes + `_description.txt` per image | Optional for AI description |
| 💻 Extract code | HTML/JS/Python/SQL blocks dumped as runnable source files | Optional for AI explanation |
| ⠿ DOCX → braille Unicode | Re-encodes a DOCX's text into braille Unicode, formatting preserved | **No (offline)** |

## Portability

All runtime data lives under `<exe>/data/`:

```
DotMind.exe
data/
├── secrets.json              ← API keys (plain JSON — see warning below)
├── state.json                ← document index
├── uploads/                  ← uploaded PDFs/DOCXs/images
├── exports/                  ← generated DOCXs/BRFs/bundles
├── ai-trace/2026-05-29_*.md  ← every AI request + response
├── usage.json                ← daily AI request count
└── log/                      ← app log
languages/                    ← .ini interface translations
braille-tables/               ← liblouis .utb/.ctb tables
```

> ⚠️ **Security note:** `secrets.json` is **unencrypted**. Lose the USB
> stick and anyone who finds it can read your API keys. Portability vs.
> security tradeoff the user explicitly chose (see `CLAUDE.md`).

## AI providers

| Provider | Text | Image | PDF | Free tier |
|---|---|---|---|---|
| **Anthropic Claude** | ✓ | ✓ | ✓ | — (paid) |
| **Google Gemini** | ✓ | ✓ | ✓ | **free tier (Flash)** |
| **OpenAI ChatGPT** | ✓ | ✓ | ✗ | — (paid) |
| **DeepSeek** | ✓ | ✗ | ✗ | — (paid) |
| **xAI Grok** | ✓ | ✓ | ✗ | — (paid) |

Each of 5 tasks gets its own provider (Settings → AI → Task routing):
**Layout** (document structure), **Proofread** (review), **Image** (image
description), **Table** (table explanation), **Code** (code explanation).
You can run layout on free Gemini Flash and image description on Claude
Opus in the same project.

## Local-only features (no internet needed)

- **Tesseract OCR** — drop `<exe>/tesseract/tesseract.exe` and OCR runs
  through Tesseract instead of Anthropic/Gemini vision.
- **Liblouis braille translation** — 450+ languages shipped under
  `<exe>/braille-tables/`.
- **DOCX → braille Unicode** — no AI; preserves document structure
  (headings, tables, alignment, footnotes), replaces text with braille
  Unicode.
- **Windows.Media.Ocr** — fallback when Tesseract is missing.

## Test and build

```powershell
dotnet build desktop/DotMind.Desktop.sln                       # 5-10 seconds
dotnet test desktop/src/DotMind.Tests/DotMind.Tests.csproj     # 62 tests, ~1 second
```

Tests run **entirely offline** — no API keys or internet required. AI
providers are mocked.

## Extending

- New AI provider → see "Adding a new AI provider" in `CLAUDE.md`.
- New interface language → drop a `.ini` file into
  `Localization/Languages/` (e.g. `tr.ini`); it shows up next launch.
- New braille table → drop the `.utb`/`.ctb` into `<exe>/braille-tables/`;
  the picker auto-discovers it.

Full architecture map and extension points:
[`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

Domain terms (BRF, BRL, PEF, DBT, contraction, grade...):
[`docs/GLOSSARY.md`](docs/GLOSSARY.md).

## License

GPLv3 — DotMind. Full text: [`LICENSE`](LICENSE).
Liblouis ships as a separate DLL (LGPLv2.1).
