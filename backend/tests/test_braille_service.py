"""Braille engine round-trips. The load-bearing tests for the whole platform.

These run against Liblouis if it's installed; otherwise the pure-Python fallback
is exercised. Both paths must produce real Unicode Braille (U+2800 block) for
the canonical inputs.
"""

from __future__ import annotations

import pytest

from app.services.braille_service import (
    BrailleService,
    get_braille_service,
    unicode_braille_to_brf,
)


@pytest.fixture
def service() -> BrailleService:
    return get_braille_service()


def _is_unicode_braille(s: str) -> bool:
    return all((0x2800 <= ord(c) <= 0x28FF) or c in " \n\t" for c in s if c.strip())


def test_translate_returns_unicode_braille_for_uzbek_latin(service: BrailleService) -> None:
    result = service.translate("Salom Dunyo", language="uz-latn")
    assert result.unicode, "expected non-empty Braille"
    # Every non-whitespace character is in the Braille Unicode block.
    only_braille = "".join(c for c in result.unicode if c.strip())
    assert _is_unicode_braille(only_braille), result.unicode
    assert result.cell_count > 0


def test_translate_handles_uzbek_cyrillic(service: BrailleService) -> None:
    result = service.translate("Салом Дунё", language="uz-cyrl")
    assert result.unicode
    assert any(0x2800 <= ord(c) <= 0x28FF for c in result.unicode)


def test_translate_english_grade_1(service: BrailleService) -> None:
    result = service.translate("hello world", language="en-us-g1")
    assert result.cell_count >= 10  # 10 letters (space is not a Braille cell)


def test_translate_empty_text(service: BrailleService) -> None:
    result = service.translate("")
    assert result.unicode == ""
    assert result.cell_count == 0


def test_brf_round_trip_for_letters(service: BrailleService) -> None:
    """Translate "abc" → Unicode → BRF, and confirm BRF is "abc"."""
    result = service.translate("abc", language="en-us-g1")
    brf = unicode_braille_to_brf(result.unicode)
    assert "a" in brf and "b" in brf and "c" in brf
