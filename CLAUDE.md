> 🇺🇿 [O'zbekcha](#ozbekcha) • 🇬🇧 [English](#english)
>
> Bu fayl AI agentlar (Claude Code, Cursor, va boshqalar) loyihaga
> kirganda **birinchi bo'lib o'qiydigan** yo'riqnoma. Foydalanuvchi
> uchun emas — agentlar uchun.

---

# O'zbekcha

# DotMind — AI agentlar uchun yo'riqnoma

## Foydalanuvchi tili

**Foydalanuvchi o'zbekcha (Latin)da yozadi va o'zbekcha javob kutadi.**
Texnik atamalar ingliz tilida qoladi (commit, build, refactor, API,
DPAPI...). Kod kommentariyalari ham asosan o'zbekcha (Latin).

Java/.NET sinflari, metodlari, fayl nomlari — ingliz tilida (C# konventsiyasi).

## Loyiha holati (qisqacha)

- **.NET 10 WinForms** ish stoli ilovasi (`net10.0-windows`)
- **Portativ**: barcha ma'lumotlar `<exe>/data/`'da; USB'da yuradi
- **5 ta AI provayder**: Anthropic, Gemini, OpenAI, DeepSeek, Grok
- **62 ta xUnit testi**, hammasi oflayn ishlaydi (`dotnet test`)
- **3 ta interfeys tili**: uz, en, ru (`Localization/Languages/*.ini`)
- **450+ liblouis brayl jadvali** ilova bilan keladi

## Build / Run / Test

```powershell
# Build
dotnet build desktop/DotMind.Desktop.sln

# Test (oflayn, 1 soniya)
dotnet test desktop/src/DotMind.Tests/DotMind.Tests.csproj

# Run
dotnet run --project desktop/src/DotMind.Desktop
```

**Build qilishdan oldin: testlarni ishga tushiring.** Testlar tezkor va
deyarli har refactor uchun himoya tarmog'i bo'lib xizmat qiladi.

## Muhim qarorlar va ogohlantirishlar

### 1. `secrets.json` SHIFRSIZ saqlanadi

Foydalanuvchi **portativlikni xavfsizlikdan ustun qo'ydi** — bu uning
ongli tanlovi. DPAPI'ga qaytmang. `secrets.json` plain JSON; eski
`secrets.bin` (DPAPI bilan shifrlangan) bir martalik migratsiya orqali
o'qiladi va keyin o'chiriladi. `SecretStore.cs` ichida bu haqida aniq
izoh bor.

### 2. Default data papkasi `<exe>/data/`

`%LOCALAPPDATA%/DotMind` ga qaytmang. Eski papka mavjud bo'lsa,
`LocalEngine` birinchi ishga tushganda uni `<exe>/data/`'ga ko'chiradi
(`TryMigrateLegacyDataDir`).

### 3. AI marshrutlash — 5 ta vazifa

`AiTask` enum: `Layout`, `Proofread`, `Image`, `Table`, `Code`. Har
biriga foydalanuvchi alohida provayder belgilashi mumkin. Yangi vazifa
qo'shsangiz `TaskRoutes` ham yangilang.

### 4. Liblouis tarjima — `LiblouisService.GetAllTables()`

Brayl jadvallar ro'yxati uchun yagona manba. Picker va Settings ham shu
yerdan o'qiydi. Inline merge qilmang.

### 5. Lokalizatsiya — `Strings.T(key)`

Hech qanday string'ni inline yozmang. Yangi UI matn = INI fayllarga
yangi kalit (uz/en/ru hammasi). `Strings.Load()` ilova boshlanishida
chaqiriladi — agar `languages/` papka bo'sh bo'lsa, ilova ishga tushmaydi.

### 6. Progress UI — `Plans.For(...)`

Har uzoq operatsiya uchun `ProgressPlan` ishlating. Ad-hoc qadam-qadam
xabarlar yozmang — har yangi tugma uchun `Plans.cs` ga 1 ta enum +
plan qo'shing.

## Kommit stili

```
<feat/fix/refactor>: imperative subject under 70 chars

Body explains the WHY, not the WHAT. Reference commit hashes if
related work happened earlier. List touched subsystems if multiple.

Co-Authored-By: Claude Opus 4.7 <noreply@anthropic.com>
```

Misol:
```
Let DOCX-to-braille users pick the Liblouis table per conversion

- New BrailleTablePickerDialog (modal) ...
- ...

Co-Authored-By: Claude Opus 4.7 <noreply@anthropic.com>
```

`git log --oneline` orqali pre-existing stil'ni ko'rib chiqing.

## Tegmaslik kerak fayllar

- `desktop/src/DotMind.Desktop/data/` — runtime artifacts (`.gitignore`'da)
- `desktop/src/DotMind.Desktop/bin/`, `obj/` — build natijasi
- `*.utb`, `*.ctb` — liblouis jadvallari (faqat 2 ta o'zbek `.utb` source'da)
- `secrets.json` — har foydalanuvchining kalitlari

## Foydalanuvchidan so'rashga arziydigan holatlar

- **Yangi tashqi servis qo'shish** (API, kutubxona)
- **Saqlangan ma'lumotlar formatini buzadigan o'zgartirish** (migratsiya plani kerakmi?)
- **UI'ni katta o'zgartirish** (sahifa qayta tashkil, mavjud tugmalarni olib tashlash)
- **Xavfsizlik / portativlik balansi** (DPAPI'ga qaytishni taklif qilmang!)

## Yangi AI provayder qo'shish (checklist)

1. `Engine/Cloud/Providers/<Name>Client.cs` — `IAiClient` implementatsiyasi.
   `CompleteAsync`'da `AiContent` ro'yxatini provayder wire formatiga
   aylantiring. Xatoda `AiApiException(providerId, statusCode, body)` tashlang.
2. `Capabilities` property — qaysi kontent turi qo'llab-quvvatlanadi
   (Text / Image / PDF).
3. `AiClientFactory.Create()` switch'iga 1 qator qo'shing.
4. `SecretStore.cs` ichidagi `Defaults` lug'atiga yangi `providers["<id>"]`
   yozuvi (default Fast/Smart model nomlari).
5. `SecretStore.KnownProviderIds` array'ga ID'ni qo'shing — UI dropdown'lar
   shundan to'ldiriladi.
6. Lokalizatsiya: 3 ta INI faylga `settings.provider.<id>` va
   `.note` kalitlari.
7. `OcrProcessingPage.cs`'dagi provayder kombosi avtomatik yangilanadi
   (KnownProviderIds'dan o'qiydi).
8. `dotnet test` — yashilligini tekshiring.

To'liq misol uchun [`OpenAiClient.cs`](desktop/src/DotMind.Desktop/Engine/Cloud/Providers/OpenAiClient.cs)
ni o'qib chiqing.

## Yangi interfeys tili qo'shish

1. `Localization/Languages/<code>.ini` faylini yarating
   (masalan, `tr.ini`).
2. `[meta] code=tr display=Türkçe` bo'limini yozing.
3. `[strings]` ostida boshqa INI fayldagi har kalitni tarjima qiling.
4. Ilovani qayta ishga tushiring — yangi til Settings → Umumiy →
   "Interfeys tili" dropdown'ida paydo bo'ladi.

INI sintaksisi: `\n` → yangi qator, `\\` → `\`, `;` yoki `#` → izoh.

## Yangi brayl jadvali qo'shish

`<exe>/braille-tables/` ga `.utb` yoki `.ctb` faylni tashlang.
`LiblouisService.DiscoverTables()` avtomatik topadi. Picker'da paydo
bo'ladi. Hech qanday kod o'zgarishi shart emas.

Curated 5 ta (foydalanuvchiga tanish nomlar bilan) `LiblouisService.AvailableTables`
ro'yxatida; o'zgartirish kerak bo'lsa shu yerga 1 qator qo'shing.

## Tez-tez qilinadigan ishlarning manzili

| Vazifa | Fayl |
|---|---|
| Yangi UI tugma | `Forms/OcrProcessingPage.cs` + `Plans.cs` |
| Yangi quick-extract turi | `Engine/<Name>Extractor.cs` + `Plans.cs` + `LocalEngine.Extract*Async` |
| Yangi AI servis | `Engine/Cloud/<Name>Service.cs` (servisni `IAiClient` orqali quring) |
| Yangi sozlama | `Engine/Cloud/SecretStore.cs` (`AppSecrets` / `ProviderSecrets`) + `Forms/SettingsPage.cs` |
| Lokalizatsiya kaliti | `Localization/Languages/*.ini` (3 ta fayl baravar) |
| Progress plan'i | `Services/Progress/Plans.cs` |

## Qo'shimcha hujjatlar

- [`README.md`](README.md) — foydalanuvchi nuqtai nazaridan ilova haqida
- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — servislar grafigi va ma'lumot oqimi
- [`docs/GLOSSARY.md`](docs/GLOSSARY.md) — BRF, BRL, PEF, DBT, contraction, grade...

---

# English

# DotMind — Guide for AI agents

## User language

**The user writes in Uzbek (Latin) and expects Uzbek replies.** Keep
technical terms in English (commit, build, refactor, API, DPAPI...).
Code comments are mostly Uzbek (Latin) too.

Class names, method names, file names — English (C# convention).

## Project state (TL;DR)

- **.NET 10 WinForms** desktop app (`net10.0-windows`)
- **Portable**: all runtime data under `<exe>/data/`; survives USB transit
- **5 AI providers**: Anthropic, Gemini, OpenAI, DeepSeek, Grok
- **62 xUnit tests**, all offline (`dotnet test`)
- **3 UI languages**: uz, en, ru (`Localization/Languages/*.ini`)
- **450+ liblouis braille tables** ship with the app

## Build / Run / Test

```powershell
# Build
dotnet build desktop/DotMind.Desktop.sln

# Test (offline, ~1 second)
dotnet test desktop/src/DotMind.Tests/DotMind.Tests.csproj

# Run
dotnet run --project desktop/src/DotMind.Desktop
```

**Run the tests before you build something new.** They're fast and act as
a safety net for almost any refactor.

## Important decisions and warnings

### 1. `secrets.json` is STORED UNENCRYPTED

The user **explicitly chose portability over security** — this is their
informed call. Do not revert to DPAPI. `secrets.json` is plain JSON; the
old DPAPI `secrets.bin` is read once during migration and then deleted.
`SecretStore.cs` has a clear comment block about this.

### 2. Default data folder is `<exe>/data/`

Do not revert to `%LOCALAPPDATA%/DotMind`. If the old folder exists,
`LocalEngine` copies it to `<exe>/data/` on first run
(`TryMigrateLegacyDataDir`).

### 3. AI routing — 5 tasks

`AiTask` enum: `Layout`, `Proofread`, `Image`, `Table`, `Code`. Each can
be wired to a different provider. If you add a new task, update
`TaskRoutes` too.

### 4. Liblouis translation — `LiblouisService.GetAllTables()`

Single source of truth for the braille-table list. Both the picker and
Settings read from it. Do not merge curated + discovered inline anywhere
else.

### 5. Localization — `Strings.T(key)`

Never inline a UI string. New UI text = new key in all 3 INI files
(uz/en/ru). `Strings.Load()` runs at startup — if `languages/` is empty,
the app refuses to start.

### 6. Progress UI — `Plans.For(...)`

Every long operation gets a `ProgressPlan`. Do not write ad-hoc
step-by-step messages — add an enum + plan to `Plans.cs` for each new
button.

## Commit style

```
<feat/fix/refactor>: imperative subject under 70 chars

Body explains the WHY, not the WHAT. Reference commit hashes if
related work happened earlier. List touched subsystems if multiple.

Co-Authored-By: Claude Opus 4.7 <noreply@anthropic.com>
```

Run `git log --oneline` to see the existing style.

## Files / folders to leave alone

- `desktop/src/DotMind.Desktop/data/` — runtime artifacts (`.gitignore`'d)
- `desktop/src/DotMind.Desktop/bin/`, `obj/` — build output
- `*.utb`, `*.ctb` — liblouis tables (only 2 Uzbek `.utb` files in source)
- `secrets.json` — each user's API keys

## When to ask the user before acting

- **Adding a new external service** (API, library)
- **Anything that breaks saved data format** (do we need a migration plan?)
- **Large UI changes** (page reorg, removing existing buttons)
- **Security / portability tradeoff** (don't propose reverting to DPAPI!)

## Adding a new AI provider (checklist)

1. `Engine/Cloud/Providers/<Name>Client.cs` — implement `IAiClient`. In
   `CompleteAsync`, convert the `AiContent` list into the provider's wire
   format. Throw `AiApiException(providerId, statusCode, body)` on errors.
2. `Capabilities` property — which content types are supported
   (Text / Image / PDF).
3. Add one line to the `AiClientFactory.Create()` switch.
4. Add a `providers["<id>"]` entry to `SecretStore.cs`'s `Defaults`
   (default Fast/Smart model names).
5. Add the ID to `SecretStore.KnownProviderIds` — the UI dropdowns
   populate from this.
6. Localization: add `settings.provider.<id>` and `.note` keys to all 3
   INI files.
7. `OcrProcessingPage.cs`'s provider combo auto-refreshes from
   KnownProviderIds.
8. `dotnet test` — make sure it stays green.

For a full example, read
[`OpenAiClient.cs`](desktop/src/DotMind.Desktop/Engine/Cloud/Providers/OpenAiClient.cs).

## Adding a new interface language

1. Create `Localization/Languages/<code>.ini` (e.g. `tr.ini`).
2. Write the `[meta] code=tr display=Türkçe` section.
3. Under `[strings]`, translate every key from another INI file.
4. Restart the app — the new language appears in Settings → General →
   "Interface language".

INI syntax: `\n` → newline, `\\` → `\`, lines starting with `;` or `#`
are comments.

## Adding a new braille table

Drop the `.utb` or `.ctb` file into `<exe>/braille-tables/`.
`LiblouisService.DiscoverTables()` finds it automatically. It appears in
the picker. No code changes required.

The curated top-5 (with friendly names) live in
`LiblouisService.AvailableTables`; add a line there if you want a
prettier display name for a specific table.

## Where to look for common changes

| Task | File |
|---|---|
| New UI button | `Forms/OcrProcessingPage.cs` + `Plans.cs` |
| New quick-extract type | `Engine/<Name>Extractor.cs` + `Plans.cs` + `LocalEngine.Extract*Async` |
| New AI service | `Engine/Cloud/<Name>Service.cs` (build it on top of `IAiClient`) |
| New setting | `Engine/Cloud/SecretStore.cs` (`AppSecrets` / `ProviderSecrets`) + `Forms/SettingsPage.cs` |
| Localization key | `Localization/Languages/*.ini` (all 3 in lockstep) |
| Progress plan | `Services/Progress/Plans.cs` |

## Further reading

- [`README.md`](README.md) — user-facing overview
- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — service map and data flow
- [`docs/GLOSSARY.md`](docs/GLOSSARY.md) — BRF, BRL, PEF, DBT, contraction, grade...
