"""Check repo Markdown: relative links, #anchors and Mermaid diagrams (update-docs skill).

Usage: python .claude/skills/update-docs/check_docs.py [--no-mermaid]
Prints one line per problem and exits 1 on any; prints OK otherwise.
"""
import json
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path
from urllib.parse import unquote

ROOT = Path(__file__).resolve().parents[3]
SKIP_DIRS = {".git", "node_modules", "bin", "obj", ".vs", ".local", "wwwroot", "results", "TestResults"}
FENCE = re.compile(r"^(```|~~~).*?^\1\s*$", re.S | re.M)
LINK = re.compile(r"(?<!!)\[[^\]]*\]\(([^)\s]+)(?:\s+\"[^\"]*\")?\)|!\[[^\]]*\]\(([^)\s]+)\)")
MERMAID = re.compile(r"^```mermaid\n(.*?)^```", re.S | re.M)
EDGE = [r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"]


def markdown_files():
    for dirpath, dirnames, filenames in os.walk(ROOT):
        dirnames[:] = [d for d in dirnames if d not in SKIP_DIRS]
        for name in filenames:
            if name.endswith(".md"):
                yield Path(dirpath) / name


def anchors(text):
    """GitHub-style heading anchors, with -1, -2 for repeats, plus explicit <a id/name> anchors."""
    seen, result = {}, set()
    for line in FENCE.sub("", text).splitlines():
        m = re.match(r"^#{1,6}\s+(.*?)\s*#*\s*$", line)
        if not m:
            continue
        title = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", m.group(1))  # [text](url) -> text
        slug = re.sub(r"[^\w\- ]", "", title.replace("`", "").lower(), flags=re.U).replace(" ", "-")
        n = seen.get(slug, 0)
        seen[slug] = n + 1
        result.add(slug if n == 0 else f"{slug}-{n}")
    result.update(re.findall(r"<a\s+(?:id|name)=\"([^\"]+)\"", text))
    return result


def check_links(files):
    problems, cache = [], {}
    for f in files:
        text = f.read_text(encoding="utf-8")
        for m in LINK.finditer(FENCE.sub("", text)):
            target = m.group(1) or m.group(2)
            if re.match(r"^[a-z][a-z0-9+.-]*:", target, re.I):  # http:, mailto:, etc.
                continue
            path_part, _, anchor = target.partition("#")
            dest = f if not path_part else (f.parent / unquote(path_part)).resolve()
            rel = f.relative_to(ROOT)
            if not dest.exists():
                problems.append(f"{rel}: broken link {target}")
                continue
            if anchor and dest.suffix == ".md":
                if dest not in cache:
                    cache[dest] = anchors(dest.read_text(encoding="utf-8"))
                if unquote(anchor).lower() not in cache[dest]:
                    problems.append(f"{rel}: missing anchor {target}")
    return problems


def check_mermaid(files):
    blocks = [[str(f.relative_to(ROOT)), m.group(1)]
              for f in files for m in MERMAID.finditer(f.read_text(encoding="utf-8"))]
    if not blocks:
        return []
    edge = next((p for p in EDGE if Path(p).exists()), None)
    if not edge:
        return ["mermaid: Microsoft Edge not found, diagrams not checked"]
    page = """<!DOCTYPE html><html><head><meta charset="utf-8"></head><body><pre id="out">pending</pre>
<script type="module">
import m from "https://cdn.jsdelivr.net/npm/mermaid@11/dist/mermaid.esm.min.mjs";
m.initialize({startOnLoad:false});
const B=%s, r=[];
for (const [i,[f,src]] of B.entries()) {
  try { await m.render("d"+i, src); r.push("OK"); }
  catch (e) { r.push("ERR " + f + ": diagram " + (i+1) + ": " + String(e.message||e).split("\\n").slice(0,3).join(" | ")); }
}
document.getElementById("out").textContent = "RESULT\\n" + r.join("\\n");
</script></body></html>""" % json.dumps(blocks)
    with tempfile.TemporaryDirectory() as tmp:
        html = Path(tmp) / "mermaid-check.html"
        html.write_text(page, encoding="utf-8")
        dom = subprocess.run([edge, "--headless=new", "--disable-gpu", "--virtual-time-budget=30000",
                              f"--user-data-dir={tmp}\\profile", "--dump-dom", html.as_uri()],
                             capture_output=True, text=True, encoding="utf-8", timeout=180).stdout
    m = re.search(r"RESULT\n(.*?)</pre>", dom, re.S)
    if not m:
        return ["mermaid: no result from Edge (offline? the check loads Mermaid from cdn.jsdelivr.net)"]
    lines = m.group(1).strip().splitlines()
    problems = [line[4:] for line in lines if line.startswith("ERR ")]
    print(f"mermaid: {len(lines) - len(problems)}/{len(blocks)} diagrams render")
    return problems


def main():
    files = sorted(markdown_files())
    problems = check_links(files)
    if "--no-mermaid" not in sys.argv:
        problems += check_mermaid(files)
    for f in files:
        if f.name == "README.md" and f.parent == ROOT or f.parent == ROOT / "docs":
            for block in FENCE.finditer(f.read_text(encoding="utf-8")):
                if not block.group(0).startswith("```mermaid") and re.search(r"[─►┐┘]", block.group(0)):
                    problems.append(f"{f.relative_to(ROOT)}: ASCII-art diagram, use Mermaid: "
                                    + block.group(0).splitlines()[1][:60].strip())
    for p in problems:
        print(p)
    print("OK" if not problems else f"{len(problems)} problem(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
