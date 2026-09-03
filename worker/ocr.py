"""
Text extraction (OCR) layer.

- PDFs: PyMuPDF (fitz) pulls embedded text when the file is a digital PDF.
  If a page has no text, it is rendered to an image and (when a GROQ_API_KEY is
  present) routed to a Groq vision model to transcribe the scan.
- Images (jpg/png): rendered to base64 and sent to Groq vision, with a
  graceful fallback if no key is configured.
"""
import base64
import os

ALLOWED_EXT = {".pdf", ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff"}


def _file_is_image(path: str) -> bool:
    return os.path.splitext(path)[1].lower() in {".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff"}


def _encode_image(path: str) -> str:
    with open(path, "rb") as f:
        return base64.b64encode(f.read()).decode("utf-8")


def extract_text(path: str, client=None, model: str | None = None, logger=None) -> str:
    """Return raw extracted text for a stored file.

    `client` and `model` are accepted for API symmetry but the vision call goes
    through the shared Groq provider (provider.vision_transcribe[_b64]).
    """
    ext = os.path.splitext(path)[1].lower()
    if ext not in ALLOWED_EXT:
        raise ValueError(f"Unsupported file type: {ext}")

    if _file_is_image(path):
        mime = "image/png" if ext in {".png", ".tiff", ".tif"} else "image/jpeg"
        try:
            import provider

            return provider.vision_transcribe(path, mime, model=model)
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
                    try:
                        import provider

                        text = provider.vision_transcribe_b64(
                            base64.b64encode(img_bytes).decode(), "image/png", model=model
                        )
                    except Exception as e:  # noqa: BLE001
                        if logger:
                            logger.error(f"Vision OCR failed: {e}")
                        text = ""
                except Exception:  # noqa: BLE001
                    text = ""
            if text:
                full.append(text)
    return "\n\n".join(full).strip()
