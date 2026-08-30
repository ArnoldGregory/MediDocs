import os
from dotenv import load_dotenv

load_dotenv()

# AI keys are read from env (worker/.env or system env). Missing keys
# are tolerated: the pipeline degrades gracefully to local parsing and a
# local in-memory vector index, so the whole flow stays testable offline.

OPENAI_API_KEY = os.getenv("OPENAI_API_KEY", "").strip()
OPENAI_MODEL = os.getenv("OPENAI_MODEL", "gpt-4o-mini").strip()

PINECONE_API_KEY = os.getenv("PINECONE_API_KEY", "").strip()
PINECONE_INDEX = os.getenv("PINECONE_INDEX", "medidocs").strip()

# Local persistence for the fallback vector index
LOCAL_INDEX_PATH = os.path.join(os.path.dirname(__file__), "local_index.json")


def has_openai() -> bool:
    return bool(OPENAI_API_KEY)


def has_pinecone() -> bool:
    return bool(PINECONE_API_KEY)
