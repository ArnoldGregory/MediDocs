"""
Thin abstraction over the Groq chat-completions API.

Keeps the two AI call-sites (vision OCR + JSON extraction) on the same client
and request shape, so ocr.py / parser.py don't each fork the Groq SDK. If no
API key is configured these helpers raise, and the callers fall back to their
offline paths.
"""
import base64
import os

from groq import Groq

import config


def client() -> Groq:
    """Return a shared Groq client (throws if no API key is configured)."""
    if not config.has_groq():
        raise RuntimeError("GROQ_API_KEY is not set")
    return Groq()


def _encode_image(path: str) -> str:
    with open(path, "rb") as f:
        return base64.b64encode(f.read()).decode("utf-8")


def vision_transcribe(image_path: str, mime: str, model: str | None = None) -> str:
    """Transcribe an image to clean markdown via a Groq vision model."""
    model = model or config.GROQ_VISION_MODEL
    image_b64 = _encode_image(image_path)
    resp = client().chat.completions.create(
        model=model,
        messages=[
            {
                "role": "system",
                "content": (
                    "You are a medical document OCR assistant. Transcribe the "
                    "patient record image verbatim into clean markdown text, "
                    "preserving structure such as Patient Name, DOB, Symptoms, "
                    "Diagnoses, and Prescriptions. Keep all clinical detail."
                ),
            },
            {
                "role": "user",
                "content": [
                    {"type": "text", "text": "Transcribe this patient record image."},
                    {
                        "type": "image_url",
                        "image_url": {"url": f"data:{mime};base64,{image_b64}"},
                    },
                ],
            },
        ],
        max_tokens=1500,
    )
    return resp.choices[0].message.content or ""


def vision_transcribe_b64(image_b64: str, mime: str, model: str | None = None) -> str:
    """Transcribe already-base64-encoded image bytes (used for rendered pages)."""
    model = model or config.GROQ_VISION_MODEL
    resp = client().chat.completions.create(
        model=model,
        messages=[
            {
                "role": "system",
                "content": (
                    "You are a medical document OCR assistant. Transcribe the "
                    "patient record image verbatim into clean markdown text, "
                    "preserving structure such as Patient Name, DOB, Symptoms, "
                    "Diagnoses, and Prescriptions. Keep all clinical detail."
                ),
            },
            {
                "role": "user",
                "content": [
                    {"type": "text", "text": "Transcribe this patient record image."},
                    {
                        "type": "image_url",
                        "image_url": {"url": f"data:{mime};base64,{image_b64}"},
                    },
                ],
            },
        ],
        max_tokens=1500,
    )
    return resp.choices[0].message.content or ""
