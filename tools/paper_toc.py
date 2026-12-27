#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""把论文 <<TOC>> 块里的页码量出来并写回 Markdown。

做法:先用 mdpaper 生成 PDF,用 pypdf 按页抽文本,跳过目录页,
逐页查找每个章级标题(去空白后做子串匹配),把页码写回 <<TOC>> 块,再重建直到稳定。

用法:
    python paper_toc.py D:\\k\\docs\\FlightPerf_cn.md
"""

import os
import re
import subprocess
import sys

from pypdf import PdfReader

HERE = os.path.dirname(os.path.abspath(__file__))
MD2 = os.path.join(os.path.dirname(HERE), 'MdPaper', 'mdpaper.py')
PY = sys.executable


def norm(s):
    s = s.replace('\u00a0', ' ').replace('\ufeff', '')
    s = re.sub(r'\s+', '', s)
    return s.replace('\u2014', '-').replace('\u2013', '-').replace('\u2212', '-')


def read_block(md):
    return re.search(r'<<TOC>>\r?\n(.*?)<<END>>', md, re.S)


def headings(md):
    """目录只列章级标题(##),不列子节。"""
    out = []
    for line in md.split('\n'):
        mm = re.match(r'^(##)\s+(.*)$', line.strip())
        if mm:
            out.append((len(mm.group(1)), mm.group(2).strip()))
    return out


def parse_entries(block):
    entries = []
    for line in block.strip('\n').split('\n'):
        if '|' in line:
            t, p = line.rsplit('|', 1)
            entries.append((t.strip(), p.strip()))
    return entries


def render(md_path):
    subprocess.run([PY, MD2, md_path, '--pdf'], check=True,
                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


def measure(pdf_path, entries):
    r = PdfReader(pdf_path)
    texts = [norm(p.extract_text() or '') for p in r.pages]
    # 目录页上会出现绝大多数条目标题;凡命中过半的页都算目录页
    hit = max(3, len(entries) // 2)
    start = 0
    for i, t in enumerate(texts):
        c = sum(1 for title, _ in entries if norm(title) in t)
        if c >= hit:
            start = i + 1
    pages = []
    cur = start
    for title, _ in entries:
        key = norm(title)
        found = None
        for i in range(cur, len(texts)):
            if key in texts[i]:
                found = i
                break
        if found is None:
            pages.append(None)
        else:
            cur = found
            pages.append(found + 1)
    return pages


def main(md_path):
    with open(md_path, 'r', encoding='utf-8') as f:
        md = f.read()
    if not read_block(md):
        print('no <<TOC>> block in', md_path)
        return 2

    h = headings(md)
    entries = [(t, '') for _, t in h]
    pdf_path = os.path.splitext(md_path)[0] + '.pdf'
    final = None

    for it in range(5):
        m = read_block(md)
        body = '\n'.join('%s|%s' % (t, p) for t, p in entries)
        md = md[:m.start(1)] + body + '\n' + md[m.end(1):]
        with open(md_path, 'w', encoding='utf-8', newline='\n') as f:
            f.write(md)
        render(md_path)
        pages = measure(pdf_path, entries)
        new = []
        last = 1
        for (t, _), pg in zip(entries, pages):
            p = pg if pg is not None else last
            new.append((t, str(p)))
            last = p
        if new == entries:
            final = entries
            break
        entries = new

    if final is None:
        final = entries
    print('toc done: %d entries -> %s' % (len(final), pdf_path))
    for t, p in final:
        print('  %-40s %s' % (t, p))
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1]))
