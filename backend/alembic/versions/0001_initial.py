"""initial schema

Revision ID: 0001_initial
Revises:
Create Date: 2026-05-22

"""
from __future__ import annotations

import sqlalchemy as sa
from alembic import op
from sqlalchemy.dialects import postgresql

revision = "0001_initial"
down_revision = None
branch_labels = None
depends_on = None


def upgrade() -> None:
    op.create_table(
        "documents",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column("filename", sa.String(512), nullable=False),
        sa.Column("mime_type", sa.String(128), nullable=False),
        sa.Column("storage_path", sa.String(1024), nullable=False),
        sa.Column("size_bytes", sa.Integer(), nullable=False, server_default="0"),
        sa.Column("language", sa.String(16), nullable=True),
        sa.Column("source_text", sa.Text(), nullable=True),
        sa.Column(
            "uploaded_at",
            sa.DateTime(timezone=True),
            server_default=sa.func.now(),
            nullable=False,
        ),
    )

    op.create_table(
        "braille_jobs",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column(
            "document_id",
            postgresql.UUID(as_uuid=True),
            sa.ForeignKey("documents.id", ondelete="CASCADE"),
            nullable=False,
        ),
        sa.Column("status", sa.String(16), nullable=False, server_default="queued"),
        sa.Column("stage", sa.String(16), nullable=False, server_default="uploaded"),
        sa.Column("language", sa.String(16), nullable=False, server_default="uz-latn"),
        sa.Column("grade", sa.Integer(), nullable=False, server_default="1"),
        sa.Column("cleaned_text", sa.Text(), nullable=True),
        sa.Column("result_unicode", sa.Text(), nullable=True),
        sa.Column("result_brf", sa.Text(), nullable=True),
        sa.Column("error", sa.Text(), nullable=True),
        sa.Column(
            "started_at",
            sa.DateTime(timezone=True),
            server_default=sa.func.now(),
            nullable=False,
        ),
        sa.Column("finished_at", sa.DateTime(timezone=True), nullable=True),
    )
    op.create_index("ix_braille_jobs_document_id", "braille_jobs", ["document_id"])

    op.create_table(
        "user_settings",
        sa.Column("id", postgresql.UUID(as_uuid=True), primary_key=True),
        sa.Column("voice_speed", sa.Float(), nullable=False, server_default="1.0"),
        sa.Column(
            "voice_name", sa.String(64), nullable=False,
            server_default="uz-UZ-MadinaNeural",
        ),
        sa.Column(
            "contrast_mode", sa.String(16), nullable=False, server_default="auto"
        ),
        sa.Column("font_scale", sa.Float(), nullable=False, server_default="1.0"),
        sa.Column(
            "default_language", sa.String(16), nullable=False, server_default="uz-latn"
        ),
        sa.Column("default_grade", sa.Integer(), nullable=False, server_default="1"),
        sa.Column(
            "offline_mode", sa.Boolean(), nullable=False, server_default=sa.false()
        ),
        sa.Column(
            "cloud_sync", sa.Boolean(), nullable=False, server_default=sa.false()
        ),
    )


def downgrade() -> None:
    op.drop_table("user_settings")
    op.drop_index("ix_braille_jobs_document_id", table_name="braille_jobs")
    op.drop_table("braille_jobs")
    op.drop_table("documents")
