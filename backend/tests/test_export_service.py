"""Export writers."""

from __future__ import annotations

from pathlib import Path

from app.services.export_service import ExportService


def test_brf_export_wraps_lines(tmp_path: Path, monkeypatch) -> None:
    monkeypatch.setenv("STORAGE_DIR", str(tmp_path))
    # Bust singleton cache by instantiating directly.
    svc = ExportService()
    brf_input = "salom dunyo " * 12  # > 40 chars, must wrap
    result = svc.export_brf(brf_input)
    assert result.path.exists()
    longest = max((len(line) for line in result.path.read_text().splitlines()), default=0)
    assert longest <= 40


def test_txt_export_preserves_unicode(tmp_path: Path, monkeypatch) -> None:
    monkeypatch.setenv("STORAGE_DIR", str(tmp_path))
    svc = ExportService()
    text = "⠎⠁⠇⠕⠍ ⠙⠥⠝⠽⠕"
    result = svc.export_txt(text)
    assert result.path.read_text(encoding="utf-8") == text
