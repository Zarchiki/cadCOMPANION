"""Read-only reconciliation of one local A3 plot. Never enqueue or issue a drawing."""
import hashlib
import io
import json
import re
import sys
from pathlib import Path


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def plain(path):
    for entry in (path, *path.parents):
        require(not entry.is_symlink() and not getattr(entry, "is_junction", lambda: False)(), "LINK")
    require(path.is_absolute() and ".." not in path.parts, "PATH")
    return path


def digest(data):
    return hashlib.sha256(data).hexdigest().upper()


def file_hash(path):
    with plain(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def read_json(path):
    require(plain(path).stat().st_size <= 65536, "OVERSIZE_RECORD")
    data = path.read_bytes()
    return json.loads(data), digest(data)


def inspect_pdf(data, landscape):
    from pypdf import PdfReader
    import pypdfium2 as pdfium

    from pypdf.errors import PdfReadError

    warnings = []
    try:
        reader = PdfReader(io.BytesIO(data), strict=True)
        count = len(reader.pages)
    except PdfReadError as exc:
        # A DWG To PDF catalog may specify both layer and bookmark sidebar modes.
        # Permit only these two exact entries for a diagnostic readback. Never
        # rewrite the file or upgrade this outcome to a clean validation pass.
        if not re.fullmatch(r"Multiple definitions in dictionary at byte 0x[\da-fA-F]+ for key /PageMode", str(exc)):
            raise
        catalogs = [obj for obj in data.split(b"endobj") if b"/Type /Catalog" in obj]
        require(len(catalogs) == 1 and data.count(b"/PageMode") == 2 and
                re.findall(rb"/PageMode\s+(/\w+)", catalogs[0]) == [b"/UseOC", b"/UseOutlines"],
                "AMBIGUOUS_CATALOG")
        warnings.append("DUPLICATE_CATALOG_PAGEMODE")
        reader = PdfReader(io.BytesIO(data), strict=False)
        count = len(reader.pages)
    require(not reader.is_encrypted and count == 1, "SINGLE_UNENCRYPTED_PAGE_REQUIRED")
    page = reader.pages[0]
    expected = (420, 297) if landscape else (297, 420)
    for box in (page.mediabox, page.cropbox):
        size = [float(n) * page.user_unit * 25.4 / 72 for n in (box.width, box.height)]
        if page.rotation % 180:
            size.reverse()
        require(all(abs(a - b) <= 0.65 for a, b in zip(size, expected)), "PAGE_NOT_EXPECTED_A3")
    document = pdfium.PdfDocument(data)
    try:
        require(len(document) == 1, "RENDER_PAGE_COUNT")
        view = document[0]
        actual = [round(v * 25.4 / 72, 3) for v in view.get_size()]
        require(all(abs(a - b) <= 0.65 for a, b in zip(actual, expected)), "RENDER_SIZE_MISMATCH")
        bitmap = view.render(scale=1.5)
        try:
            image = bitmap.to_pil().convert("L")
            ink = sum(image.histogram()[:235])
            require(ink >= 100 and ink < image.width * image.height * 0.99, "BLANK_OR_SOLID_PAGE")
        finally:
            bitmap.close()
            view.close()
    finally:
        document.close()
    return {"warnings": warnings, "page_mm": actual, "pages": 1, "ink_pixels": ink}


def verify(root, job):
    require(re.fullmatch("[a-f0-9]{32}", job), "BAD_ID")
    folder = plain(root / "plots" / job)
    plan, pin = read_json(folder / "plan.json")
    intent, _ = read_json(folder / "intent.json")
    request, claim = read_json(root / "claimed" / (job + ".json"))
    receipt = root / "receipts" / (job + ".json")
    source = folder / "sheet.dwg"
    pdf = folder / "sheet.pdf"
    require(plan["id"] == job == intent["id"] and Path(plan["stage"]) == folder and
            Path(plan["copy"]) == source == Path(request["source"]) and
            intent["claim_sha256"] == claim and request["operation"] == "plot_staged_a3" and
            pin == intent["plan_sha256"] == request["plan_sha256"], "PLAN_OR_CLAIM_MISMATCH")
    reply = read_json(receipt)[0] if plain(receipt).exists() else None
    if reply is not None:
        require(reply["id"] == job, "RECEIPT_ID")
        if reply["status"] == "HOLD":
            raise ValueError(reply.get("reason", "WRITER_HOLD"))
    record, stamp = read_json(root / "publication" / (job + ".json"))
    moved = plain(root / "publication" / (job + ".moved"))
    require(moved.stat().st_size == 64 and moved.read_text("ascii") == stamp, "UNCONFIRMED_MOVE")
    require(record["id"] == job and record["claim_sha256"] == claim and Path(record["source"]) == source
            and Path(record["revision"]) == pdf, "PUBLICATION_MISMATCH")
    require(file_hash(source) == file_hash(Path(plan["original"])) == request["source_sha256"]
            == plan["source_sha256"] == record["source_sha256"], "SOURCE_DRIFT")
    require(plain(pdf).stat().st_size <= 128 * 1024 * 1024, "PDF_TOO_LARGE")
    data = pdf.read_bytes()
    sha = digest(data)
    require(sha == record["revision_sha256"], "PDF_DRIFT")
    recovered = reply is None or reply["status"] == "PDF_PUBLISHED_RECEIPT_ERROR"
    if not recovered:
        require(reply["status"] == "PDF_PUBLISHED_PENDING_QA" and reply["sha256"] == sha and
                Path(reply["pdf"]) == pdf and reply["pid"] == request["host_pid"] and
                reply["source_sha256"] == record["source_sha256"], "RECEIPT_DRIFT")
    checks = inspect_pdf(data, plan["landscape"])
    require(file_hash(pdf) == sha, "PDF_CHANGED_DURING_QA")
    status = "PDF_RECOVERED_QA_PASS" if recovered else "PDF_QA_PASS"
    if checks["warnings"]:
        status = "PDF_QA_WARNING"
    return dict(status=status, recovered=recovered, pdf=str(pdf),
                sha256=sha, layout=plan["layout"], **checks)


if __name__ == "__main__":
    key = sys.argv[2]
    try:
        result = verify(Path(sys.argv[1]), key)
    except Exception as error:
        result = dict(status="HOLD", reason=str(error))
    print(json.dumps(dict(id=key, automatic_replay=False, release=False, **result)))
