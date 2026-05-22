"""Formula detection unit tests."""

from __future__ import annotations

from app.services.formula_service import FormulaService


def test_detects_einstein() -> None:
    s = FormulaService()
    out = s.analyse("Einstein wrote E=mc^2 in 1905.")
    assert any(h.kind == "math" for h in out.hits)


def test_detects_chemistry_subscripts() -> None:
    s = FormulaService()
    out = s.analyse("Sulfuric acid is H₂SO₄ and water is H₂O.")
    assert any(h.kind == "chemistry" for h in out.hits)


def test_normalises_subscripts() -> None:
    s = FormulaService()
    assert s.prepare_for_braille("H₂O") == "H2O"
    assert s.prepare_for_braille("x²+y²=z²") == "x2+y2=z2"


def test_integral_marks_math() -> None:
    s = FormulaService()
    out = s.analyse("∫f(x)dx is the indefinite integral.")
    assert out.has_math
    assert out.suggested_table == "math"
