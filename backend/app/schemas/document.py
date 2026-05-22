"""Document schemas."""

from __future__ import annotations

from datetime import datetime
from uuid import UUID

from pydantic import BaseModel, ConfigDict


class DocumentRead(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: UUID
    filename: str
    mime_type: str
    size_bytes: int
    language: str | None
    source_text: str | None
    uploaded_at: datetime


class DocumentUploadResponse(BaseModel):
    id: UUID
    filename: str
    mime_type: str
    size_bytes: int
