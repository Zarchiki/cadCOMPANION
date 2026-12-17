import math

def measure_witness(page,w,points):
    """Match both ends on centered full-bleed paper. Unknown/split paths stay on hold."""
    import ctypes as ct
    from pypdfium2 import raw as api
    a,b=[(210+(x-(w[0]+w[2])/2)/w[4],148.5+(y-(w[1]+w[3])/2)/w[4]) for x,y in points]
    expected=math.dist(a,b)
    if expected<25:
        raise ValueError('short witness')
    for obj in page.get_objects(filter=[api.FPDF_PAGEOBJ_PATH],max_depth=1):
        t=obj.get_matrix()
        prev=None
        for i in range(api.FPDFPath_CountSegments(obj)):
            seg=api.FPDFPath_GetPathSegment(obj,i)
            x,y=ct.c_float(),ct.c_float()
            if not api.FPDFPathSegment_GetPoint(seg,ct.byref(x),ct.byref(y)):
                prev=None
                continue
            cur=tuple(v*25.4/72 for v in t.on_point(x.value,y.value))
            if prev and api.FPDFPathSegment_GetType(seg)==api.FPDF_SEGMENT_LINETO:
                length=math.dist(prev,cur)
                if abs(length-expected)<=.20 and any(max(math.dist(prev,u),math.dist(cur,v))<=.35 for u,v in ((a,b),(b,a))):
                    return round(length,4)
            prev=cur
    raise ValueError('scale witness not resolved in PDF')
