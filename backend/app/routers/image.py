"""Image description for blind users."""

from __future__ import annotations

from fastapi import APIRouter, File, UploadFile

from app.schemas.image import DetectedObject, ImageDescriptionResponse
from app.services.ai_service import get_ai_service
from app.services.braille_service import get_braille_service
from app.services.ocr_service import get_ocr_service

router = APIRouter(prefix="/api/image", tags=["image"])


@router.post("/describe", response_model=ImageDescriptionResponse)
async def describe_image(file: UploadFile = File(...)) -> ImageDescriptionResponse:
    data = await file.read()
    mime = file.content_type or "image/png"

    ai = get_ai_service()
    ocr = get_ocr_service()
    braille = get_braille_service()

    insight = ai.describe_image(data, mime)
    in_image_text = ocr.extract_bytes(data, mime).text.strip()
    braille_descr = braille.translate(insight.long_description, language="en-us-g1").unicode

    return ImageDescriptionResponse(
        summary=insight.summary,
        long_description=insight.long_description,
        objects=[
            DetectedObject(
                label=o.get("label", "?"),
                confidence=float(o.get("confidence", 0)),
                position=o.get("position", "unknown"),
            )
            for o in insight.objects
        ],
        text_in_image=in_image_text or None,
        colors=insight.colors,
        mood=insight.mood,
        braille_unicode=braille_descr,
        audio_url=None,  # client can POST description to /api/tts
    )
