"""OCR service — Tesseract for images/PDFs, with stub fallback.

Real implementation uses pytesseract on each rendered page. If Tesseract isn't
installed, the stub returns a placeholder string so the rest of the pipeline
can still be exercised end-to-end.
"""

from __future__ import annotations

import io
import logging
from dataclasses import dataclass
from pathlib import Path

from app.config import get_settings

log = logging.getLogger(__name__)


@dataclass(frozen=True)
class OcrResult:
    text: str
    pages: int
    engine: str  # "tesseract" or "stub"
    language_guess: str | None = None


class OcrService:
    def __init__(self) -> None:
        self._settings = get_settings()
        self._tesseract = self._try_load_tesseract()

    def _try_load_tesseract(self):
        try:
            import pytesseract  # type: ignore

            if self._settings.tesseract_cmd:
                pytesseract.pytesseract.tesseract_cmd = self._settings.tesseract_cmd
            # Probe — if tesseract isn't on PATH this raises.
            pytesseract.get_tesseract_version()
            return pytesseract
        except Exception as exc:  # noqa: BLE001
            log.warning("Tesseract not available, OCR will use stub: %s", exc)
            return None

    @property
    def engine_name(self) -> str:
        return "tesseract" if self._tesseract else "stub"

    def is_live(self) -> bool:
        return self._tesseract is not None

    # ------------------------------------------------------------------
    # File entry points
    # ------------------------------------------------------------------

    def extract(self, path: Path, mime_type: str) -> OcrResult:
        if mime_type == "application/pdf" or path.suffix.lower() == ".pdf":
            return self._extract_pdf(path)
        if mime_type.startswith("image/"):
            return self._extract_image(path)
        if mime_type.startswith("text/"):
            return OcrResult(
                text=path.read_text(encoding="utf-8", errors="replace"),
                pages=1,
                engine="text-passthrough",
            )
        # Fallback: try as text
        try:
            return OcrResult(
                text=path.read_text(encoding="utf-8"),
                pages=1,
                engine="text-passthrough",
            )
        except Exception:  # noqa: BLE001
            return OcrResult(text="", pages=0, engine=self.engine_name)

    def _extract_image(self, path: Path) -> OcrResult:
        if not self._tesseract:
            return self._stub_for(path)
        from PIL import Image

        img = Image.open(path)
        text = self._tesseract.image_to_string(img, lang="eng+rus+uzb")
        return OcrResult(text=text, pages=1, engine="tesseract")

    def _extract_pdf(self, path: Path) -> OcrResult:
        """Try text extraction first; if pages look empty, OCR-render each page."""
        try:
            import pypdf

            reader = pypdf.PdfReader(str(path))
            text_parts = [page.extract_text() or "" for page in reader.pages]
            text = "\n\n".join(t.strip() for t in text_parts if t.strip())
            if text:
                return OcrResult(text=text, pages=len(reader.pages), engine="pypdf")
        except Exception as exc:  # noqa: BLE001
            log.warning("pypdf failed on %s: %s", path, exc)

        # Scanned PDF — OCR each page if Tesseract is present.
        if not self._tesseract:
            return self._stub_for(path)
        try:
            from pdf2image import convert_from_path  # type: ignore
            from PIL import Image  # noqa: F401
        except Exception:
            return self._stub_for(path)

        try:
            images = convert_from_path(str(path))
        except Exception as exc:  # noqa: BLE001
            log.warning("pdf2image failed: %s", exc)
            return self._stub_for(path)

        chunks = [
            self._tesseract.image_to_string(img, lang="eng+rus+uzb")
            for img in images
        ]
        return OcrResult(text="\n\n".join(chunks), pages=len(images), engine="tesseract")

    def extract_bytes(self, data: bytes, mime_type: str) -> OcrResult:
        """OCR raw bytes — useful for the /describe endpoint with uploaded images."""
        if not self._tesseract or not mime_type.startswith("image/"):
            return OcrResult(text="", pages=1, engine=self.engine_name)
        from PIL import Image

        img = Image.open(io.BytesIO(data))
        text = self._tesseract.image_to_string(img, lang="eng+rus+uzb")
        return OcrResult(text=text, pages=1, engine="tesseract")

    # ------------------------------------------------------------------

    def _stub_for(self, path: Path) -> OcrResult:
        sample = (
            "[OCR stub output — Tesseract not installed]\n"
            f"This is a placeholder for the document {path.name}.\n"
            "The DotMind pipeline will still run end-to-end against this text "
            "so you can verify the Braille engine and UI flow without OCR.\n"
            "Salom Dunyo. E=mc^2."
        )
        return OcrResult(text=sample, pages=1, engine="stub")


_ocr_singleton: OcrService | None = None


def get_ocr_service() -> OcrService:
    global _ocr_singleton
    if _ocr_singleton is None:
        _ocr_singleton = OcrService()
    return _ocr_singleton
