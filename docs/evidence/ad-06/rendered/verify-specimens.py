"""Inspect the synthetic AD-06 PDFs with PyMuPDF. Print one record per file."""

from hashlib import sha256
from pathlib import Path
import re
import sys

import fitz


def verify(pdf: Path, width: float, height: float) -> None:
    long_header = pdf.name.startswith("long-header")
    receipt = long_header or pdf.name.startswith("receipt")
    document_number = "PN-00324" if receipt else "BH-00042"
    content = []
    with fitz.open(pdf) as document:
        for page in document:
            text = page.get_text()
            assert "BẢN XEM TRƯỚC CỤC BỘ" in text, (pdf, page.number)
            assert "Sản phẩm" in text, (pdf, page.number)
            footer = f"Trang {page.number + 1} / {len(document)}"
            assert (footer if long_header else f"{footer} · {document_number}") in text
            assert abs(page.rect.width - width) < 0.01
            assert abs(page.rect.height - height) < 0.01
            assert all("Noto Sans" in font[3] and font[1] == "ttf" for font in page.get_fonts())
            # Allow lettering overhang to 0.5pt around the 12mm body margins.
            margin = 12 * 72 / 25.4 - 0.5
            for left, top, right, bottom, *_ in page.get_text("blocks"):
                assert left >= margin and right <= page.rect.width - margin, (pdf, page.number, left, right)
                assert 0 < top < bottom < page.rect.height, (pdf, page.number, top, bottom)
            content.append(text)

        txt = "\n".join(content)
        if long_header:
            joined = "".join(txt.split())
            assert "Phiếunhập" + "M" * 65 in joined
            assert "PN-" + "9" * 73 in joined
            assert "Kho-" + "W" * 100 in joined
            assert "Đốitác-" + "V" * 100 in joined
            assert "Sảnphẩm" + "X" * 110 in joined
        elif receipt:
            assert len(document) > 1, (pdf, len(document))
            assert all("Đơn giá" in page for page in content)
            assert "Thành tiền" not in txt and "Tổng tiền" not in txt
            rows = re.findall(r"(\d+)\. ID SP (\d+)\n[^\n]+\n19,7501\n([\d.,]+)\n", txt)
            expected = [
                (str(number), str(17000 + number),
                 "999.999.999.999.999,9999" if number == 1 else f"{120 + number},0001")
                for number in range(1, 46)
            ]
            assert rows == expected, (pdf, rows)
            assert re.findall(r"\d+\. ID SP (\d+)", txt) == [row[1] for row in expected]
            assert "Phiếunhậphàng" in "".join(txt.split())
        else:
            assert "Cửa hàng Nguyễn Huệ" in txt
            assert "Nướcmắmnhĩđặcbiệt-CơsởĐặngThịHồngNhung(chinhánhNguyễnTrãi)" in "".join(txt.split())
            assert txt.count("1.234.567.890.123,4567") == 85
            assert txt.count("9.812.345.678.901,2345") == 85
            assert txt.count("14.678,0001") == 84
            assert re.search(r"2\. ID SP 17002\n.*?Hàng tặng\n.*?Thành tiền\n0\n", txt, re.DOTALL)
            assert "Tổng tiền theo máy chủ: 1.232.952,0084" in txt
            ids = re.findall(r"\d+\. ID SP (\d+)", txt)
            assert ids == [str(product) for product in range(17001, 17086)], (pdf, ids)

        print(f"PASS {pdf.name}  {len(document)} pages  {width:.3f}x{height:.3f} pt  "
              f"sha256={sha256(pdf.read_bytes()).hexdigest()}")


def main(directory: Path) -> None:
    print(f"PyMuPDF {fitz.__version__}")
    for filename, width, height in (
        ("sales-A4-portrait.pdf", 595.276, 841.890),
        ("sales-A4-landscape.pdf", 841.890, 595.276),
        ("sales-A5-portrait.pdf", 419.528, 595.276),
        ("sales-A5-landscape.pdf", 595.276, 419.528),
        ("receipt-A5-portrait.pdf", 419.528, 595.276),
        ("long-header-A5-portrait.pdf", 419.528, 595.276),
    ):
        verify(directory / filename, width, height)


if __name__ == "__main__":
    main(Path(sys.argv[1]))
