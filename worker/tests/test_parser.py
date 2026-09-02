import parser


class TestParseLocally:
    def test_full_record_parses_patient_and_encounter(self):
        text = """
        Patient Name: Jane Wanjiku
        Date of Birth: 1988-05-12
        Gender: Female
        Phone: 0712345678
        National ID: 34567890
        Attending Physician: Dr. Peter Otieno
        Facility: Kenyatta National Hospital
        Symptoms: Persistent fever for 5 days; severe headache; joint pain
        Diagnoses: Malaria (Plasmodium falciparum); Dehydration
        Prescriptions: Artemether-Lumefantrine 80/480mg twice daily for 3 days
        """
        out = parser.parse_locally(text)
        p = out["patient"]
        e = out["encounter"]

        assert p["first_name"] == "Jane"
        assert p["last_name"] == "Wanjiku"
        assert p["dob"] == "1988-05-12"
        assert p["gender"] == "F"
        assert p["phone"] == "0712345678"
        assert p["national_id"] == "34567890"
        assert e["doctor"].startswith("Dr.")
        assert "Kenyatta" in e["facility"]
        assert "malaria" in e["diagnoses"].lower()
        assert "Artemether" in e["prescriptions"]

    def test_missing_optional_fields_are_null_not_crash(self):
        out = parser.parse_locally("")
        assert out["patient"]["first_name"] is None
        assert out["patient"]["dob"] is None
        # encounter_date defaults to today rather than crashing
        assert len(out["encounter"]["encounter_date"]) == 10

    def test_dob_formats_normalized(self):
        assert parser._parse_dob("12/05/1988") == "1988-05-12"
        assert parser._parse_dob("1988/5/12") == "1988-05-12"
        assert parser._parse_dob("unknown") is None

    def test_gender_m_and_f_normalized(self):
        assert parser.parse_locally("Gender: Male")["patient"]["gender"] == "M"
        assert parser.parse_locally("Gender: Female")["patient"]["gender"] == "F"
        assert parser.parse_locally("Gender: Other")["patient"]["gender"] is None


class TestConfidence:
    def test_complete_extraction_scores_high(self):
        text = """
        Patient Name: Jane Wanjiku
        Date of Birth: 1988-05-12
        Gender: Female
        National ID: 34567890
        Phone: 0712345678
        Symptoms: Persistent fever; headache
        Diagnoses: Malaria
        Prescriptions: Artemether-Lumefantrine
        """
        parsed = parser.parse_locally(text)
        assert parser.confidence_of(parsed) >= 0.7

    def test_empty_extraction_scores_zero(self):
        assert parser.confidence_of({"patient": {}, "encounter": {}}) == 0.0
        assert parser.confidence_of(None) == 0.0

    def test_partial_extraction_scores_mid(self):
        parsed = parser.parse_locally("Symptoms: fever\nDiagnoses: Malaria")
        assert 0.0 < parser.confidence_of(parsed) < 1.0


class TestNormalize:
    def test_openai_style_output_is_normalized(self):
        data = {
            "patient": {"dob": "05/12/1988", "gender": "female"},
            "encounter": {},
        }
        out = parser._normalize(data)
        # _parse_dob reads the sparse format as DD/MM/YYYY
        assert out["patient"]["dob"] == "1988-12-05"
        assert out["patient"]["gender"] == "F"