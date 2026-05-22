"""User-settings schemas."""

from __future__ import annotations

from uuid import UUID

from pydantic import BaseModel, ConfigDict, Field


class UserSettingsRead(BaseModel):
    model_config = ConfigDict(from_attributes=True)

    id: UUID
    voice_speed: float
    voice_name: str
    contrast_mode: str
    font_scale: float
    default_language: str
    default_grade: int
    offline_mode: bool
    cloud_sync: bool


class UserSettingsUpdate(BaseModel):
    voice_speed: float | None = Field(default=None, ge=0.25, le=4.0)
    voice_name: str | None = None
    contrast_mode: str | None = None
    font_scale: float | None = Field(default=None, ge=0.5, le=3.0)
    default_language: str | None = None
    default_grade: int | None = Field(default=None, ge=1, le=2)
    offline_mode: bool | None = None
    cloud_sync: bool | None = None
