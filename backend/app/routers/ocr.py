"""OCR-only endpoint — extracts text without running the rest of the pipeline."""

from __future__ import annotations

from pathlib import Path
from uuid import UUID

from fastapi import APIRouter, Depends, HTTPException
from sqlalchemy.ext.asyncio import AsyncSession

from app.db import get_session
from app.models.document import Document
from app.services.ocr_service import get_ocr_service

router = APIRouter(prefix="/api/ocr", tags=["ocr"])


@router.post("/{document_id}")
async def run_ocr(
    document_id: UUID,
    session: AsyncSession = Depends(get_session),
) -> dict:
    doc = await session.get(Document, document_id)
    if not doc:
        raise HTTPException(status_code=404, detail="document not found")
    result = get_ocr_service().extract(Path(doc.storage_path), doc.mime_type)
    doc.source_text = result.text
    await session.commit()
    return {
        "document_id": str(doc.id),
        "pages": result.pages,
        "engine": result.engine,
        "text": result.text,
    }
