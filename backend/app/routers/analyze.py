"""AI document analysis — spelling, grammar, formulas, scientific terms."""

from __future__ import annotations

from uuid import UUID

from fastapi import APIRouter, Depends, HTTPException
from sqlalchemy.ext.asyncio import AsyncSession

from app.db import get_session
from app.models.document import Document
from app.services.ai_service import get_ai_service
from app.services.formula_service import get_formula_service

router = APIRouter(prefix="/api/analyze", tags=["analyze"])


@router.post("/{document_id}")
async def analyze_document(
    document_id: UUID,
    session: AsyncSession = Depends(get_session),
) -> dict:
    doc = await session.get(Document, document_id)
    if not doc:
        raise HTTPException(status_code=404, detail="document not found")
    text = doc.source_text or ""
    if not text:
        raise HTTPException(status_code=400, detail="run OCR first")

    ai = get_ai_service()
    formula = get_formula_service()

    cleaned = ai.clean_text(text, language_hint=doc.language)
    analysis = formula.analyse(text)
    return {
        "document_id": str(doc.id),
        "ai_engine": ai.name,
        "corrections": cleaned.corrections,
        "notes": cleaned.notes,
        "cleaned_text": cleaned.text,
        "formula_hits": [
            {"raw": h.raw, "normalised": h.normalised, "kind": h.kind}
            for h in analysis.hits
        ],
        "suggested_table": analysis.suggested_table,
    }
