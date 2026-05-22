"""Table detection + linearisation for visually impaired users."""

from __future__ import annotations

from uuid import UUID

from fastapi import APIRouter, Depends, HTTPException
from sqlalchemy.ext.asyncio import AsyncSession

from app.db import get_session
from app.models.document import Document
from app.schemas.table import DetectedTable, TableResponse
from app.services.braille_service import get_braille_service
from app.services.table_service import get_table_service

router = APIRouter(prefix="/api/tables", tags=["tables"])


@router.post("/{document_id}", response_model=TableResponse)
async def detect_tables(
    document_id: UUID,
    session: AsyncSession = Depends(get_session),
) -> TableResponse:
    doc = await session.get(Document, document_id)
    if not doc:
        raise HTTPException(status_code=404, detail="document not found")
    if not doc.source_text:
        raise HTTPException(status_code=400, detail="run OCR first")

    service = get_table_service()
    braille = get_braille_service()

    parsed = service.detect(doc.source_text)
    out = [
        DetectedTable(
            headers=p.headers,
            rows=p.rows,
            linearized=(linear := p.linearise()),
            braille_unicode=braille.translate(linear, language="en-us-g1").unicode,
        )
        for p in parsed
    ]
    return TableResponse(tables=out)
