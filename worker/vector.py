"""
Vector ingestion + semantic search.

When a Pinecone key is present, embeddings are computed via OpenAI and
upserted to the Pinecone index using the document_id as the primary key
(vector id == document id == the database foreign key hook).

When Pinecone is unavailable, a local JSON index (id -> {embedding, metadata})
is used so the full pipeline remains testable offline. Both routes return a
vector_id equal to the document_id.
"""
import json
import os
import threading

import config

_lock = threading.Lock()


def _embed(text: str, openai_client=None, model: str = "text-embedding-3-small") -> list[float]:
    if openai_client is not None:
        try:
            resp = openai_client.embeddings.create(model=model, input=text)
            return resp.data[0].embedding
        except Exception:  # noqa: BLE001
            # Pinecone online path failed; fall through to offline vector
            pass
    # deterministic offline vector (no API key or API failure)
    return _hash_embedding(text)


def _hash_embedding(text: str, dim: int = 384) -> list[float]:
    """Deterministic offline embedding: mean of token feature vectors."""
    import hashlib
    import numpy as np

    tokens = text.lower().split()
    vec = np.zeros(dim, dtype=float)
    if not tokens:
        return vec.tolist()
    for tok in tokens:
        h = hashlib.sha256(tok.encode()).digest()
        idx = int.from_bytes(h[:8], "big") % dim
        sign = 1.0 if h[8] % 2 == 0 else -1.0
        vec[idx] += sign
    norm = float(np.linalg.norm(vec)) or 1.0
    return (vec / norm).tolist()


# ── Local fallback index ──────────────────────────────────────────────
def _load_local() -> list[dict]:
    if not os.path.exists(config.LOCAL_INDEX_PATH):
        return []
    try:
        with open(config.LOCAL_INDEX_PATH, "r", encoding="utf-8") as f:
            return json.load(f)
    except Exception:  # noqa: BLE001
        return []


def _save_local(rows: list[dict]):
    with open(config.LOCAL_INDEX_PATH, "w", encoding="utf-8") as f:
        json.dump(rows, f)


def upsert(document_id: str, text: str, metadata: dict, openai_client=None) -> dict:
    """Upsert an embedding keyed by document_id. Returns {vector_id, engine}."""
    vector = _embed(text, openai_client)

    if config.has_pinecone():
        try:
            from pinecone import Pinecone

            pc = Pinecone(api_key=config.PINECONE_API_KEY)
            idx = pc.Index(config.PINECONE_INDEX)
            idx.upsert(
                vectors=[{"id": document_id, "values": vector, "metadata": metadata}]
            )
            return {"vector_id": document_id, "engine": "pinecone"}
        except Exception as e:  # noqa: BLE001
            # fall through to local index rather than failing the whole job
            pass

    # local fallback
    with _lock:
        rows = [r for r in _load_local() if r["id"] != document_id]
        rows.append({"id": document_id, "values": vector, "metadata": metadata})
        _save_local(rows)
    return {"vector_id": document_id, "engine": "local"}


def search(query: str, top_k: int = 10, openai_client=None) -> list[dict]:
    """Semantic search over the active index.

    When Pinecone is configured, the live index is queried and results are
    mapped to the same document_id + metadata shape the local path returns.
    Without keys, the deterministic local index is searched instead, so the
    endpoint keeps working offline.
    """
    q_vec = _embed(query, openai_client)

    if config.has_pinecone():
        try:
            from pinecone import Pinecone

            pc = Pinecone(api_key=config.PINECONE_API_KEY)
            idx = pc.Index(config.PINECONE_INDEX)
            resp = idx.query(vector=q_vec, top_k=top_k, include_metadata=True)
            out = []
            for m in (resp.get("matches") or []):
                meta = m.get("metadata") or {}
                out.append({
                    "score": float(m.get("score") or 0.0),
                    "id": str(m.get("id") or meta.get("document_id", "")),
                    "metadata": meta,
                })
            return out
        except Exception:  # noqa: BLE001
            # Pinecone unreachable: fall back to the local index below.
            pass

    with _lock:
        rows = _load_local()
    if not rows:
        return []

    scored = []
    for r in rows:
        v = r.get("values") or []
        if not v:
            continue
        score = _cosine(q_vec, v)
        scored.append({"score": score, "id": r["id"], "metadata": r.get("metadata", {})})
    scored.sort(key=lambda x: x["score"], reverse=True)
    return scored[:top_k]


def _cosine(a: list[float], b: list[float]) -> float:
    import numpy as np

    va, vb = np.array(a), np.array(b)
    denom = float(np.linalg.norm(va) * np.linalg.norm(vb))
    if denom == 0:
        return 0.0
    return float(np.dot(va, vb) / denom)
