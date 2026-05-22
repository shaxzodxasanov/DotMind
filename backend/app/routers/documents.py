"""Document upload + retrieval."""

from __future__ import annotations

from pathlib import Path
from uuid import UUID, uuid4

from fastapi import APIRouter, Depends, File, HTTPException, UploadFile, status
from sqlalchemy import desc, select
from sqlalchemy.ext.asyncio import AsyncSession

from app.config import get_settings
from app.db import get_session
from app.models.document import Document
from app.schemas.document import DocumentRead, DocumentUploadResponse

router = APIRouter(prefix="/api/documents", tags=["documents"])


@router.post("", response_model=DocumentUploadResponse, status_code=201)
async def upload_document(
    file: UploadFile = File(...),
    session: AsyncSession = Depends(get_session),
) -> DocumentUploadResponse:
    if not file.filename:
        raise HTTPException(status_code=400, detail="filename required")

    settings = get_settings()
    doc_id = uuid4()
    safe_name = Path(file.filename).name
    storage_path = settings.storage_dir / "documents" / f"{doc_id}_{safe_name}"
    storage_path.parent.mkdir(parents=True, exist_ok=True)

    data = await file.read()
    storage_path.write_bytes(data)

    document = Document(
        id=doc_id,
        filename=safe_name,
        mime_type=file.content_type or "application/octet-stream",
        storage_path=str(storage_path),
        size_bytes=len(data),
    )
    session.add(document)
    await session.commit()
    return DocumentUploadResponse(
        id=document.id,
        filename=document.filename,
        mime_type=document.mime_type,
        size_bytes=document.size_bytes,
    )


@router.get("", response_model=list[DocumentRead])
async def list_documents(
    session: AsyncSession = Depends(get_session),
) -> list[DocumentRead]:
    rows = (
        await session.execute(select(Document).order_by(desc(Document.uploaded_at)))
    ).scalars().all()
    return [DocumentRead.model_validate(r) for r in rows]


@router.get("/{document_id}", response_model=DocumentRead)
async def get_document(
    document_id: UUID,
    session: AsyncSession = Depends(get_session),
) -> DocumentRead:
    row = await session.get(Document, document_id)
    if not row:
        raise HTTPException(status_code=404, detail="document not found")
    return DocumentRead.model_validate(row)


@router.delete("/{document_id}", status_code=status.HTTP_204_NO_CONTENT)
async def delete_document(
    document_id: UUID,
    session: AsyncSession = Depends(get_session),
) -> None:
    row = await session.get(Document, document_id)
    if not row:
        raise HTTPException(status_code=404, detail="document not found")
    try:
        Path(row.storage_path).unlink(missing_ok=True)
    except Exception:  # noqa: BLE001
        pass
    await session.delete(row)
    await session.commit()
