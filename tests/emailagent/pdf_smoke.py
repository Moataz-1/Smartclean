"""Synthetic fixture only: verify PDF text and scan OCR via the configured isolated wrapper."""
import pathlib
import subprocess
import sys
import tempfile
import zlib

def pdf(objects):
    data = b"%PDF-1.4\n"
    offsets = [0]
    for index, obj in enumerate(objects, 1):
        offsets.append(len(data))
        data += str(index).encode() + b" 0 obj\n" + obj + b"\nendobj\n"
    start = len(data)
    data += f"xref\n0 {len(offsets)}\n0000000000 65535 f \n".encode()
    for offset in offsets[1:]:
        data += f"{offset:010d} 00000 n \n".encode()
    return data + f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n".encode()

def stream(data, descriptor=b""):
    return b"<< /Length " + str(len(data)).encode() + b" " + descriptor + b" >>\nstream\n" + data + b"\nendstream"

root = b"<< /Type /Catalog /Pages 2 0 R >>"
pages = b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>"
text = b"BT /F1 30 Tf 50 650 Td (SMARTCLEAN TEST 450 EUR) Tj ET"
textpdf = pdf([root, pages,
    b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
    b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>", stream(text)])
wrapper = pathlib.Path(sys.argv[1]).resolve()
with tempfile.TemporaryDirectory() as tmp:
    folder = pathlib.Path(tmp)
    source = folder / "document.pdf"
    output = folder / "text.txt"
    source.write_bytes(textpdf)
    subprocess.run([str(wrapper), str(source), str(output)], check=True, timeout=70)
    assert "SMARTCLEAN TEST 450 EUR" in output.read_text()
    subprocess.run(["pdftoppm", "-r", "150", "-f", "1", "-l", "1", "-singlefile", str(source), str(folder / "scan")], check=True)
    ppm = (folder / "scan.ppm").read_bytes()
    magic, dims, maxval, pixels = ppm.split(b"\n", 3)
    assert magic == b"P6" and maxval == b"255"
    width, height = map(int, dims.split())
    assert len(pixels) == width * height * 3
    scan = pdf([root, pages,
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources << /XObject << /Im1 4 0 R >> >> /Contents 5 0 R >>",
        stream(zlib.compress(pixels), f"/Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode".encode()),
        stream(b"q 600 0 0 800 0 0 cm /Im1 Do Q")])
    source.write_bytes(scan)
    output.unlink()
    subprocess.run([str(wrapper), str(source), str(output)], check=True, timeout=70)
    assert "450" in output.read_text()
    print("PASS: text layer and raster-only PDF OCR using synthetic fixture.")

    # Reject malformed documents and documents exceeding the configured page limit.
    oversized = pdf([root,
        b"<< /Type /Pages /Kids [" + b" ".join(f"{n} 0 R".encode() for n in range(3, 16)) + b"] /Count 13 >>",
        *[b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] >>" for _ in range(13)]])
    for invalid in (b"%PDF-1.4\nnot a PDF", oversized):
        source.write_bytes(invalid)
        output.unlink(missing_ok=True)
        result = subprocess.run([str(wrapper), str(source), str(output)], check=False, timeout=70)
        assert result.returncode != 0, "Invalid or oversized document accepted"
        assert not output.exists(), "Rejected document left partial output"
    print("PASS: malformed and oversized PDFs rejected by the isolated wrapper.")
