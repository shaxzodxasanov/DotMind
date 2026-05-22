"""Orchestrates: upload → OCR → AI clean → formula/table → Liblouis → export.

Each stage updates the BrailleJob row so the desktop can poll real-time
progress. Errors are recorded on the job rather than raised so the UI gets a
useful state instead of a 500.
"""

from __future__ import annotations

import logging
from datetime import UTC, datetime
from pathlib import Path
from uuid import UUID

from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncSession

from app.models.braille_job import BrailleJob, JobStatus, PipelineStage
from app.models.document import Document
from app.schemas.braille import PipelineRunRequest
from app.services.ai_service import get_ai_service
from app.services.braille_service import get_braille_service
from app.services.formula_service import get_formula_service
from app.services.ocr_service import get_ocr_service
from app.services.table_service import get_table_service

log = logging.getLogger(__name__)


class BraillePipeline:
    def __init__(self) -> None:
        self.ocr = get_ocr_service()
        self.ai = get_ai_service()
        self.formula = get_formula_service()
        self.table = get_table_service()
        self.braille = get_braille_service()

    async def run(
        self,
        session: AsyncSession,
        document_id: UUID,
        request: PipelineRunRequest,
    ) -> BrailleJob:
        document = (
            await session.execute(select(Document).where(Document.id == document_id))
        ).scalar_one()

        job = BrailleJob(
            document_id=document.id,
            status=JobStatus.RUNNING,
            stage=PipelineStage.OCR,
            language=request.language,
            grade=request.grade,
        )
        session.add(job)
        await session.commit()
        await session.refresh(job)

        try:
            # 1) OCR
            source_path = Path(document.storage_path)
            ocr_result = self.ocr.extract(source_path, document.mime_type)
            text = ocr_result.text
            document.source_text = text
            await session.commit()

            # 2) AI cleanup
            job.stage = PipelineStage.CLEAN
            await session.commit()
            if request.run_ai_clean and text.strip():
                cleaned = self.ai.clean_text(text, language_hint=request.language).text
            else:
                cleaned = text

            # 3) Formula / table normalisation
            job.stage = PipelineStage.FORMULA
            await session.commit()
            if request.detect_formulas:
                cleaned = self.formula.prepare_for_braille(cleaned)
            if request.detect_tables:
                tables = self.table.detect(cleaned)
                if tables:
                    appendix = "\n\n".join(t.linearise() for t in tables)
                    cleaned = f"{cleaned}\n\n{appendix}"

            job.cleaned_text = cleaned

            # 4) Liblouis translation
            job.stage = PipelineStage.TRANSLATE
            await session.commit()
            result = self.braille.translate(cleaned, language=request.language,
                                            grade=request.grade)
            job.result_unicode = result.unicode
            job.result_brf = result.brf

            # 5) Done
            job.stage = PipelineStage.EXPORT
            job.status = JobStatus.DONE
            job.finished_at = datetime.now(UTC)
            await session.commit()
            await session.refresh(job)
            log.info("Job %s done: %d cells", job.id, result.cell_count)
            return job

        except Exception as exc:  # noqa: BLE001
            log.exception("Pipeline failed for document %s", document_id)
            job.status = JobStatus.FAILED
            job.error = str(exc)
            job.finished_at = datetime.now(UTC)
            await session.commit()
            await session.refresh(job)
            return job


_pipeline_singleton: BraillePipeline | None = None


def get_pipeline() -> BraillePipeline:
    global _pipeline_singleton
    if _pipeline_singleton is None:
        _pipeline_singleton = BraillePipeline()
    return _pipeline_singleton
