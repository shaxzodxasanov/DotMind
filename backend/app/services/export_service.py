"""Export service — render pipeline results into BRF/TXT/DOCX/PDF.

MP3 export is handled by tts_service (we just call it and return the path).
BRF is the embosser-ready ASCII format and is what DBT expects on import.
"""

from __future__ import annotations

import logging
from dataclasses import dataclass
from pathlib import Path
from uuid import uuid4

from app.config import get_settings

log = logging.getLogger(__name__)


@dataclass(frozen=True)
class ExportResult:
    path: Path
    mime_type: str
    format: str


class ExportService:
    def __init__(self) -> None:
        self._dir = get_settings().storage_dir / "exports"
        self._dir.mkdir(parents=True, exist_ok=True)

    def _out(self, ext: str) -> Path:
        return self._dir / f"{uuid4().hex}.{ext}"

    def export_brf(self, brf_text: str) -> ExportResult:
        """Write a BRF file. Liblouis-style ASCII-Braille, 40-char lines."""
        path = self._out("brf")
        # Embossers expect CRLF and ~40 chars per line (configurable per embosser).
        wrapped = self._wrap_lines(brf_text, width=40)
        path.write_text(wrapped, encoding="ascii", errors="replace", newline="\r\n")
        return ExportResult(path=path, mime_type="application/x-brf", format="brf")

    def export_txt(self, unicode_braille: str) -> ExportResult:
        path = self._out("txt")
        path.write_text(unicode_braille, encoding="utf-8")
        return ExportResult(path=path, mime_type="text/plain", format="txt")

    def export_unicode_brl(self, unicode_braille: str) -> ExportResult:
        """Unicode .brl file — useful for sighted review."""
        path = self._out("brl")
        path.write_text(unicode_braille, encoding="utf-8")
        return ExportResult(path=path, mime_type="text/plain", format="brl")

    def export_docx(self, plain_text: str, unicode_braille: str) -> ExportResult:
        path = self._out("docx")
        try:
            from docx import Document  # type: ignore

            doc = Document()
            doc.add_heading("DotMind — Braille Export", level=1)
            doc.add_heading("Source text", level=2)
            doc.add_paragraph(plain_text)
            doc.add_heading("Unicode Braille", level=2)
            doc.add_paragraph(unicode_braille)
            doc.save(str(path))
        except Exception as exc:  # noqa: BLE001
            log.warning("python-docx failed: %s — writing plain text instead", exc)
            path = self._out("txt")
            path.write_text(
                f"{plain_text}\n\n---\n\n{unicode_braille}", encoding="utf-8"
            )
            return ExportResult(
                path=path, mime_type="text/plain", format="txt-fallback"
            )
        return ExportResult(
            path=path,
            mime_type="application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            format="docx",
        )

    def export_pdf(self, plain_text: str, unicode_braille: str) -> ExportResult:
        path = self._out("pdf")
        try:
            from reportlab.lib.pagesizes import A4  # type: ignore
            from reportlab.lib.styles import getSampleStyleSheet  # type: ignore
            from reportlab.platypus import (  # type: ignore
                Paragraph,
                SimpleDocTemplate,
                Spacer,
            )

            doc = SimpleDocTemplate(str(path), pagesize=A4)
            styles = getSampleStyleSheet()
            story = [
                Paragraph("DotMind — Braille Export", styles["Title"]),
                Spacer(1, 12),
                Paragraph("Source text", styles["Heading2"]),
                Paragraph(plain_text.replace("\n", "<br/>") or "&nbsp;", styles["BodyText"]),
                Spacer(1, 12),
                Paragraph("Unicode Braille", styles["Heading2"]),
                Paragraph(
                    unicode_braille.replace("\n", "<br/>") or "&nbsp;",
                    styles["BodyText"],
                ),
            ]
            doc.build(story)
        except Exception as exc:  # noqa: BLE001
            log.warning("reportlab failed: %s — writing plain text instead", exc)
            path = self._out("txt")
            path.write_text(f"{plain_text}\n\n{unicode_braille}", encoding="utf-8")
            return ExportResult(
                path=path, mime_type="text/plain", format="txt-fallback"
            )
        return ExportResult(path=path, mime_type="application/pdf", format="pdf")

    # ------------------------------------------------------------------
    # DBT integration hook
    # ------------------------------------------------------------------
    def dbt_handoff_path(self, brf_path: Path) -> Path:
        """Return the path where DBT would pick up the BRF.

        Real DBT integration would invoke `dbt.exe /trans=<table> <input.brf>`.
        DBT is commercial and per-seat licensed — that step is intentionally a
        documentation hook, not a hard dependency.
        """
        return brf_path

    @staticmethod
    def _wrap_lines(text: str, width: int) -> str:
        out_lines: list[str] = []
        for paragraph in text.splitlines() or [""]:
            if not paragraph:
                out_lines.append("")
                continue
            while len(paragraph) > width:
                cut = paragraph.rfind(" ", 0, width)
                if cut <= 0:
                    cut = width
                out_lines.append(paragraph[:cut].rstrip())
                paragraph = paragraph[cut:].lstrip()
            out_lines.append(paragraph)
        return "\n".join(out_lines)


_export_singleton: ExportService | None = None


def get_export_service() -> ExportService:
    global _export_singleton
    if _export_singleton is None:
        _export_singleton = ExportService()
    return _export_singleton
