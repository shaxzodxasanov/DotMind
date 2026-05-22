"""Shared pytest fixtures."""

from __future__ import annotations

import os
from pathlib import Path

import pytest

# Point the app at an in-memory-ish location so tests don't pollute real storage.
os.environ.setdefault(
    "DATABASE_URL", "postgresql+psycopg://dotmind:dotmind@localhost:5432/dotmind_test"
)
os.environ.setdefault("STORAGE_DIR", str(Path(__file__).parent / "_storage"))


@pytest.fixture(scope="session")
def fixtures_dir() -> Path:
    return Path(__file__).parent / "fixtures"
