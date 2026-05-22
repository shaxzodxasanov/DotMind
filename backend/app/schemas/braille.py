"""Request/response models for the Braille endpoints."""

from __future__ import annotations

from typing import Literal

from pydantic import BaseModel, Field

Language = Literal[
    "uz-latn",
    "uz-cyrl",
    "en-us-g1",
    "en-us-g2",
    "math",
]


class BrailleTranslateRequest(BaseModel):
    text: str = Field(..., min_length=1, examples=["Salom Dunyo"])
    language: Language = "uz-latn"
    grade: int = Field(default=1, ge=1, le=2)


class BrailleTranslateResponse(BaseModel):
    unicode: str = Field(..., description="Unicode Braille (U+2800 block)")
    brf: str = Field(..., description="ASCII-Braille (BRF) representation")
    language: Language
    grade: int
    table_used: str
    cell_count: int


class PipelineRunRequest(BaseModel):
    language: Language = "uz-latn"
    grade: int = Field(default=1, ge=1, le=2)
    run_ai_clean: bool = True
    detect_formulas: bool = True
    detect_tables: bool = True
