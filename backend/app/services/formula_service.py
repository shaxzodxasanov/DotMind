"""Math / chemistry formula detection + Braille-friendly normalisation.

Detects:
- Inline math markers like `E=mc^2`, `F=ma`, `a^2 + b^2 = c^2`
- Chemical formulas like `H₂SO₄`, `CO2`, `NaCl`
- Common LaTeX fragments: `\\int`, `\\frac{a}{b}`, `\\sum_{i=0}^n`

Normalises subscripts/superscripts (Unicode → ASCII like `H2SO4` and `x^2`)
and emits a hint string that the Braille pipeline can route through the
math table (`nemeth.ctb`) instead of the prose table.
"""

from __future__ import annotations

import re
from dataclasses import dataclass

_SUPERSCRIPT_MAP = str.maketrans(
    "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾ⁿⁱ",
    "0123456789+-=()ni",
)
_SUBSCRIPT_MAP = str.maketrans(
    "₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎ₐₑᵢₒᵤ",
    "0123456789+-=()aeiou",
)

# Elements whose presence (with a digit/subscript) strongly suggests a formula.
_ELEMENT_TOKEN = re.compile(
    r"\b(?:H|He|Li|Be|B|C|N|O|F|Ne|Na|Mg|Al|Si|P|S|Cl|Ar|K|Ca|Fe|Cu|Zn|Ag|Au|Hg)"
    r"(?:[₀-₉0-9]+|[A-Z][a-z]?[₀-₉0-9]+)+",
)

_MATH_TOKEN = re.compile(
    r"""
    (?:[a-zA-Z]\s*=\s*[^=\n]{1,40})        # E=mc^2, F=ma
  | (?:\\(?:int|sum|frac|sqrt|alpha|beta|gamma|theta|pi|infty)\b[^\s]*)
  | (?:∫|∑|√|π|θ|α|β|γ|≈|≠|≤|≥|≡|→|⇒|±|·|×)
  | (?:[A-Za-z0-9_]+\^[A-Za-z0-9{}_\-+]+)  # x^2, e^{i\pi}
  | (?:\d+\s*/\s*\d+)                       # simple fractions
    """,
    re.VERBOSE,
)


@dataclass(frozen=True)
class FormulaHit:
    raw: str
    normalised: str
    kind: str  # "math" | "chemistry"


@dataclass(frozen=True)
class FormulaAnalysis:
    hits: list[FormulaHit]
    has_math: bool

    @property
    def suggested_table(self) -> str:
        # If the text is dense in math, suggest Nemeth.
        return "math" if self.has_math else ""


class FormulaService:
    @staticmethod
    def _normalise(text: str) -> str:
        return text.translate(_SUPERSCRIPT_MAP).translate(_SUBSCRIPT_MAP)

    def analyse(self, text: str) -> FormulaAnalysis:
        hits: list[FormulaHit] = []
        for m in _ELEMENT_TOKEN.finditer(text):
            raw = m.group(0)
            hits.append(FormulaHit(raw=raw, normalised=self._normalise(raw), kind="chemistry"))
        for m in _MATH_TOKEN.finditer(text):
            raw = m.group(0)
            hits.append(FormulaHit(raw=raw, normalised=self._normalise(raw), kind="math"))
        has_math = any(h.kind == "math" for h in hits) or "∫" in text or "∑" in text
        return FormulaAnalysis(hits=hits, has_math=has_math)

    def prepare_for_braille(self, text: str) -> str:
        """Return text with subscripts/superscripts normalised inline."""
        return self._normalise(text)


_formula_singleton: FormulaService | None = None


def get_formula_service() -> FormulaService:
    global _formula_singleton
    if _formula_singleton is None:
        _formula_singleton = FormulaService()
    return _formula_singleton
