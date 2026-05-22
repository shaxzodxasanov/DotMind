"""Table schemas."""

from __future__ import annotations

from pydantic import BaseModel


class DetectedTable(BaseModel):
    headers: list[str]
    rows: list[list[str]]
    linearized: str  # screen-reader-friendly linearization
    braille_unicode: str  # linearized form, Braille-translated


class TableResponse(BaseModel):
    tables: list[DetectedTable]
