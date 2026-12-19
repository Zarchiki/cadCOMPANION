import sys, hashlib, json
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent / 'Client'))
from VerifyPlot import inspect_pdf
import pypdfium2 as pdf
a,b=[Path(p).read_bytes() for p in sys.argv[1:]]
key=b"/PageMode /UseOutlines"
assert a.count(key)==1 and a.replace(key,b" "*len(key))==b
qa=inspect_pdf(b,True)
assert not qa["warnings"]
def render(data):
    with pdf.PdfDocument(data) as doc:
        return doc[0].render(scale=2).to_pil().tobytes()
assert render(a)==render(b)
qa.update(render_identical=True,sha256=hashlib.sha256(b).hexdigest())
Path(sys.argv[2]).with_suffix(".json").write_text(json.dumps(qa))
print(qa)
