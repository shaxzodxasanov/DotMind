"""Braille translation + full-document pipeline."""

from __future__ import annotations

from uuid import UUID

from fastapi import APIRouter, Depends, HTTPException
from sqlalchemy import desc, select
from sqlalchemy.ext.asyncio import AsyncSession

from app.db import get_session
from app.models.braille_job import BrailleJob
from app.pipelines.braille_pipeline import get_pipeline
from app.schemas.braille import (
    BrailleTranslateRequest,
    BrailleTranslateResponse,
    PipelineRunRequest,
)
from app.schemas.job import BrailleJobRead
from app.services.braille_service import get_braille_service

router = APIRouter(prefix="/api/braille", tags=["braille"])


@router.post("/translate", response_model=BrailleTranslateResponse)
async def translate(req: BrailleTranslateRequest) -> BrailleTranslateResponse:
    service = get_braille_service()
    result = service.translate(req.text, language=req.language, grade=req.grade)
    return BrailleTranslateResponse(
        unicode=result.unicode,
        brf=result.brf,
        language=req.language,
        grade=req.grade,
        table_used=result.table_used,
        cell_count=result.cell_count,
    )


@router.post("/run/{document_id}", response_model=BrailleJobRead)
async def run_pipeline(
    document_id: UUID,
    req: PipelineRunRequest,
    session: AsyncSession = Depends(get_session),
) -> BrailleJobRead:
    pipeline = get_pipeline()
    job = await pipeline.run(session, document_id, req)
    return BrailleJobRead.model_validate(job)


@router.get("/jobs/{job_id}", response_model=BrailleJobRead)
async def get_job(
    job_id: UUID,
    session: AsyncSession = Depends(get_session),
) -> BrailleJobRead:
    row = await session.get(BrailleJob, job_id)
    if not row:
        raise HTTPException(status_code=404, detail="job not found")
    return BrailleJobRead.model_validate(row)


@router.get("/jobs", response_model=list[BrailleJobRead])
async def list_jobs(
    session: AsyncSession = Depends(get_session),
) -> list[BrailleJobRead]:
    rows = (
        await session.execute(select(BrailleJob).order_by(desc(BrailleJob.started_at)))
    ).scalars().all()
    return [BrailleJobRead.model_validate(r) for r in rows]
