"""Offline extraction evaluator.

Runs the local (deterministic) extraction route over the sample PDF in
../samples and reports per-field accuracy against a hand-checked ground
truth. When OPENAI_API_KEY is set, the OpenAI route is exercised too and
compared, giving an apples-to-apples quality signal before enabling it in
front of real documents.

Usage:
    python eval.py                 # offline route only
    OPENAI_API_KEY=sk-... python eval.py   # offline vs OpenAI
"""
import json
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))

import ocr  # noqa: E402
import parser  # noqa: E402
import vector  # noqa: E402

SAMPLE = os.path.join(os.path.dirname(__file__), "..", "samples", "jane_wanjiku_sample.pdf")

# Field values known to be in the sample document. None = "not present".
GROUND_TRUTH = {
    "patient.first_name": "Jane",
    "patient.last_name": "Wanjiku",
    "patient.gender": "F",
    "encounter.symptoms": None,   # exact string unknown; any non-empty wins
    "encounter.diagnoses": None,
    "encounter.prescriptions": None,
}


def flatten(parsed) -> dict:
    out = {}
    for group in ("patient", "encounter"):
        for k, v in (parsed or {}).get(group, {}).items():
            out[f"{group}.{k}"] = v
    return out


def evaluate(route: dict) -> float:
    fields = flatten(route.get("parsed"))
    correct = 0
    total = 0
    for key, expected in GROUND_TRUTH.items():
        total += 1
        actual = fields.get(key) or ""
        if expected is None:
            if actual.strip():
                correct += 1
            continue
        if str(actual).strip().lower() == str(expected).strip().lower():
            correct += 1
    return correct / total


def main():
    if not os.path.exists(SAMPLE):
        print(f"Sample not found: {SAMPLE}")
        return 1

    text = ocr.extract_text(SAMPLE, openai_client=None)
    print(f"OCR chars: {len(text)}")

    routes = {"local": {"parsed": parser.parse_locally(text)}}

    if os.getenv("OPENAI_API_KEY"):
        from openai import OpenAI

        client = OpenAI()
        routes["openai"] = {"parsed": parser.parse_with_openai(text, openai_client=client)}

    for name, route in routes.items():
        score = evaluate(route)
        confidence = parser.confidence_of(route["parsed"])
        print(json.dumps(route["parsed"], indent=2))
        print(f"[{name}] field-accuracy={score:.0%} confidence={confidence:.2f}")

    # Smoke-check the vector path round-trips regardless of keys.
    result = vector.upsert("eval-1", text, {"file_name": "eval"}, openai_client=None)
    hits = vector.search("jane wanjiku malaria", top_k=1, openai_client=None)
    engine = result.get("engine", "?")
    print(f"vector: engine={engine} top_hit={hits[0]['id'] if hits else 'none'}")
    return 0


if __name__ == "__main__":
    sys.exit(main())