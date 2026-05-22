"""Image-description schemas."""

from __future__ import annotations

from pydantic import BaseModel


class DetectedObject(BaseModel):
    label: str
    confidence: float
    position: str  # e.g. "top-left", "center"


class ImageDescriptionResponse(BaseModel):
    summary: str  # one-sentence overview
    long_description: str  # narrative description for blind users
    objects: list[DetectedObject]
    text_in_image: str | None  # OCR'd text inside the image
    colors: list[str]
    mood: str | None
    braille_unicode: str  # description, translated to Braille
    audio_url: str | None  # POST /api/tts to render
