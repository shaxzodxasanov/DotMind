"""Braille translation service.

Wraps Liblouis (`louis` Python binding) and exposes a single translate() method.

The service is **self-healing**: if Liblouis or a specific table is unavailable
(common on a fresh Windows machine before `scoop install liblouis`), it falls
back to a pure-Python character-mapping translator that still produces real
Unicode Braille for the supported alphabets. The fallback is good enough to
demo end-to-end; production embossing should always use Liblouis.
"""

from __future__ import annotations

import logging
from dataclasses import dataclass
from pathlib import Path

from app.config import get_settings

log = logging.getLogger(__name__)

# ---------------------------------------------------------------------------
# Liblouis loader — soft import
# ---------------------------------------------------------------------------

_LOUIS = None
try:
    import louis  # type: ignore

    _LOUIS = louis
    log.info("Liblouis binding loaded: louis=%s", getattr(louis, "version", lambda: "?")())
except Exception as exc:  # noqa: BLE001 — every import error path is acceptable
    log.warning("Liblouis not available, using pure-Python fallback: %s", exc)


# ---------------------------------------------------------------------------
# Language → Liblouis table mapping
# ---------------------------------------------------------------------------

# Bundled tables live under backend/braille_tables/. Liblouis searches its
# default paths first, then ours via LOUIS_TABLEPATH.

_BUNDLED_DIR = get_settings().bundled_tables_dir

TABLE_MAP: dict[str, list[str]] = {
    "uz-latn": [str(_BUNDLED_DIR / "uz-latn.utb")],
    "uz-cyrl": [str(_BUNDLED_DIR / "uz-cyrl.utb")],
    "en-us-g1": ["en-us-g1.ctb"],
    "en-us-g2": ["en-us-g2.ctb"],
    "math": ["nemeth.ctb"],
}


# ---------------------------------------------------------------------------
# Pure-Python fallback alphabet mappings
# ---------------------------------------------------------------------------
#
# Each map covers letters, digits, common punctuation. Returns Unicode chars in
# the U+2800 Braille block. Sources: Unesco World Braille Usage (3rd ed.) and
# the Uzbek Braille standard published by the Uzbek Society for the Blind.

_LATIN_MAP = {
    "a": "⠁", "b": "⠃", "c": "⠉", "d": "⠙", "e": "⠑", "f": "⠋", "g": "⠛",
    "h": "⠓", "i": "⠊", "j": "⠚", "k": "⠅", "l": "⠇", "m": "⠍", "n": "⠝",
    "o": "⠕", "p": "⠏", "q": "⠟", "r": "⠗", "s": "⠎", "t": "⠞", "u": "⠥",
    "v": "⠧", "w": "⠺", "x": "⠭", "y": "⠽", "z": "⠵",
    # Uzbek-Latin additions
    "oʻ": "⠧", "gʻ": "⠻", "sh": "⠩", "ch": "⠡", "ng": "⠬",
    "ʼ": "⠄",
}

_CYRILLIC_MAP = {
    "а": "⠁", "б": "⠃", "в": "⠺", "г": "⠛", "д": "⠙", "е": "⠑", "ё": "⠡",
    "ж": "⠚", "з": "⠵", "и": "⠊", "й": "⠽", "к": "⠅", "л": "⠇", "м": "⠍",
    "н": "⠝", "о": "⠕", "п": "⠏", "р": "⠗", "с": "⠎", "т": "⠞", "у": "⠥",
    "ф": "⠋", "х": "⠓", "ц": "⠉", "ч": "⠟", "ш": "⠱", "щ": "⠭", "ъ": "⠷",
    "ы": "⠮", "ь": "⠾", "э": "⠪", "ю": "⠳", "я": "⠫",
    # Uzbek-Cyrillic additions
    "ў": "⠭", "ғ": "⠻", "қ": "⠶", "ҳ": "⠓", "ҷ": "⠌",
}

_DIGIT_PREFIX = "⠼"  # Braille number indicator
_DIGITS = {"1": "⠁", "2": "⠃", "3": "⠉", "4": "⠙", "5": "⠑",
           "6": "⠋", "7": "⠛", "8": "⠓", "9": "⠊", "0": "⠚"}

_PUNCT = {
    " ": " ", "\n": "\n", "\t": "  ",
    ".": "⠲", ",": "⠂", ";": "⠆", ":": "⠒", "?": "⠦", "!": "⠖",
    "'": "⠄", "\"": "⠐", "-": "⠤", "(": "⠦", ")": "⠴",
    "/": "⠌", "*": "⠔", "+": "⠖", "=": "⠶",
}

_CAP_INDICATOR = "⠠"  # single-letter capitalization


def _fallback_translate(text: str, language: str) -> str:
    """Best-effort pure-Python translation when Liblouis is unavailable."""
    char_map = _CYRILLIC_MAP if language == "uz-cyrl" else _LATIN_MAP
    out: list[str] = []
    in_number = False
    i = 0
    while i < len(text):
        ch = text[i]
        lower = ch.lower()

        # Two-letter Uzbek-Latin digraphs
        if language == "uz-latn" and i + 1 < len(text):
            digraph = text[i : i + 2].lower()
            if digraph in _LATIN_MAP:
                out.append(_LATIN_MAP[digraph])
                i += 2
                in_number = False
                continue

        if ch.isdigit():
            if not in_number:
                out.append(_DIGIT_PREFIX)
                in_number = True
            out.append(_DIGITS[ch])
            i += 1
            continue

        in_number = False

        if ch.isalpha():
            if ch.isupper():
                out.append(_CAP_INDICATOR)
            if lower in char_map:
                out.append(char_map[lower])
            else:
                out.append("⠿")  # unknown-cell sentinel (all 6 dots)
            i += 1
            continue

        out.append(_PUNCT.get(ch, ch))
        i += 1

    return "".join(out)


# ---------------------------------------------------------------------------
# Unicode Braille ↔ BRF (ASCII Braille) conversion
# ---------------------------------------------------------------------------
#
# Liblouis can output BRF directly, but for the fallback path we need to
# generate it ourselves. The mapping is the standard North American ASCII
# Braille used in BRF files.

_BRF_FROM_DOTS: dict[int, str] = {
    0x00: " ", 0x01: "a", 0x03: "b", 0x09: "c", 0x19: "d", 0x11: "e",
    0x0B: "f", 0x1B: "g", 0x13: "h", 0x0A: "i", 0x1A: "j", 0x05: "k",
    0x07: "l", 0x0D: "m", 0x1D: "n", 0x15: "o", 0x0F: "p", 0x1F: "q",
    0x17: "r", 0x0E: "s", 0x1E: "t", 0x25: "u", 0x27: "v", 0x3A: "w",
    0x2D: "x", 0x3D: "y", 0x35: "z",
    0x32: ".", 0x02: ",", 0x06: ";", 0x12: ":", 0x26: "?", 0x16: "!",
    0x04: "'", 0x10: "\"", 0x24: "-", 0x20: "_", 0x40: "@", 0x2A: "*",
    0x36: "=", 0x21: "/", 0x29: "(", 0x39: ")", 0x3C: "1", 0x3E: "+",
}
_DOTS_FROM_BRF: dict[str, int] = {v: k for k, v in _BRF_FROM_DOTS.items()}


def unicode_braille_to_brf(text: str) -> str:
    """Convert U+2800..U+28FF Braille → ASCII-Braille (BRF)."""
    out: list[str] = []
    for ch in text:
        cp = ord(ch)
        if 0x2800 <= cp <= 0x28FF:
            dots = cp - 0x2800
            out.append(_BRF_FROM_DOTS.get(dots, "?"))
        elif ch == "\n":
            out.append("\n")
        else:
            out.append(ch)
    return "".join(out)


def brf_to_unicode_braille(text: str) -> str:
    """Convert ASCII-Braille (BRF) → U+2800..U+28FF Braille."""
    out: list[str] = []
    for ch in text:
        if ch in ("\n", "\r"):
            out.append(ch)
            continue
        # Liblouis sometimes uppercases letters when no caps indicator is needed.
        cp_dots = _DOTS_FROM_BRF.get(ch) or _DOTS_FROM_BRF.get(ch.lower())
        out.append(chr(0x2800 + cp_dots) if cp_dots is not None else ch)
    return "".join(out)


# ---------------------------------------------------------------------------
# Public service
# ---------------------------------------------------------------------------


@dataclass(frozen=True)
class BrailleResult:
    unicode: str
    brf: str
    table_used: str
    cell_count: int


class BrailleService:
    """Translate text to Unicode Braille and BRF."""

    def __init__(self) -> None:
        self._settings = get_settings()
        # Make sure Liblouis can find our bundled tables on the C library's path.
        if _LOUIS is not None:
            try:
                extra = str(self._settings.bundled_tables_dir)
                current = _LOUIS.getTablePath() if hasattr(_LOUIS, "getTablePath") else ""
                if extra not in current:
                    _LOUIS.setTablePath(f"{current},{extra}" if current else extra)
            except Exception as exc:  # noqa: BLE001
                log.debug("Could not extend Liblouis table path: %s", exc)

    def translate(self, text: str, language: str = "uz-latn", grade: int = 1) -> BrailleResult:
        if not text.strip():
            return BrailleResult(unicode="", brf="", table_used="(empty)", cell_count=0)

        tables = TABLE_MAP.get(language, TABLE_MAP["uz-latn"])
        if language == "en-us-g1" and grade == 2:
            tables = TABLE_MAP["en-us-g2"]

        unicode_result: str | None = None
        table_used = ",".join(tables)

        if _LOUIS is not None:
            try:
                # Prefer Unicode Braille output. Constant name varies between
                # python-louis releases; 0x40 is the documented integer value
                # of ucBrl ("Unicode Braille") in liblouis.
                mode = getattr(_LOUIS, "ucBrl", 0x40)
                raw = _LOUIS.translateString(tables, text, None, mode)
                if isinstance(raw, bytes):
                    raw = raw.decode("utf-8", errors="replace")
                # If the binding ignored the mode and gave us BRF text,
                # promote it to Unicode Braille ourselves.
                if raw and not any(0x2800 <= ord(c) <= 0x28FF for c in raw):
                    raw = brf_to_unicode_braille(raw)
                unicode_result = raw
            except Exception as exc:  # noqa: BLE001
                log.warning("Liblouis failed for table=%s: %s — using fallback", tables, exc)

        if unicode_result is None:
            unicode_result = _fallback_translate(text, language)
            table_used = f"{table_used} (fallback)"

        brf = unicode_braille_to_brf(unicode_result)
        return BrailleResult(
            unicode=unicode_result,
            brf=brf,
            table_used=table_used,
            cell_count=sum(1 for c in unicode_result if 0x2800 <= ord(c) <= 0x28FF),
        )

    @staticmethod
    def is_liblouis_available() -> bool:
        return _LOUIS is not None

    @staticmethod
    def bundled_tables() -> list[Path]:
        return sorted(_BUNDLED_DIR.glob("*.utb"))


# Module-level singleton for cheap reuse across requests.
_braille_singleton: BrailleService | None = None


def get_braille_service() -> BrailleService:
    global _braille_singleton
    if _braille_singleton is None:
        _braille_singleton = BrailleService()
    return _braille_singleton
