# DotMind Glossary / Atamalar lug'ati

Brayl, hujjat tarjima va loyiha-spetsifik atamalar. Har birining
o'zbekcha va inglizcha qisqa ta'rifi.

> 🇺🇿 O'zbekcha tomonidan boshlanadi, har bir atamadan keyin 🇬🇧 English.

---

## Brayl tizimi atamalari / Braille system terms

### Brayl (Braille)
- 🇺🇿 Ko'zi ojizlar uchun mo'ljallangan yozuv tizimi. Har belgi 6 yoki 8
  nuqtadan iborat kataklarni ko'tarib qo'yish orqali yoziladi.
- 🇬🇧 The writing system for blind readers. Each symbol is a 6- or 8-dot
  raised pattern in a single cell.

### Cell / Katak
- 🇺🇿 Bitta brayl belgisi — 2 ustun × 3 qator (jami 6 nuqta) yoki 2 × 4
  (8 nuqta) tartibda joylashgan. Unicode'da `U+2800..U+28FF` oralig'i.
- 🇬🇧 One braille symbol — a 2-column × 3-row (6-dot) or 2 × 4 (8-dot)
  pattern. Unicode range `U+2800..U+28FF`.

### Grade 1 (G1) / 1-daraja
- 🇺🇿 Har harf alohida — qisqartmalarsiz brayl. O'qishni endi boshlovchilar
  uchun.
- 🇬🇧 Letter-for-letter braille — no contractions. For beginners.

### Grade 2 (G2) / 2-daraja
- 🇺🇿 Qisqartmali brayl. "and", "the", "ing" kabi keng tarqalgan
  ketma-ketliklar bitta katakga siqiladi. Tezkor o'qish/yozish uchun.
- 🇬🇧 Contracted braille. Common letter sequences ("and", "the", "ing")
  are compressed into single cells. Faster reading/writing.

### Contraction / Qisqartma
- 🇺🇿 Bir nechta harf yoki butun so'zni 1-2 katakda ifoda etish.
  Misol: "and" → ⠯, "the" → ⠮.
- 🇬🇧 A multi-letter or whole-word abbreviation packed into 1-2 cells.
  E.g. "and" → ⠯, "the" → ⠮.

### Tactile graphic / Tactile grafika
- 🇺🇿 Nuqtali matritsa ko'rinishidagi rasm — embosserda bosib chiqarilganda
  qo'l bilan his qilinadi. DotMind ularni alohida BRF fayllar ko'rinishida
  saqlaydi.
- 🇬🇧 An image rendered as a dot matrix — embossed for tactile reading.
  DotMind writes them as separate BRF files.

### Embosser
- 🇺🇿 Brayl printeri — qog'ozga nuqtalarni ko'tarib bosadi (oddiy printer
  emas, mexanik bolg'achalar ishlaydi).
- 🇬🇧 A braille printer — physically raises dots on paper (not ink-based;
  uses mechanical pins).

---

## Fayl formatlari / File formats

### BRF
- 🇺🇿 **B**raille **R**eady **F**ormat — ASCII brayl. Har belgi standart
  ASCII jadvalining yuqori yarmida (NABCC) joylashgan. Embosserlarga
  jo'natiladigan eng keng tarqalgan format.
- 🇬🇧 **B**raille **R**eady **F**ormat — ASCII braille. Each character
  maps to the upper half of ASCII (NABCC). The most common format for
  embosser-bound files.

### BRL
- 🇺🇿 Eski / standart bo'lmagan ASCII brayl varianti. BRF'ning oddiyroq
  versiyasi.
- 🇬🇧 Older / non-standard ASCII braille variant. Simpler than BRF.

### PEF
- 🇺🇿 **P**ortable **E**mbosser **F**ormat — XML asosida, har sahifani
  alohida saqlaydigan zamonaviy format. Hozircha DotMind buni qo'llab-quvvatlamaydi.
- 🇬🇧 **P**ortable **E**mbosser **F**ormat — XML-based modern format
  with per-page metadata. Not yet supported by DotMind.

### DBT
- 🇺🇿 **D**uxbury **B**raille **T**ranslator — kommersiya brayl tarjimon
  dasturi. DotMind'ning DOCX export'lari "DBT-ready" — DBT ularni ochib
  brayl'ga aylantira oladi.
- 🇬🇧 **D**uxbury **B**raille **T**ranslator — commercial braille
  translation software. DotMind's DOCX exports are "DBT-ready" — DBT can
  open and translate them.

### DOCX
- 🇺🇿 Microsoft Word formati. Ichida ZIP arxiv, har bo'lim alohida XML.
  DotMind hand-roll bilan ishlaydi (`DocxBuilder.cs`, `DocxReader.cs`,
  `DocxBrailleConverter.cs`).
- 🇬🇧 Microsoft Word format. A ZIP archive with per-section XML inside.
  DotMind manipulates it hand-rolled (`DocxBuilder.cs`, `DocxReader.cs`,
  `DocxBrailleConverter.cs`).

### .utb / .ctb
- 🇺🇿 Liblouis brayl jadval fayllari. `.utb` — Unicode jadval, `.ctb` —
  Computer Braille jadval. Har biri muayyan til/grade uchun harf-katak
  xaritasi.
- 🇬🇧 Liblouis braille table files. `.utb` for Unicode tables, `.ctb` for
  Computer Braille. Each is a character-to-cell map for a specific
  language/grade.

### .uti / .cti
- 🇺🇿 Boshqa jadvallar ichidan `include` qilinadigan yordamchi fayllar.
  Alohida ishlatib bo'lmaydi. DotMind picker'i ularni o'tkazib yuboradi.
- 🇬🇧 Helper files meant to be `include`d from other tables. Not
  standalone. DotMind's picker skips them.

---

## Hujjat ishlov berish atamalari / Document processing terms

### Layout (Hujjat tuzilmasi)
- 🇺🇿 Hujjatning tarkibiy tashkili: qaysi sahifada qaysi sarlavha, paragraf,
  jadval, rasm, kod bloki bor. AI orqali PDF/rasmdan tuzilmali JSON sifatida
  olinadi (`LayoutDocument`).
- 🇬🇧 The structural organization of a document: which page has which
  heading, paragraph, table, image, or code block. Extracted from PDF/image
  by AI as a structured JSON (`LayoutDocument`).

### Block
- 🇺🇿 Layout'dagi bitta tuzilma birligi — Heading1/2/3, Paragraph, Table,
  Image, Code, Formula, Caption, ListItem, PageBreak.
- 🇬🇧 A single structural unit in a layout — Heading1/2/3, Paragraph,
  Table, Image, Code, Formula, Caption, ListItem, PageBreak.

### Proofread / Tekshiruv
- 🇺🇿 Matn ichidagi imloviy, grammatik yoki kontekstual xatolarni topib,
  taklif berish. AI orqali. Foydalanuvchi avtomatik qabul yoki qo'l bilan
  ko'rib chiqishi mumkin.
- 🇬🇧 Find spelling, grammar, or context mistakes in text and suggest
  fixes. AI-driven. The user can auto-accept or review manually.

### Image description / Rasm tasvirlash
- 🇺🇿 Rasm uchun matnli ta'rif: qisqa nomi, ta'lim maqsadi, asosiy
  elementlari, ranglari, kayfiyati. AI orqali. Ko'zi ojiz o'quvchi rasmni
  "ko'rishi" uchun.
- 🇬🇧 A textual description of an image: short caption, teaching purpose,
  main elements, colors, mood. AI-driven. Lets a blind reader "see" the
  image.

### Tactile graphic (DotMind kontekstida)
- 🇺🇿 Asl rasmga asoslangan nuqtali matritsa — embosserda bosib chiqarish
  uchun. BookPackager har rasmni shu shaklda ham yaratadi.
- 🇬🇧 A dot-matrix derivation of an original image — for embossing.
  BookPackager generates one per source image.

---

## DotMind-spetsifik atamalar / DotMind-specific terms

### LocalEngine
- 🇺🇿 Barcha servislarni jamlovchi yagona fasad sinf. UI faqat shu sinf
  bilan gaplashadi. (`Services/LocalEngine.cs`)
- 🇬🇧 The single-facade class that aggregates every service. The UI only
  ever talks to this. (`Services/LocalEngine.cs`)

### AiTask
- 🇺🇿 AI vazifa turi: `Layout`, `Proofread`, `Image`, `Table`, `Code`.
  Har biri uchun foydalanuvchi alohida provayder belgilashi mumkin.
- 🇬🇧 AI task type: `Layout`, `Proofread`, `Image`, `Table`, `Code`. The
  user can route each to a different provider.

### AiTier (Fast / Smart)
- 🇺🇿 Provayder ichidagi model tanlovi: Fast — arzon va tez (gemini-flash,
  claude-sonnet, gpt-4o-mini), Smart — kuchli (gemini-pro, claude-opus,
  gpt-4o). Servis vazifaga qarab birini tanlaydi.
- 🇬🇧 Per-provider model tier: Fast — cheap and quick (gemini-flash,
  claude-sonnet, gpt-4o-mini); Smart — high-quality (gemini-pro,
  claude-opus, gpt-4o). The service picks one based on the task.

### TaskRoute
- 🇺🇿 Foydalanuvchi sozlamalaridagi xarita: vazifa → provayder ID.
  `SecretStore`'da saqlanadi.
- 🇬🇧 The user-configured map from task → provider ID. Stored in
  `SecretStore`.

### Trace log
- 🇺🇿 Har AI so'rovi va javobi yoziladigan markdown fayl
  (`data/ai-trace/{kun}_{task}.md`). Debug, audit, va token sarfini baholash
  uchun.
- 🇬🇧 A markdown file recording every AI request and response
  (`data/ai-trace/{date}_{task}.md`). For debugging, auditing, and token
  spend estimation.

### Usage monitor
- 🇺🇿 Provayder bo'yicha kunlik so'rov/token hisobi (`data/usage.json`).
  Foydalanuvchi limit qo'yishi mumkin; limit yetmasa modal ogohlantirish.
- 🇬🇧 Per-provider daily request/token counter (`data/usage.json`). The
  user can set caps; the app pops a modal warning before crossing one.

### Capabilities
- 🇺🇿 Provayder qaysi kontent turini qabul qiladi: `Text`, `Image`, `Pdf`.
  Flags enum. Servislar AI chaqirig'idan oldin tekshiradi.
- 🇬🇧 Which content types a provider accepts: `Text`, `Image`, `Pdf`. A
  flags enum. Services check it before each call.

### Quick extract (Tezkor ajratish)
- 🇺🇿 Foydalanuvchi to'liq paket o'rniga faqat kerakli narsani ajratib
  oladigan tugmalar: jadvallar, rasmlar, kodlar, DOCX → brayl unicode.
- 🇬🇧 Buttons that pull just one slice of content (tables, images, code
  blocks, DOCX-to-braille) instead of the full bundle.

### Plan (Progress plan)
- 🇺🇿 Operatsiya qadamlarining nomi va og'irligi. `Services/Progress/Plans.cs`
  da har action uchun aniqlangan. Progress bar shu plan'ga muvofiq harakat
  qiladi.
- 🇬🇧 Named, weighted steps for an operation. Defined per action in
  `Services/Progress/Plans.cs`. The progress bar advances along the plan.

### Status pill
- 🇺🇿 Settings sahifasining tepasidagi 3 ta rangli yorliq: AI, OCR, Brayl
  motorlari mavjudligini bir nazardan ko'rsatadi. Yashil — ishlayapti,
  sariq — fallback.
- 🇬🇧 Three colored chips at the top of the Settings page: AI, OCR,
  Braille engine availability at a glance. Green — live, amber —
  fallback.

---

## Tashqi tizimlar / External systems

### Liblouis
- 🇺🇿 Ochiq manba brayl tarjimon kutubxonasi. C tilida yozilgan, P/Invoke
  orqali chaqiriladi. DotMind'da ixtiyoriy — mavjud bo'lmasa, ichki C#
  fallback ishlaydi (`Engine/BrailleService.cs`).
- 🇬🇧 Open-source braille translation library written in C, called via
  P/Invoke. Optional in DotMind — falls back to an in-process C# engine
  (`Engine/BrailleService.cs`) when missing.

### Tesseract
- 🇺🇿 Google'ning ochiq manba OCR motori. DotMind'da `tesseract.exe`'ga
  shell-out qilib ishlatiladi (NuGet bog'liqligi yo'q —
  portativlik uchun).
- 🇬🇧 Google's open-source OCR engine. DotMind shells out to
  `tesseract.exe` (no NuGet native dependency — for portability).

### NABCC
- 🇺🇿 **N**orth **A**merican **B**raille **C**omputer **C**ode — har
  brayl katakni ASCII belgisiga bog'lovchi standart xarita. BRF fayllar
  shu xaritadan foydalanadi.
- 🇬🇧 **N**orth **A**merican **B**raille **C**omputer **C**ode — the
  standard ASCII↔braille cell mapping that BRF files use.

### DPAPI
- 🇺🇿 **D**ata **P**rotection **API** — Windows'ning per-foydalanuvchi
  shifrlash mexanizmi. DotMind eski versiyalarida `secrets.bin` shu bilan
  shifrlangan edi; **endi ishlatilmaydi** (portativlik uchun olib tashlandi).
- 🇬🇧 **D**ata **P**rotection **API** — Windows' per-user encryption
  mechanism. Older DotMind versions encrypted `secrets.bin` with it;
  **no longer used** (removed for portability).

### LGPL
- 🇺🇿 **L**esser **G**eneral **P**ublic **L**icense — Liblouis litsenziyasi.
  DotMind uni alohida DLL sifatida ishlatadi, manba kod aralashtirilmaydi.
- 🇬🇧 **L**esser **G**eneral **P**ublic **L**icense — Liblouis is
  distributed under it. DotMind uses it as a separate DLL, not linked at
  source level.
