import ocr


class TestOcrAllowedTypes:
    def test_unsupported_extension_raises(self):
        import pytest

        with pytest.raises(ValueError):
            ocr.extract_text("file.exe")

    def test_extension_matching_is_case_insensitive(self):
        # .PDF should be accepted
        assert ".pdf" in ocr.ALLOWED_EXT and ".jpg" in ocr.ALLOWED_EXT
        assert ocr._file_is_image("scan.JPG")
        assert not ocr._file_is_image("doc.PDF")


class TestPdfExtraction:
    def test_extracts_embedded_text_from_sample(self):
        import os

        sample = os.path.join(os.path.dirname(__file__), "..", "..", "samples", "jane_wanjiku_sample.pdf")
        if not os.path.exists(sample):
            import pytest

            pytest.skip("sample PDF not present")
        text = ocr.extract_text(sample, openai_client=None)
        assert text.strip(), "expected some extracted text"
        assert "jane" in text.lower() or "wanjiku" in text.lower()


class TestImageFallback:
    def test_image_without_vision_returns_placeholder(self, tmp_path):
        # 1x1 PNG; without an OpenAI client the flow returns a placeholder.
        png = tmp_path / "tiny.png"
        png.write_bytes(
            bytes.fromhex(
                "89504e470d0a1a0a0000000d494844520000000100000001080600000"
                "01f15c4890000000a49444154789c6360000002000100a7419e9800000"
                "00049454e44ae426082"
            )
        )
        text = ocr.extract_text(str(png), openai_client=None)
        assert "trancribe" not in text  # not a real transcription
        assert text  # placeholder text present