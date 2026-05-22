"""Per-user (single-user in scaffold) accessibility & default settings."""

from __future__ import annotations

from uuid import UUID, uuid4

from sqlalchemy import Boolean, Float, String
from sqlalchemy.dialects.postgresql import UUID as PgUUID
from sqlalchemy.orm import Mapped, mapped_column

from app.db import Base


class UserSettings(Base):
    __tablename__ = "user_settings"

    id: Mapped[UUID] = mapped_column(PgUUID(as_uuid=True), primary_key=True, default=uuid4)
    voice_speed: Mapped[float] = mapped_column(Float, default=1.0)
    voice_name: Mapped[str] = mapped_column(String(64), default="uz-UZ-MadinaNeural")
    contrast_mode: Mapped[str] = mapped_column(String(16), default="auto")  # auto/light/dark/high
    font_scale: Mapped[float] = mapped_column(Float, default=1.0)
    default_language: Mapped[str] = mapped_column(String(16), default="uz-latn")
    default_grade: Mapped[int] = mapped_column(default=1)
    offline_mode: Mapped[bool] = mapped_column(Boolean, default=False)
    cloud_sync: Mapped[bool] = mapped_column(Boolean, default=False)
