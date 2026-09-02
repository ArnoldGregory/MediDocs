"""
MediDocs AI Worker — FastAPI microservice.

Endpoints:
  GET  /health                -> {status, openai, pinecone}
  POST /process               -> {document_id, ocr_text, parsed, vector}
  POST /search                -> semantic search over the local/fallback index

The .NET BackgroundService POSTs to /process after a clerk uploads a file.
"""
import os
import logging

from fastapi import FastAPI, HTTPException
from pydantic import BaseModel

import config
import ocr
import parser as file_parser
import vector

logging.basicConfig(level=logging.INFO)
logger = logging.getLogger("medidocs-worker")

_openai_client = None
if config.has_openai():
    from openai import OpenAI

    _openai_client = OpenAI(api_key=config.OPENAI_API_KEY)

app = FastAPI(title="MediDocs AI Worker", version="1.0.0")


class ProcessRequest(BaseModel):
    document_id: int
    file_path: str
    file_name: str = ""


class SearchRequest(BaseModel):
    query: str
    top_k: int = 10


@app.get("/health")
def health():
    return {"status": "ok", "openai": config.has_openai(), "pinecone": config.has_pinecone()}


@app.post("/process")
def process(req: ProcessRequest):
    if req.document_id <= 0:
        raise HTTPException(status_code=400, detail="document_id is required")
    if not os.path.exists(req.file_path):
        raise HTTPException(status_code=404, detail=f"File not found: {req.file_path}")

    try:
        raw_text = ocr.extract_text(req.file_path, openai_client=_openai_client,
                                    model=config.OPENAI_MODEL, logger=logger)
    except Exception as e:  # noqa: BLE001
        logger.exception("OCR failed")
        return {
            "document_id": req.document_id,
            "success": False,
            "error": f"OCR failed: {e}",
            "ocr_text": "",
            "parsed": None,
            "vector": None,
        }

    parsed = file_parser.parse_with_openai(raw_text, openai_client=_openai_client,
                                           model=config.OPENAI_MODEL, logger=logger)
    confidence = file_parser.confidence_of(parsed)

    metadata = {
        "document_id": str(req.document_id),
        "file_name": req.file_name or "",
        "patient": f"{parsed['patient'].get('first_name') or ''} {parsed['patient'].get('last_name') or ''}".strip(),
        "diagnoses": parsed["encounter"].get("diagnoses") or "",
        "symptoms": parsed["encounter"].get("symptoms") or "",
    }
    try:
        vec = vector.upsert(str(req.document_id), raw_text, metadata, openai_client=_openai_client)
    except Exception as e:  # noqa: BLE001
        logger.exception("Vector upsert failed")
        vec = {"vector_id": str(req.document_id), "engine": "error", "error": str(e)}

    return {
        "document_id": req.document_id,
        "success": True,
        "error": None,
        "ocr_text": raw_text,
        "parsed": parsed,
        "confidence": confidence,
        "vector": vec,
    }


@app.post("/search")
def search(req: SearchRequest):
    if not req.query.strip():
        return {"results": []}
    results = vector.search(req.query, req.top_k, openai_client=_openai_client)
    return {"results": results}


if __name__ == "__main__":
    import uvicorn

    uvicorn.run(app, host="0.0.0.0", port=8010)
