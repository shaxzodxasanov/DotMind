# DotMind

**Ko'zi ojizlar uchun braille uchun yordamchi** — PDF, DOCX, rasm va jadvallarni
o'zbek braille (lotin + kirill), ingliz braille va matematik braille'ga aylantiruvchi
ish stoli ilovasi. To'liq lokal ishlaydi; AI va vision uchun Claude API
foydalaniladi.

## Asosiy imkoniyatlar

1. **PDF / DOCX → Word** — sarlavhalar, abzatslar, jadvallar va rasmlar saqlangan
   holda matn ajratib olinadi (Claude vision orqali).
2. **Imloviy / grammatik / matematik tekshiruv** — Claude API yordamida xato
   topish va to'g'rilash. Avtomatik yoki tasdiqlash rejimi.
3. **Rasm tasvirlash** — har bir rasm uchun matn ta'rif (DOCX + braille) va
   tactile (nuqtali) grafika ayrim fayl. Bob/bo'lim raqami bo'yicha papka tuzilishi.
4. **Jadvallar → matn** — semantik ma'nosi saqlangan linear ko'rinish.
5. **Braille tarjima** — liblouis (mavjud bo'lsa) yoki ichki C# engine. Lotin G1,
   kirill, ingliz G1/G2, va matematik (rus tables) tillarni qo'llab-quvvatlaydi.
6. **Eksport** — DOCX, PDF, BRF, BRL, PEF, MP3 (TTS) va Windows printerga
   to'g'ridan-to'g'ri yuborish.

## Texnologik to'plam

- **.NET 10 Windows Forms** — ish stoli ilovasi
- **liblouis** (ixtiyoriy native DLL) — asosiy braille tarjimon
- **Claude API** — OCR, layout, imlo tekshiruv, rasm tushunish (Sonnet + Opus
  smart routing)
- **Windows OCR + minimal PDF text** — offline fallback
- **DPAPI** — API kalit shifrlash (`%LOCALAPPDATA%/DotMind/secrets.bin`)

## Tezkor boshlash

```powershell
cd desktop
dotnet restore
dotnet build
dotnet run --project src\DotMind.Desktop
```

Yoki `desktop\DotMind.Desktop.sln` ni Visual Studio / Rider'da ochib F5.

## Sozlash

Ilova ichidan **Settings** sahifasiga o'tib:

| Maydon | Tavsif |
|---|---|
| Claude API key | `sk-ant-...` ko'rinishidagi kalit. DPAPI bilan shifrlangan saqlanadi. |
| Liblouis folder | `liblouis.dll` va `tables/` joylashgan papka. Bo'sh qoldirsangiz C# engine ishlatiladi. |
| Offline Mode | Yoqilsa, Claude chaqirilmaydi — faqat lokal engine'lar. |

## Loyiha tuzilishi

```
desktop/
└── src/
    ├── DotMind.Desktop/      WinForms ilova
    │   ├── Engine/           OCR, Braille, AI, Export, TTS servislari
    │   │   ├── Cloud/        Claude API client, DPAPI secret store
    │   │   └── Liblouis/     P/Invoke wrapper + UZ tables
    │   ├── Forms/            UI sahifalari (Dashboard, OCR, Settings, …)
    │   └── Services/         LocalEngine — barcha servislarni jamlaydi
    ├── DotMind.Core/         umumiy DTO'lar
    └── DotMind.Tests/        xUnit testlar
```

## Braille jadvallar

| Til | Manba |
|---|---|
| O'zbek lotin G1 | `uz-latn-g1.utb` (loyihada) — harflar bizniki, qolgani `ru-litbrl.uti` |
| O'zbek kirill | `uz-cyrl.utb` (loyihada) — `ru-litbrl.utb` ustiga 5 ta o'zbek harfi |
| Ingliz G1 | `en-us-g1.ctb` (liblouis bilan keladi) |
| Ingliz G2 | `en-us-g2.ctb` |
| Matematika | `ru-math.ctb` (rus matematik) |

Matematik formulalar, ilmiy belgilar va punktuatsiya rus jadvallaridan olinadi —
ushbu konventsiyalar o'quvchilarga allaqachon tanish.

## Litsenziya

Mulkiy — DotMind. Liblouis LGPLv2.1.
