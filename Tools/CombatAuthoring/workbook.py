"""仅修改暂存副本中的技能行。保留其他 ZIP 条目、工作表命名空间与未指定列。"""
from xml.dom import minidom
from zipfile import ZipFile
from pathlib import Path

SHEET = "xl/worksheets/sheet1.xml"


class Sheet:
    def __init__(self, path):
        self.path = Path(path)
        with ZipFile(path) as book:
            self.doc = minidom.parseString(book.read(SHEET))
            self.strings = []
            if "xl/sharedStrings.xml" in book.namelist():
                shared = minidom.parseString(book.read("xl/sharedStrings.xml"))
                self.strings = [self.text(si, "t") for si in shared.getElementsByTagName("si")]
        self.data = self.doc.getElementsByTagName("sheetData")[0]
        self.rows = {}
        for row in self.data.getElementsByTagName("row"):
            row_id = int(row.getAttribute("r"))
            cells = {}
            for cell in row.getElementsByTagName("c"):
                kind = cell.getAttribute("t")
                value = self.text(cell, "t" if kind == "inlineStr" else "v")
                column = cell.getAttribute("r").rstrip("0123456789")
                cells[column] = self.strings[int(value)] if kind == "s" else value
            self.rows[row_id] = cells

    @staticmethod
    def text(node, tag):
        return "".join(c.data for e in node.getElementsByTagName(tag) for c in e.childNodes
                       if c.nodeType == c.TEXT_NODE)

    def patch(self, row_id, fields):
        rows = self.data.getElementsByTagName("row")
        row = next((r for r in rows if int(r.getAttribute("r")) == row_id), None)
        if row is None:
            row = self.doc.createElement("row")
            row.setAttribute("r", str(row_id))
            self.data.appendChild(row)
            for dim in self.doc.getElementsByTagName("dimension"):
                dim.setAttribute("ref", f"A1:H{row_id}")
        for column, value in fields.items():
            addr = f"{column}{row_id}"
            cells = row.getElementsByTagName("c")
            cell = next((c for c in cells if c.getAttribute("r") == addr), None)
            if cell is None:
                cell = self.doc.createElement("c")
                cell.setAttribute("r", addr)
                after = next((c for c in cells if c.getAttribute("r")[0] > column), None)
                row.insertBefore(cell, after)
            if cell.getElementsByTagName("f"):
                raise ValueError(f"{addr} 含公式，不能用数值覆盖")
            for child in list(cell.childNodes):
                cell.removeChild(child)
            if isinstance(value, int):
                cell.setAttribute("t", "n")
                node = cell.appendChild(self.doc.createElement("v"))
            else:
                cell.setAttribute("t", "inlineStr")
                node = cell.appendChild(self.doc.createElement("is")).appendChild(self.doc.createElement("t"))
            node.appendChild(self.doc.createTextNode(str(value)))
        scratch = self.path.with_suffix(".writing")
        with ZipFile(self.path) as source, ZipFile(scratch, "w") as target:
            for entry in source.infolist():
                data = self.doc.toxml(encoding="utf-8") if entry.filename == SHEET else source.read(entry)
                target.writestr(entry, data)
        scratch.replace(self.path)
