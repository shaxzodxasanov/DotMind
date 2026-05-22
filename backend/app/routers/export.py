"""Export pipeline output as BRF/TXT/DOCX/PDF/MP3."""

from __future__ import annotations

from typing import Literal
from uuid import UUID

from fastapi import APIRouter, Depends, HTTPException, Query
from fastapi.responses import FileResponse
from sqlalchemy.ext.asyncio import AsyncSession

from app.db import get_session
from app.models.braille_job import BrailleJob
from app.services.export_service import get_export_service
from app.services.tts_service import get_tts_service

router = APIRouter(prefix="/api/export", tags=["export"])

Format = Literal["brf", "txt", "brl", "docx", "pdf", "mp3"]


@router.get("/{job_id}")
async def export_job(
    job_id: UUID,
    fmt: Format = Query(default="brf", alias="format"),
    session: AsyncSession = Depends(get_session),
) -> FileResponse:
    job = await session.get(BrailleJob, job_id)
    if not job:
        raise HTTPException(status_code=404, detail="job not found")
    if not job.result_unicode:
        raise HTTPException(status_code=409, detail="job has no Braille result yet")

    exporter = get_export_service()
    source_text = job.cleaned_text or ""
    if fmt == "brf":
        result = exporter.export_brf(job.result_brf or "")
    elif fmt == "brl":
        result = exporter.export_unicode_brl(job.result_unicode)
    elif fmt == "txt":
        result = exporter.export_txt(job.result_unicode)
    elif fmt == "docx":
        result = exporter.export_docx(source_text, job.result_unicode)
    elif fmt == "pdf":
        result = exporter.export_pdf(source_text, job.result_unicode)
    elif fmt == "mp3":
        tts = await get_tts_service().synthesize(source_text or job.result_unicode)
        return FileResponse(
            path=str(tts.path), media_type=tts.mime_type, filename=tts.path.name
        )
    else:
        raise HTTPException(status_code=400, detail=f"unknown format {fmt}")

    return FileResponse(
        path=str(result.path), media_type=result.mime_type, filename=result.path.name
    )
