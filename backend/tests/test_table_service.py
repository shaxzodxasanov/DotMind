"""Table detection + linearisation."""

from __future__ import annotations

from app.services.table_service import TableService


def test_detects_markdown_table() -> None:
    s = TableService()
    text = (
        "Some intro.\n\n"
        "| name | role |\n"
        "|------|------|\n"
        "| ada  | math |\n"
        "| linus| code |\n\n"
        "Tail."
    )
    tables = s.detect(text)
    assert len(tables) == 1
    t = tables[0]
    assert t.headers == ["name", "role"]
    assert t.rows == [["ada", "math"], ["linus", "code"]]
    assert "name: ada" in t.linearise()


def test_no_false_positive_on_prose() -> None:
    s = TableService()
    assert s.detect("This is plain prose with no | separators worth noting.") == []
