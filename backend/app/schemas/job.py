"""Braille pipeline job schema."""

from __future__ import annotations

from datetime import datetime
from uuid import UUID

from pydantic import BaseModel, ConfigDict


class BrailleJobRead(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: UUID
    document_id: UUID
    status: str
    stage: str
    language: str
    grade: int
    cleaned_text: str | None
    result_unicode: str | None
    result_brf: str | None
    error: str | None
    started_at: datetime
    finished_at: datetime | None
