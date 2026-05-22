"""TTS schemas."""

from __future__ import annotations

from pydantic import BaseModel, Field


class TtsRequest(BaseModel):
    text: str = Field(..., min_length=1, max_length=20000)
    voice: str = "uz-UZ-MadinaNeural"
    speed: float = Field(default=1.0, ge=0.25, le=4.0)
