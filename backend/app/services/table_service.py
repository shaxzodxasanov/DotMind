"""Detect tables in text and produce screen-reader-friendly linearisations.

A linearised table reads naturally row-by-row, prefixing each cell with its
column header. This is the de-facto pattern for accessible tables in BRF.
"""

from __future__ import annotations

import re
from dataclasses import dataclass

# A pragmatic detector: lines containing 2+ "|" characters, or 2+ tab-separated
# fields, count as a candidate. Markdown tables (with a separator row of dashes)
# are the most reliable signal.

_PIPE_LINE = re.compile(r"^\s*\|?(?:[^|\n]+\|){2,}[^|\n]*\|?\s*$")
_TAB_LINE = re.compile(r"^[^\t\n]+(\t[^\t\n]+){2,}$")
_MD_SEPARATOR = re.compile(r"^\s*\|?\s*:?-+:?(?:\s*\|\s*:?-+:?)+\s*\|?\s*$")


@dataclass
class ParsedTable:
    headers: list[str]
    rows: list[list[str]]

    def linearise(self) -> str:
        chunks: list[str] = [
            f"Table with {len(self.headers)} columns and {len(self.rows)} rows."
        ]
        for i, row in enumerate(self.rows, start=1):
            cells = [
                f"{header}: {cell}".strip()
                for header, cell in zip(self.headers, row, strict=False)
            ]
            chunks.append(f"Row {i}. " + "; ".join(cells) + ".")
        return "\n".join(chunks)


class TableService:
    def detect(self, text: str) -> list[ParsedTable]:
        lines = text.splitlines()
        tables: list[ParsedTable] = []
        i = 0
        while i < len(lines):
            line = lines[i]
            if _PIPE_LINE.match(line):
                # Collect contiguous block
                start = i
                while i < len(lines) and _PIPE_LINE.match(lines[i]):
                    i += 1
                block = lines[start:i]
                table = self._parse_pipe_block(block)
                if table:
                    tables.append(table)
                continue
            if _TAB_LINE.match(line):
                start = i
                while i < len(lines) and _TAB_LINE.match(lines[i]):
                    i += 1
                block = lines[start:i]
                table = self._parse_tab_block(block)
                if table:
                    tables.append(table)
                continue
            i += 1
        return tables

    @staticmethod
    def _split_pipe(line: str) -> list[str]:
        return [c.strip() for c in line.strip().strip("|").split("|")]

    def _parse_pipe_block(self, block: list[str]) -> ParsedTable | None:
        if len(block) < 2:
            return None
        # If the second row is a markdown separator, drop it.
        rows = list(block)
        headers = self._split_pipe(rows.pop(0))
        if rows and _MD_SEPARATOR.match(rows[0]):
            rows.pop(0)
        body = [self._split_pipe(r) for r in rows]
        if not body:
            return None
        return ParsedTable(headers=headers, rows=body)

    def _parse_tab_block(self, block: list[str]) -> ParsedTable | None:
        if len(block) < 2:
            return None
        rows = [r.split("\t") for r in block]
        headers = rows.pop(0)
        return ParsedTable(headers=headers, rows=rows)


_table_singleton: TableService | None = None


def get_table_service() -> TableService:
    global _table_singleton
    if _table_singleton is None:
        _table_singleton = TableService()
    return _table_singleton
