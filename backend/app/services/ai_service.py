"""AI service — OpenAI for cleanup/analysis/vision, with deterministic stub.

Use through `get_ai_service()`. If OPENAI_API_KEY is unset, you get
`StubAiService`, which returns plausible deterministic responses so the rest of
the pipeline (and the desktop UI) works without any external dependency.
"""

from __future__ import annotations

import base64
import json
import logging
import re
from abc import ABC, abstractmethod
from dataclasses import dataclass

from app.config import get_settings

log = logging.getLogger(__name__)


@dataclass(frozen=True)
class CleanResult:
    text: str
    corrections: int
    notes: list[str]


@dataclass(frozen=True)
class ImageInsight:
    summary: str
    long_description: str
    objects: list[dict]
    colors: list[str]
    mood: str | None


class AiService(ABC):
    name: str = "base"

    @abstractmethod
    def clean_text(self, text: str, language_hint: str | None = None) -> CleanResult: ...

    @abstractmethod
    def describe_image(self, image_bytes: bytes, mime_type: str) -> ImageInsight: ...

    @abstractmethod
    def is_live(self) -> bool: ...


# ---------------------------------------------------------------------------
# Stub implementation
# ---------------------------------------------------------------------------


class StubAiService(AiService):
    name = "stub"

    _COMMON_TYPOS = {
        " teh ": " the ",
        " adn ": " and ",
        " recieve": " receive",
        " seperate": " separate",
        "  ": " ",
    }

    def clean_text(self, text: str, language_hint: str | None = None) -> CleanResult:
        notes: list[str] = []
        cleaned = text
        corrections = 0
        for bad, good in self._COMMON_TYPOS.items():
            if bad in cleaned:
                cleaned = cleaned.replace(bad, good)
                corrections += 1
                notes.append(f"replaced {bad.strip()!r} with {good.strip()!r}")

        # Normalize whitespace, trim trailing spaces on lines.
        lines = [re.sub(r"[ \t]+$", "", line) for line in cleaned.splitlines()]
        cleaned = "\n".join(lines).strip()
        if not notes:
            notes.append("no corrections needed (stub heuristics)")
        return CleanResult(text=cleaned, corrections=corrections, notes=notes)

    def describe_image(self, image_bytes: bytes, mime_type: str) -> ImageInsight:
        size_kb = len(image_bytes) // 1024
        summary = (
            "An uploaded image, approximately "
            f"{size_kb} kB in size. Detailed AI vision is disabled — set "
            "OPENAI_API_KEY to enable rich description."
        )
        return ImageInsight(
            summary=summary,
            long_description=(
                "The image is currently being analysed by the offline stub. "
                "For visually impaired users, the system will normally describe "
                "the scene, identify objects and their positions, name dominant "
                "colours, and explain the mood. Configure OpenAI to enable this."
            ),
            objects=[
                {"label": "unknown", "confidence": 0.0, "position": "full-frame"},
            ],
            colors=["unknown"],
            mood=None,
        )

    def is_live(self) -> bool:
        return False


# ---------------------------------------------------------------------------
# OpenAI implementation
# ---------------------------------------------------------------------------


class OpenAiAiService(AiService):
    name = "openai"

    def __init__(self) -> None:
        from openai import OpenAI

        settings = get_settings()
        self._client = OpenAI(api_key=settings.openai_api_key)
        self._model = settings.openai_model
        self._vision_model = settings.openai_vision_model

    def is_live(self) -> bool:
        return True

    def clean_text(self, text: str, language_hint: str | None = None) -> CleanResult:
        lang_note = f" The text is in {language_hint}." if language_hint else ""
        prompt = (
            "You are an expert proofreader preparing a document for Braille "
            "translation. Fix spelling, grammar, and punctuation. Preserve all "
            "mathematical formulas, scientific notation, line breaks and "
            "paragraph structure. Return only the corrected text — no "
            f"commentary, no markdown.{lang_note}\n\n---\n{text}"
        )
        try:
            resp = self._client.chat.completions.create(
                model=self._model,
                messages=[{"role": "user", "content": prompt}],
                temperature=0.0,
            )
            cleaned = (resp.choices[0].message.content or "").strip()
            corrections = sum(1 for a, b in zip(text, cleaned, strict=False) if a != b)
            return CleanResult(text=cleaned or text, corrections=corrections, notes=["openai"])
        except Exception as exc:  # noqa: BLE001
            log.warning("OpenAI clean_text failed, falling back to stub: %s", exc)
            return StubAiService().clean_text(text, language_hint)

    def describe_image(self, image_bytes: bytes, mime_type: str) -> ImageInsight:
        b64 = base64.b64encode(image_bytes).decode("ascii")
        data_url = f"data:{mime_type};base64,{b64}"
        prompt = (
            "Describe this image for a visually impaired user. Return STRICT "
            "JSON with these keys: summary (one sentence), long_description "
            "(2-4 sentences), objects (list of {label, confidence (0..1), "
            "position}), colors (list of strings), mood (string or null)."
        )
        try:
            resp = self._client.chat.completions.create(
                model=self._vision_model,
                messages=[
                    {
                        "role": "user",
                        "content": [
                            {"type": "text", "text": prompt},
                            {"type": "image_url", "image_url": {"url": data_url}},
                        ],
                    }
                ],
                response_format={"type": "json_object"},
                temperature=0.2,
            )
            payload = json.loads(resp.choices[0].message.content or "{}")
            return ImageInsight(
                summary=payload.get("summary", ""),
                long_description=payload.get("long_description", ""),
                objects=payload.get("objects", []),
                colors=payload.get("colors", []),
                mood=payload.get("mood"),
            )
        except Exception as exc:  # noqa: BLE001
            log.warning("OpenAI vision failed, falling back to stub: %s", exc)
            return StubAiService().describe_image(image_bytes, mime_type)


# ---------------------------------------------------------------------------

_ai_singleton: AiService | None = None


def get_ai_service() -> AiService:
    global _ai_singleton
    if _ai_singleton is None:
        settings = get_settings()
        if settings.ai_live:
            try:
                _ai_singleton = OpenAiAiService()
                log.info("AI service: OpenAI live")
            except Exception as exc:  # noqa: BLE001
                log.warning("Could not initialise OpenAI client, using stub: %s", exc)
                _ai_singleton = StubAiService()
        else:
            _ai_singleton = StubAiService()
            log.info("AI service: stub (no OPENAI_API_KEY)")
    return _ai_singleton
