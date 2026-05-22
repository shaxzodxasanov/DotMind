"""FastAPI application entry-point."""

from __future__ import annotations

import logging
from contextlib import asynccontextmanager

from fastapi import FastAPI
from fastapi.middleware.cors import CORSMiddleware

from app.config import get_settings
from app.db import Base, get_engine
from app.routers import (
    analyze,
    braille,
    documents,
    export,
    health,
    image,
    ocr,
    settings as settings_router,
    tables,
    tts,
)


logging.basicConfig(
    level=get_settings().log_level,
    format="%(asctime)s %(levelname)s %(name)s — %(message)s",
)
log = logging.getLogger("dotmind")


@asynccontextmanager
async def lifespan(app: FastAPI):
    # Best-effort: create tables on first boot for the scaffold. Production
    # should rely on `alembic upgrade head` from the README quick-start instead.
    try:
        async with get_engine().begin() as conn:
            await conn.run_sync(Base.metadata.create_all)
    except Exception as exc:  # noqa: BLE001
        log.warning("Could not create tables at boot (DB unreachable?): %s", exc)
    yield


app = FastAPI(
    title="DotMind",
    description=(
        "AI-powered Braille accessibility platform. Converts books, PDFs, "
        "images, math and scientific notation into Uzbek + English Braille."
    ),
    version="0.1.0",
    lifespan=lifespan,
)

settings = get_settings()
app.add_middleware(
    CORSMiddleware,
    allow_origins=settings.cors_origin_list or ["*"],
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)

for r in (
    health.router,
    documents.router,
    ocr.router,
    analyze.router,
    image.router,
    tables.router,
    braille.router,
    tts.router,
    export.router,
    settings_router.router,
):
    app.include_router(r)


@app.get("/", include_in_schema=False)
async def root() -> dict:
    return {
        "name": "DotMind",
        "docs": "/docs",
        "health": "/api/health",
    }
