"""Braille pipeline job — one per pipeline run for a document."""

from __future__ import annotations

from datetime import datetime
from enum import StrEnum
from uuid import UUID, uuid4

from sqlalchemy import DateTime, ForeignKey, String, Text, func
from sqlalchemy.dialects.postgresql import UUID as PgUUID
from sqlalchemy.orm import Mapped, mapped_column, relationship

from app.db import Base


class JobStatus(StrEnum):
    QUEUED = "queued"
    RUNNING = "running"
    DONE = "done"
    FAILED = "failed"


class PipelineStage(StrEnum):
    UPLOADED = "uploaded"
    OCR = "ocr"
    CLEAN = "clean"
    FORMULA = "formula"
    TRANSLATE = "translate"
    EXPORT = "export"


class BrailleJob(Base):
    __tablename__ = "braille_jobs"

    id: Mapped[UUID] = mapped_column(PgUUID(as_uuid=True), primary_key=True, default=uuid4)
    document_id: Mapped[UUID] = mapped_column(
        PgUUID(as_uuid=True), ForeignKey("documents.id", ondelete="CASCADE")
    )
    status: Mapped[str] = mapped_column(String(16), default=JobStatus.QUEUED)
    stage: Mapped[str] = mapped_column(String(16), default=PipelineStage.UPLOADED)
    language: Mapped[str] = mapped_column(String(16), default="uz-latn")
    grade: Mapped[int] = mapped_column(default=1)

    cleaned_text: Mapped[str | None] = mapped_column(Text, default=None)
    result_unicode: Mapped[str | None] = mapped_column(Text, default=None)
    result_brf: Mapped[str | None] = mapped_column(Text, default=None)
    error: Mapped[str | None] = mapped_column(Text, default=None)

    started_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True), server_default=func.now()
    )
    finished_at: Mapped[datetime | None] = mapped_column(
        DateTime(timezone=True), default=None
    )

    document: Mapped["Document"] = relationship(  # noqa: F821 - forward ref
        back_populates="jobs", lazy="joined"
    )
