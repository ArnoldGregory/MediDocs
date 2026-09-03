"""
Structured extraction: turns raw OCR text into a JSON object matching the
MediDocs relational schema (patients / encounters).

Preferred route: Groq (llama-3.3) with a strict JSON schema.
Fallback route: deterministic local regex/heuristic parsing so the pipeline
runs offline with no API key.
"""
import json
import re
from datetime import datetime

SCHEMA = """
{
  "patient": {
    "first_name": string|null,
    "last_name": string|null,
    "dob": "YYYY-MM-DD"|null,
    "gender": "M"|"F"|null,
    "phone": string|null,
    "national_id": string|null
  },
  "encounter": {
    "encounter_date": "YYYY-MM-DD"|null,
    "facility": string|null,
    "doctor": string|null,
    "symptoms": string,
    "diagnoses": string,
    "prescriptions": string
  }
}
"""


def _parse_dob(raw: str) -> str | None:
    if not raw:
        return None
    m = re.search(r"(\d{4})[-/](\d{1,2})[-/](\d{1,2})", raw)
    if m:
        y, mo, d = m.groups()
        return f"{y}-{int(mo):02d}-{int(d):02d}"
    m = re.search(r"(\d{1,2})[-/](\d{1,2})[-/](\d{4})", raw)
    if m:
        d, mo, y = m.groups()
        return f"{y}-{int(mo):02d}-{int(d):02d}"
    return None


def parse_with_groq(text: str, client=None, model: str | None = None, logger=None) -> dict:
    """Extract structured data using Groq JSON mode; falls back to local parsing."""
    try:
        import provider
    except Exception as e:  # noqa: BLE001
        if logger:
            logger.error(f"Provider import failed, falling back to local: {e}")
        return parse_locally(text)

    if not provider.config.has_groq():
        return parse_locally(text)

    system = (
        "You extract structured medical data from patient record OCR text. "
        "Return ONLY valid JSON matching this schema (no markdown fences):\n"
        + SCHEMA
    )
    try:
        resp = provider.client().chat.completions.create(
            model=model or provider.config.GROQ_MODEL,
            response_format={"type": "json_object"},
            messages=[
                {"role": "system", "content": system},
                {"role": "user", "content": text},
            ],
            temperature=0,
            max_tokens=1200,
        )
        raw = resp.choices[0].message.content or "{}"
        data = json.loads(raw)
        return _normalize(data)
    except Exception as e:  # noqa: BLE001
        if logger:
            logger.error(f"Groq parse failed, falling back to local: {e}")
        return parse_locally(text)


def parse_locally(text: str) -> dict:
    t = text or ""
    low = t.lower()

    def grab_labels(labels: tuple, max_len: int = 120) -> str | None:
        # Build an alternation of label patterns, longest first so "date of
        # birth" wins over "date".
        pats = sorted(labels, key=len, reverse=True)
        regex = r"(?P<label>" + "|".join(re.escape(l) for l in pats) + r")\s*[:>\-]?\s*(?P<val>[^\n\r]+)"
        m = re.search(regex, t, re.IGNORECASE)
        if m and m.group("val"):
            val = m.group("val").strip().strip(":;")
            if val:
                return val[:max_len]
        return None

    # Patient name often appears as "Patient Name", "Patient's Name", or "Name"
    name_val = grab_labels(("patient's name", "patient name", "patient name :", "name"))
    first = None
    last = None
    if name_val:
        parts = [p for p in name_val.split() if p]
        if len(parts) >= 2:
            # best-effort: treat last token as surname
            last = parts[-1]
            first = " ".join(parts[:-1])
        elif parts:
            first = parts[0]

    f = grab_labels(("first name", "given name"))
    if f:
        first = f
    l = grab_labels(("last name", "surname", "family name"))
    if l:
        last = l

    dob_raw = grab_labels(("date of birth", "dob", "birth date", "birthday"))
    gender_raw = grab_labels(("gender", "sex"))
    phone = grab_labels(("phone number", "phone", "tel", "mobile", "contact"))
    nat = grab_labels(("national id", "id number", "id no", "id"))
    facility = grab_labels(("facility", "hospital", "clinic", "health center", "health centre"))
    doctor = grab_labels(("attending physician", "doctor", "physician", "clinician", "attending"))

    gender = None
    if gender_raw:
        g = gender_raw.lower()
        gender = "F" if g.startswith("f") else "M" if g.startswith("m") else None

    SECTION_NAMES = [
        "symptoms", "complaints", "presenting complaints", "history of presenting",
        "diagnoses", "diagnosis", "assessment", "impression",
        "prescriptions", "medications", "medication", "rx", "treatment",
        "patient", "doctor", "facility", "laboratory", "labs", "tests", "plan",
        "vitals", "physical examination",
    ]

    def section(title: str, aliases: tuple) -> str:
        lines = t.splitlines()
        started = False
        collected = []
        for ln in lines:
            s = ln.strip()
            if not s:
                continue
            sl = s.lower()
            is_header = sl.startswith((title.lower(),)) or any(sl.startswith(a + ":") or sl.startswith(a + " ") for a in aliases)
            if is_header:
                started = True
                continue
            if started:
                # stop when we hit the next known section header
                if any(sl.startswith(n + ":") or sl == n or sl.startswith(n + " ") for n in SECTION_NAMES
                       if n not in aliases):
                    break
                collected.append(s)
        return " ".join(collected).strip()

    symptoms = section("symptoms", ("symptoms", "complaints", "presenting"))
    diagnoses_raw = section("diagnoses", ("diagnoses", "diagnosis", "assessment"))
    prescriptions = section("prescriptions", ("prescriptions", "medications", "medication", "rx"))

    # Generic fallbacks when sections weren't labelled
    if not symptoms:
        m = re.search(r"symptoms?\s*:?\s*([^\n]*)", t, re.IGNORECASE)
        symptoms = m.group(1).strip() if m else ""
    if not diagnoses_raw:
        m = re.search(r"diagnos[ei]s\s*:?\s*([^\n]*)", t, re.IGNORECASE)
        diagnoses_raw = m.group(1).strip() if m else ""
    if not prescriptions:
        m = re.search(r"prescriptions?\s*:?\s*([^\n]*)", t, re.IGNORECASE)
        prescriptions = m.group(1).strip() if m else ""

    return _normalize({
        "patient": {
            "first_name": first,
            "last_name": last,
            "dob": _parse_dob(dob_raw or ""),
            "gender": gender,
            "phone": phone,
            "national_id": nat,
        },
        "encounter": {
            "encounter_date": _parse_dob(grab_labels(("encounter date", "date of encounter", "visit date", "appointment date"))) or (
                datetime.now().strftime("%Y-%m-%d")
            ),
            "facility": facility,
            "doctor": doctor,
            "symptoms": symptoms or "",
            "diagnoses": diagnoses_raw or "",
            "prescriptions": prescriptions or "",
        },
    })


def _normalize(data: dict) -> dict:
    p = data.get("patient") or {}
    e = data.get("encounter") or {}
    p_out = {
        "first_name": p.get("first_name") or None,
        "last_name": p.get("last_name") or None,
        "dob": _parse_dob(str(p.get("dob") or "")) if p.get("dob") else None,
        "gender": (p.get("gender") or "").strip().upper()[:1] or None,
        "phone": p.get("phone") or None,
        "national_id": p.get("national_id") or None,
    }
    e_out = {
        "encounter_date": _parse_dob(str(e.get("encounter_date") or "")) or datetime.now().strftime("%Y-%m-%d"),
        "facility": e.get("facility") or None,
        "doctor": e.get("doctor") or None,
        "symptoms": e.get("symptoms") or "",
        "diagnoses": e.get("diagnoses") or "",
        "prescriptions": e.get("prescriptions") or "",
    }
    return {"patient": p_out, "encounter": e_out}


def confidence_of(parsed: dict) -> float:
    """Deterministic 0..1 confidence from how complete an extraction is.

    Counts the fields a clinician actually needs to sign off: patient
    identity (name, dob, gender, national id, phone) plus the clinical
    section content (symptoms, diagnoses, prescriptions). No API needed,
    so the offline fallback still produces a reviewable score.
    """
    p = (parsed or {}).get("patient") or {}
    e = (parsed or {}).get("encounter") or {}
    weights = {
        "first_name": 2.0,
        "last_name": 2.0,
        "dob": 2.0,
        "gender": 1.0,
        "national_id": 1.0,
        "phone": 1.0,
        "symptoms": 3.0,
        "diagnoses": 3.0,
        "prescriptions": 2.0,
    }
    filled_total = 0.0
    max_total = 0.0
    for key, weight in weights.items():
        max_total += weight
        val = (p if key in ("first_name", "last_name", "dob", "gender", "national_id", "phone") else e).get(key) or ""
        if str(val).strip():
            filled_total += weight
    if max_total == 0:
        return 0.0
    return round(filled_total / max_total, 4)
