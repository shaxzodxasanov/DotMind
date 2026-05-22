"""Text-to-speech service.

Order of preference:
1. edge-tts (free, online, high quality, Uzbek voices available)
2. pyttsx3 (offline, system SAPI voices on Windows)
3. Stub: emit a 1-second silent WAV header so the UI can still play "something"

Output is always written as an MP3 (edge-tts) or WAV (pyttsx3 / stub) into the
storage dir and the public URL/path is returned.
"""

from __future__ import annotations

import asyncio
import logging
import struct
import wave
from dataclasses import dataclass
from pathlib import Path
from uuid import uuid4

from app.config import get_settings

log = logging.getLogger(__name__)


@dataclass(frozen=True)
class TtsResult:
    path: Path
    engine: str
    mime_type: str


class TtsService:
    def __init__(self) -> None:
        self._settings = get_settings()
        self._audio_dir = self._settings.storage_dir / "audio"
        self._audio_dir.mkdir(parents=True, exist_ok=True)

    def is_live(self) -> bool:
        # We always have at least the silent-stub path.
        return True

    async def synthesize(self, text: str, voice: str = "uz-UZ-MadinaNeural",
                         speed: float = 1.0) -> TtsResult:
        if self._settings.tts_engine == "edge-tts":
            result = await self._try_edge(text, voice, speed)
            if result:
                return result

        result = self._try_pyttsx3(text, speed)
        if result:
            return result

        return self._silent_wav_stub()

    async def _try_edge(self, text: str, voice: str, speed: float) -> TtsResult | None:
        try:
            import edge_tts  # type: ignore
        except Exception as exc:  # noqa: BLE001
            log.debug("edge-tts not installed: %s", exc)
            return None

        out = self._audio_dir / f"{uuid4().hex}.mp3"
        rate = f"+{int((speed - 1) * 100)}%" if speed >= 1 else f"-{int((1 - speed) * 100)}%"
        try:
            communicate = edge_tts.Communicate(text=text, voice=voice, rate=rate)
            await communicate.save(str(out))
            return TtsResult(path=out, engine="edge-tts", mime_type="audio/mpeg")
        except Exception as exc:  # noqa: BLE001
            log.warning("edge-tts failed: %s", exc)
            try:
                out.unlink(missing_ok=True)
            except Exception:  # noqa: BLE001
                pass
            return None

    def _try_pyttsx3(self, text: str, speed: float) -> TtsResult | None:
        try:
            import pyttsx3  # type: ignore
        except Exception as exc:  # noqa: BLE001
            log.debug("pyttsx3 not installed: %s", exc)
            return None
        out = self._audio_dir / f"{uuid4().hex}.wav"
        try:
            engine = pyttsx3.init()
            engine.setProperty("rate", int(180 * speed))
            engine.save_to_file(text, str(out))
            engine.runAndWait()
            if out.exists() and out.stat().st_size > 44:
                return TtsResult(path=out, engine="pyttsx3", mime_type="audio/wav")
        except Exception as exc:  # noqa: BLE001
            log.warning("pyttsx3 failed: %s", exc)
        return None

    def _silent_wav_stub(self) -> TtsResult:
        out = self._audio_dir / f"{uuid4().hex}.wav"
        with wave.open(str(out), "wb") as wf:
            wf.setnchannels(1)
            wf.setsampwidth(2)
            wf.setframerate(22050)
            wf.writeframes(b"\x00\x00" * 22050)  # 1 second of silence
        # Suppress unused import
        _ = struct
        return TtsResult(path=out, engine="silent-stub", mime_type="audio/wav")


_tts_singleton: TtsService | None = None


def get_tts_service() -> TtsService:
    global _tts_singleton
    if _tts_singleton is None:
        _tts_singleton = TtsService()
    return _tts_singleton
