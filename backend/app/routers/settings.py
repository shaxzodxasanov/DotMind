"""User settings — accessibility preferences."""

from __future__ import annotations

from fastapi import APIRouter, Depends
from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncSession

from app.db import get_session
from app.models.user_settings import UserSettings
from app.schemas.settings import UserSettingsRead, UserSettingsUpdate

router = APIRouter(prefix="/api/settings", tags=["settings"])


async def _get_or_create(session: AsyncSession) -> UserSettings:
    row = (await session.execute(select(UserSettings).limit(1))).scalar_one_or_none()
    if row is None:
        row = UserSettings()
        session.add(row)
        await session.commit()
        await session.refresh(row)
    return row


@router.get("", response_model=UserSettingsRead)
async def get_settings_row(
    session: AsyncSession = Depends(get_session),
) -> UserSettingsRead:
    row = await _get_or_create(session)
    return UserSettingsRead.model_validate(row)


@router.patch("", response_model=UserSettingsRead)
async def update_settings(
    patch: UserSettingsUpdate,
    session: AsyncSession = Depends(get_session),
) -> UserSettingsRead:
    row = await _get_or_create(session)
    for key, value in patch.model_dump(exclude_unset=True).items():
        setattr(row, key, value)
    await session.commit()
    await session.refresh(row)
    return UserSettingsRead.model_validate(row)
