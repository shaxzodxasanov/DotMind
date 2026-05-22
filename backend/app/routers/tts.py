"""Text-to-speech."""

from __future__ import annotations

from fastapi import APIRouter
from fastapi.responses import FileResponse

from app.schemas.tts import TtsRequest
from app.services.tts_service import get_tts_service

router = APIRouter(prefix="/api/tts", tags=["tts"])


@router.post("")
async def synthesize(req: TtsRequest) -> FileResponse:
    service = get_tts_service()
    result = await service.synthesize(req.text, voice=req.voice, speed=req.speed)
    return FileResponse(
        path=str(result.path),
        media_type=result.mime_type,
        filename=result.path.name,
        headers={"X-Engine": result.engine},
    )
