"""Synthetic readback checks. The fixture PDFs do not come from AutoCAD."""
import sys
from pathlib import Path
from io import BytesIO
from pypdf import PdfWriter
from pypdf.generic import DecodedStreamObject, NameObject

sys.path.insert(0, str(Path(sys.argv[1]).resolve()))
from VerifyPlot import inspect_pdf


def make(size=(420, 297), blank=False, pages=1):
    pdf = PdfWriter()
    for _ in range(pages):
        page = pdf.add_blank_page(*(mm*72/25.4 for mm in size))
        if not blank:
            obj = DecodedStreamObject()
            obj.set_data(b"0 G 2 w 100 100 240 140 re S\n")
            page[NameObject("/Contents")] = pdf._add_object(obj)
    raw = BytesIO()
    pdf.write(raw)
    return raw.getvalue()


good = make()
assert inspect_pdf(good, True)["ink_pixels"] > 100
assert inspect_pdf(make((297,420)), False)["pages"] == 1
for data, reason in [(make(blank=True),"BLANK_OR_SOLID_PAGE"),
                     (make((210,297)),"PAGE_NOT_EXPECTED_A3"),
                     (make((297,420)),"PAGE_NOT_EXPECTED_A3"),
                     (make(pages=2),"SINGLE_UNENCRYPTED_PAGE_REQUIRED")]:
    try:
        inspect_pdf(data, True)
    except ValueError as exc:
        assert str(exc) == reason
    else:
        raise AssertionError(reason)
Path(sys.argv[2]).write_bytes(good)
print("PDF checks PASS 6")
