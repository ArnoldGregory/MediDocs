import os
from dotenv import load_dotenv

load_dotenv()

# AI keys are read from env (worker/.env or system env). Missing keys
# are tolerated: the pipeline degrades gracefully to local parsing and a
# local in-memory vector index, so the whole flow stays testable offline.
#
# Chat/OCR (text + vision) run through Groq. Groq has no embedding API, so
# vector embeddings are always computed locally (deterministic hash) — the
# Pinecone key only controls which store the vectors are written to/queries.

GROQ_API_KEY = os.getenv("GROQ_API_KEY", "").strip()
GROQ_MODEL = os.getenv("GROQ_MODEL", "llama-3.3-70b-versatile").strip()
GROQ_VISION_MODEL = os.getenv("GROQ_VISION_MODEL", "llama-3.2-90b-vision-preview").strip()

PINECONE_API_KEY = os.getenv("PINECONE_API_KEY", "").strip()
PINECONE_INDEX = os.getenv("PINECONE_INDEX", "medidocs").strip()

# Local persistence for the fallback vector index
LOCAL_INDEX_PATH = os.path.join(os.path.dirname(__file__), "local_index.json")


def has_groq() -> bool:
    return bool(GROQ_API_KEY)


def has_pinecone() -> bool:
    return bool(PINECONE_API_KEY)
