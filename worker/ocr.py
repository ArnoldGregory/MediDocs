"""
Text extraction (OCR) layer.

- PDFs: PyMuPDF (fitz) pulls embedded text when the file is a digital PDF.
  If a page has no text, it is rendered to an image and (when an API key is
  present) routed to the OpenAI vision model to transcribe the scan.
- Images (jpg/png): rendered to base64 and sent to OpenAI vision, with a
  graceful fallback if no key is configured.
"""
import base64
import io
import os

ALLOWED_EXT = {".pdf", ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff"}


def _file_is_image(path: str) -> bool:
    return os.path.splitext(path)[1].lower() in {".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff"}


def _encode_image(path: str) -> str:
    with open(path, "rb") as f:
        return base64.b64encode(f.read()).decode("utf-8")


def _vision_transcribe_image_b64(image_b64: str, mime: str, openai_client=None, model: str = "gpt-4o-mini") -> str:
    """Transcribe an image to clean markdown text via OpenAI vision."""
    from openai import OpenAI

    client = openai_client or OpenAI()
    resp = client.chat.completions.create(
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


def extract_text(path: str, openai_client=None, model: str = "gpt-4o-mini", logger=None) -> str:
    """Return raw extracted text for a stored file."""
    ext = os.path.splitext(path)[1].lower()
    if ext not in ALLOWED_EXT:
        raise ValueError(f"Unsupported file type: {ext}")

    if _file_is_image(path):
        mime = "image/png" if ext in {".png", ".tiff", ".tif"} else "image/jpeg"
        try:
            if openai_client is None:
                raise RuntimeError("No OpenAI client for image OCR")
            return _vision_transcribe_image_b64(_encode_image(path), mime, openai_client, model)
        except Exception as e:  # noqa: BLE001
            if logger:
                logger.error(f"Vision OCR failed: {e}")
            return f"[Image could not be transcribed - no vision API available. File: {os.path.basename(path)}]"

    # PDF path
    try:
        import fitz  # PyMuPDF
    except ImportError as e:  # noqa: F841
        raise ValueError("PyMuPDF (fitz) is required for PDF extraction") from e

    full = []
    with fitz.open(path) as doc:
        for page in doc:
            text = page.get_text("text").strip()
            if not text:
                # scanned page -> render + vision, if available
                try:
                    pix = page.get_pixmap(dpi=200)
                    img_bytes = pix.tobytes("png")
                    if openai_client is not None:
                        text = _vision_transcribe_image_b64(
                            base64.b64encode(img_bytes).decode(), "image/png", openai_client, model
                        )
                except Exception:  # noqa: BLE001
                    text = ""
            if text:
                full.append(text)
    return "\n\n".join(full).strip()
