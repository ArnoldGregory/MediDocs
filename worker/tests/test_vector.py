import os

import config
import vector


class TestLocalVector:
    def test_hash_embedding_is_deterministic_and_bounded(self):
        a = vector._hash_embedding("malaria fever treatment")
        b = vector._hash_embedding("malaria fever treatment")
        assert a == b
        assert len(a) > 0

    def test_upsert_and_search_roundtrip(self, tmp_path, monkeypatch):
        monkeypatch.setattr(config, "PINECONE_API_KEY", "")
        monkeypatch.setattr(config, "LOCAL_INDEX_PATH", str(tmp_path / "index.json"))
        monkeypatch.setattr(config, "OPENAI_API_KEY", "")

        meta = {"document_id": "1", "diagnoses": "Malaria"}
        got = vector.upsert("1", "fever malaria treatment", meta, openai_client=None)
        assert got["engine"] == "local"
        assert got["vector_id"] == "1"

        results = vector.search("malaria", top_k=5, openai_client=None)
        assert any(r["id"] == "1" for r in results)

    def test_search_on_empty_index_returns_empty(self, tmp_path, monkeypatch):
        monkeypatch.setattr(config, "PINECONE_API_KEY", "")
        monkeypatch.setattr(config, "LOCAL_INDEX_PATH", str(tmp_path / "empty.json"))
        assert vector.search("anything", top_k=5, openai_client=None) == []

    def test_upsert_replaces_existing_id(self, tmp_path, monkeypatch):
        monkeypatch.setattr(config, "PINECONE_API_KEY", "")
        monkeypatch.setattr(config, "LOCAL_INDEX_PATH", str(tmp_path / "index.json"))

        def fake_embed(text, openai_client=None):
            return [1.0] * 64

        import vector as vec

        monkeypatch.setattr(vec, "_embed", fake_embed)
        real_openai = getattr(config, "OPENAI_API_KEY", "")
        monkeypatch.setattr(config, "OPENAI_API_KEY", real_openai)

        vec.upsert("1", "a", {"v": 1}, openai_client=None)
        vec.upsert("1", "b", {"v": 2}, openai_client=None)
        rows = vec._load_local()
        assert len(rows) == 1
        assert rows[0]["metadata"]["v"] == 2