"""Lightweight ASGI smoke test — no DB required for the translate endpoint."""

from __future__ import annotations

import pytest
from httpx import ASGITransport, AsyncClient

from app.main import app


@pytest.mark.asyncio
async def test_health_endpoint() -> None:
    async with AsyncClient(transport=ASGITransport(app=app), base_url="http://test") as ac:
        r = await ac.get("/api/health")
        assert r.status_code == 200
        body = r.json()
        assert body["status"] == "ok"
        assert "braille" in body["integrations"]
        assert "uz-latn" in body["languages"]


@pytest.mark.asyncio
async def test_translate_endpoint() -> None:
    async with AsyncClient(transport=ASGITransport(app=app), base_url="http://test") as ac:
        r = await ac.post(
            "/api/braille/translate",
            json={"text": "Salom Dunyo", "language": "uz-latn", "grade": 1},
        )
        assert r.status_code == 200
        body = r.json()
        assert body["unicode"]
        assert body["cell_count"] > 0
        assert body["language"] == "uz-latn"
