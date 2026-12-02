"""Builds docs/Fiber_Img_App_Guide.pdf from QUICK_START.md and USER_GUIDE.md.

Run from anywhere:  python docs/tools/build_pdf.py

No third-party packages: a small Markdown converter covers the subset the guides use
(headings, paragraphs, lists, tables, code blocks, images, links, bold/italic/code), and
Microsoft Edge (or Chrome) prints the HTML to PDF.
"""

import html
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

DOCS = Path(__file__).resolve().parent.parent
OUT_PDF = DOCS / "Fiber_Img_App_Guide.pdf"
APP_VERSION = "0.1.24.0"
UPDATED = "2 December 2026"

BROWSERS = [
    r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Google\Chrome\Application\chrome.exe",
    r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
]

DOC_PREFIX = {"QUICK_START.md": "qs", "USER_GUIDE.md": "ug"}


def slugify(text: str) -> str:
    text = re.sub(r"[`*_]", "", text).lower()
    text = re.sub(r"[^\w\- ]", "", text)
    return text.strip().replace(" ", "-")


class Converter:
    def __init__(self, prefix: str):
        self.prefix = prefix

    # ---------------------------------------------------------------- inline
    def rewrite_href(self, href: str):
        if href.startswith("#"):
            return "#" + self.prefix + "-" + href[1:]
        m = re.match(r"^(QUICK_START\.md|USER_GUIDE\.md)(#(.*))?$", href)
        if m:
            p = DOC_PREFIX[m.group(1)]
            return "#" + p + "-" + (m.group(3) or "top")
        if href.startswith("http"):
            return href
        return None  # a link to a repo file that is not in the PDF

    def inline(self, s: str) -> str:
        codes = []

        def stash(m):
            codes.append(m.group(1))
            return f"\x00{len(codes) - 1}\x00"

        s = re.sub(r"`([^`]+)`", stash, s)
        s = html.escape(s, quote=False)
        s = re.sub(
            r"!\[([^\]]*)\]\(([^)]+)\)",
            lambda m: f'<img src="{html.escape(m.group(2))}" alt="{html.escape(m.group(1))}">',
            s,
        )

        def link(m):
            href = self.rewrite_href(html.unescape(m.group(2)))
            return f'<a href="{html.escape(href)}">{m.group(1)}</a>' if href else m.group(1)

        s = re.sub(r"\[([^\]]+)\]\(([^)]+)\)", link, s)
        s = re.sub(r"\*\*(.+?)\*\*", r"<strong>\1</strong>", s)
        s = re.sub(r"(?<![\*\w])\*(?!\s)(.+?)(?<!\s)\*(?![\*\w])", r"<em>\1</em>", s)
        s = re.sub(r"\x00(\d+)\x00", lambda m: f"<code>{html.escape(codes[int(m.group(1))], quote=False)}</code>", s)
        return s

    # ---------------------------------------------------------------- blocks
    def convert(self, md: str) -> str:
        lines = md.replace("\r\n", "\n").split("\n")
        out = []
        i = 0
        first_h1 = True
        while i < len(lines):
            line = lines[i]
            stripped = line.strip()

            if not stripped or stripped.startswith("<!--"):
                i += 1
                continue

            if stripped.startswith("```"):
                lang = stripped[3:].strip()
                i += 1
                code = []
                while i < len(lines) and not lines[i].strip().startswith("```"):
                    code.append(lines[i])
                    i += 1
                i += 1
                out.append(f'<pre class="{html.escape(lang)}"><code>{html.escape(chr(10).join(code))}</code></pre>')
                continue

            m = re.match(r"^(#{1,6})\s+(.*)$", line)
            if m:
                level = len(m.group(1))
                text = m.group(2).strip()
                hid = self.prefix + "-" + slugify(text)
                if level == 1:
                    out.append(f'<span id="{self.prefix}-top"></span>')
                out.append(f'<h{level} id="{hid}">{self.inline(text)}</h{level}>')
                i += 1
                continue

            if re.match(r"^-{3,}$", stripped):
                out.append("<hr>")
                i += 1
                continue

            if stripped.startswith(">"):
                quote = []
                while i < len(lines) and lines[i].strip().startswith(">"):
                    quote.append(lines[i].strip()[1:].strip())
                    i += 1
                out.append(f"<blockquote><p>{self.inline(' '.join(quote))}</p></blockquote>")
                continue

            if stripped.startswith("|") and i + 1 < len(lines) and re.match(r"^\s*\|[\s:\-|]+\|\s*$", lines[i + 1]):
                rows = []
                while i < len(lines) and lines[i].strip().startswith("|"):
                    rows.append(lines[i].strip())
                    i += 1
                out.append(self.table(rows))
                continue

            if re.match(r"^\s*([-*]|\d+\.)\s+", line):
                block = []
                while i < len(lines) and lines[i].strip() and (
                    re.match(r"^\s*([-*]|\d+\.)\s+", lines[i]) or lines[i].startswith(" ")
                ):
                    block.append(lines[i])
                    i += 1
                out.append(self.list_block(block))
                continue

            img = re.match(r"^!\[([^\]]*)\]\(([^)]+)\)$", stripped)
            if img:
                out.append(
                    f'<figure><img src="{html.escape(img.group(2))}" alt="{html.escape(img.group(1))}">'
                    f"<figcaption>{html.escape(img.group(1))}</figcaption></figure>"
                )
                i += 1
                continue

            para = []
            while i < len(lines) and lines[i].strip() and not re.match(
                r"^(#{1,6}\s|```|>|\||-{3,}$|\s*([-*]|\d+\.)\s+)", lines[i]
            ):
                para.append(lines[i].strip())
                i += 1
            if not para:  # safety: never loop forever on an odd line
                para.append(lines[i].strip())
                i += 1
            out.append(f"<p>{self.inline(' '.join(para))}</p>")
        return "\n".join(out)

    def table(self, rows):
        def cells(r):
            r = r.strip()
            if r.startswith("|"):
                r = r[1:]
            if r.endswith("|"):
                r = r[:-1]
            return [c.strip() for c in r.split("|")]

        head = cells(rows[0])
        body = [cells(r) for r in rows[2:]]
        h = "".join(f"<th>{self.inline(c)}</th>" for c in head)
        b = "".join("<tr>" + "".join(f"<td>{self.inline(c)}</td>" for c in row) + "</tr>" for row in body)
        return f"<table><thead><tr>{h}</tr></thead><tbody>{b}</tbody></table>"

    def list_block(self, block):
        items = []
        for ln in block:
            m = re.match(r"^(\s*)([-*]|(\d+)\.)\s+(.*)$", ln)
            if m:
                items.append({
                    "indent": len(m.group(1)),
                    "ordered": m.group(3) is not None,
                    "num": int(m.group(3)) if m.group(3) else None,
                    "text": m.group(4),
                })
            elif items:
                items[-1]["text"] += " " + ln.strip()
        html_out, _ = self.render_list(items, 0, items[0]["indent"])
        return html_out

    def render_list(self, items, pos, indent):
        ordered = items[pos]["ordered"]
        start = items[pos]["num"]
        lis = []
        while pos < len(items) and items[pos]["indent"] >= indent:
            if items[pos]["indent"] > indent:
                nested, pos = self.render_list(items, pos, items[pos]["indent"])
                if lis:
                    lis[-1][1] += nested
                continue
            lis.append([items[pos]["text"], ""])
            pos += 1
        tag = "ol" if ordered else "ul"
        attr = f' start="{start}"' if ordered and start and start != 1 else ""
        body = ""
        for text, nested in lis:
            cls = ""
            if text.startswith("[ ] ") or text.startswith("[x] "):
                box = "\u2610" if text.startswith("[ ] ") else "\u2611"
                text = f'<span class="box">{box}</span> ' + text[4:]
                cls = ' class="check"'
            body += f"<li{cls}>{self.inline(text) if not text.startswith('<span') else self.inline_keep_span(text)}{nested}</li>"
        return f"<{tag}{attr}>{body}</{tag}>", pos

    def inline_keep_span(self, text: str) -> str:
        head, rest = text.split("</span> ", 1)
        return head + "</span> " + self.inline(rest)


CSS = """
@page { size: Letter; margin: 0.8in 0.75in 0.85in 0.75in;
  @bottom-center { content: "Fiber Img App guide  \\2022  page " counter(page); font: 9pt 'Segoe UI', Arial, sans-serif; color: #777; } }
@page :first { @bottom-center { content: none; } }
* { box-sizing: border-box; }
body { font: 10.5pt/1.5 'Segoe UI', Arial, sans-serif; color: #1d2330; margin: 0; }
h1 { font-size: 24pt; margin: 0 0 0.3em; color: #0b3a66; break-before: page; break-after: avoid; }
h2 { font-size: 15.5pt; margin: 1.5em 0 0.4em; color: #0b3a66; border-bottom: 1.5px solid #cfd8e3; padding-bottom: 3px; break-after: avoid; }
h3 { font-size: 12.5pt; margin: 1.2em 0 0.3em; color: #1d4f85; break-after: avoid; }
p { margin: 0.5em 0; orphans: 3; widows: 3; }
a { color: #0b61b5; text-decoration: none; }
code { font: 9.5pt Consolas, 'Courier New', monospace; background: #eef2f7; padding: 1px 4px; border-radius: 3px; }
pre { background: #f3f5f8; border: 1px solid #d9e0ea; border-radius: 6px; padding: 10px 12px; overflow: hidden; break-inside: avoid; }
pre code { background: none; padding: 0; font-size: 8.8pt; white-space: pre-wrap; }
blockquote { margin: 0.8em 0; padding: 8px 14px; background: #fff7e0; border-left: 4px solid #f0b429; border-radius: 4px; break-inside: avoid; }
blockquote p { margin: 0; }
table { border-collapse: collapse; width: 100%; margin: 0.7em 0; font-size: 9.6pt; }
th, td { border: 1px solid #cfd8e3; padding: 5px 8px; text-align: left; vertical-align: top; }
th { background: #e8eff7; }
tr { break-inside: avoid; }
ul, ol { margin: 0.4em 0 0.4em 0; padding-left: 1.5em; }
li { margin: 0.25em 0; }
li.check { list-style: none; margin-left: -1.3em; }
.box { font-size: 12pt; }
hr { display: none; }
figure { margin: 0.9em 0; text-align: center; break-inside: avoid; }
figure img { max-width: 100%; max-height: 3.2in; border: 1px solid #c9d2de; border-radius: 6px; }
figcaption { font-size: 8.8pt; color: #6a7585; margin-top: 4px; }
.cover { height: 8.6in; display: flex; flex-direction: column; justify-content: center; }
.cover .bar { width: 90px; height: 6px; background: #0b61b5; margin-bottom: 22px; }
.cover h1 { break-before: auto; font-size: 34pt; margin: 0; }
.cover .sub { font-size: 15pt; color: #3d4a5c; margin: 10px 0 28px; }
.cover .meta { color: #5b6677; font-size: 10.5pt; }
.cover ul { margin-top: 22px; font-size: 11.5pt; }
"""


def build_html() -> str:
    parts = []
    cover = f"""
<div class="cover">
  <div class="bar"></div>
  <h1>Fiber Img App</h1>
  <div class="sub">Quick Start and User Guide</div>
  <div class="meta">Takes a series of fiber images with the Thorlabs NRT100 stage and the Zeiss Axiocam 820 mono, via Zeiss ZEN.</div>
  <ul>
    <li><a href="#qs-top">Quick Start</a>: take and save a set of images on a lab PC that is already set up</li>
    <li><a href="#ug-top">User Guide</a>: full setup, settings, using the app, and troubleshooting</li>
  </ul>
  <p class="meta">Applies to app version {APP_VERSION} and later &nbsp;&bull;&nbsp; Updated {UPDATED}</p>
</div>"""
    parts.append(cover)
    for name in ("QUICK_START.md", "USER_GUIDE.md"):
        md = (DOCS / name).read_text(encoding="utf-8")
        parts.append(Converter(DOC_PREFIX[name]).convert(md))
    body = "\n".join(parts)
    return f"<!doctype html><html><head><meta charset='utf-8'><title>Fiber Img App guide</title><style>{CSS}</style></head><body>{body}</body></html>"


def find_browser() -> str:
    for path in BROWSERS:
        if os.path.exists(path):
            return path
    sys.exit("Microsoft Edge or Google Chrome is required to print the PDF.")


def main() -> None:
    html_path = DOCS / "_guide_build.html"  # next to images/ so relative image links resolve
    html_path.write_text(build_html(), encoding="utf-8")
    OUT_PDF.unlink(missing_ok=True)
    try:
        profile = tempfile.mkdtemp(prefix="guide-pdf-")
        cmd = [
            find_browser(),
            "--headless=new",
            "--disable-gpu",
            f"--user-data-dir={profile}",
            "--no-pdf-header-footer",
            f"--print-to-pdf={OUT_PDF}",
            html_path.as_uri(),
        ]
        subprocess.run(cmd, check=True, timeout=180, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        # The browser can exit before the PDF is fully written: wait until it exists and stops growing.
        deadline = time.time() + 120
        last = -1
        while time.time() < deadline:
            size = OUT_PDF.stat().st_size if OUT_PDF.exists() else -1
            if size > 0 and size == last:
                break
            last = size
            time.sleep(1.5)
        else:
            sys.exit("The PDF was not produced in time.")
        shutil.rmtree(profile, ignore_errors=True)
    finally:
        html_path.unlink(missing_ok=True)
    print(f"Wrote {OUT_PDF} ({OUT_PDF.stat().st_size / 1024:.0f} KB)")


if __name__ == "__main__":
    main()
