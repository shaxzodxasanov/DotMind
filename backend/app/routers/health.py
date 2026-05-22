"""Health + capability reporting."""

from __future__ import annotations

from fastapi import APIRouter

from app.config import get_settings
from app.services.ai_service import get_ai_service
from app.services.braille_service import BrailleService
from app.services.ocr_service import get_ocr_service

router = APIRouter(prefix="/api/health", tags=["health"])


@router.get("")
async def health() -> dict:
    settings = get_settings()
    ai = get_ai_service()
    ocr = get_ocr_service()
    return {
        "status": "ok",
        "version": "0.1.0",
        "env": settings.app_env,
        "integrations": {
            "ai": {"name": ai.name, "live": ai.is_live()},
            "ocr": {"name": ocr.engine_name, "live": ocr.is_live()},
            "braille": {
                "engine": "liblouis" if BrailleService.is_liblouis_available()
                          else "fallback-python",
                "live": BrailleService.is_liblouis_available(),
                "bundled_tables": [t.name for t in BrailleService.bundled_tables()],
            },
        },
        "languages": ["uz-latn", "uz-cyrl", "en-us-g1", "en-us-g2", "math"],
    }
