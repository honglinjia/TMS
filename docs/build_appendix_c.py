# -*- coding: utf-8 -*-
"""将 PRD-P2需求增补.md 转为可插入腾讯在线文档附录 C 的 HTML，并封装插入参数。"""
import base64, html, json, re, io, os

SRC = os.path.join(os.path.dirname(__file__), 'PRD-P2需求增补.md')
with io.open(SRC, 'r', encoding='utf-8') as f:
    lines = f.read().splitlines()

def inline(s):
    s = html.escape(s, quote=False)
    s = re.sub(r'\*\*(.+?)\*\*', r'<b>\1</b>', s)
    s = re.sub(r'`(.+?)`', r'<code>\1</code>', s)
    return s

out = []
out.append('<h1>附录 C　P2 二期需求增补（V2.0 草案 · 待评审）</h1>')
out.append('<p>本附录由《PRD-P2需求增补》V2.0 草案并入，作为二期开发依据；评审通过后正式升级 PRD 至 V2.0。一期 V1.5 定稿正文与口径保持不变。</p>')
out.append('<p><b>依据：</ PRD V1.5 §四/§八、《P2模块排期方案》V1.0、《业务口径定稿》；约束：遵循「超范围先改 PRD 并评审」。</p>')

i = 0
n = len(lines)
in_code = False
code_buf = []
list_buf = []

def flush_list():
    if list_buf:
        out.append('<ul>' + ''.join('<li>' + inline(x) + '</li>' for x in list_buf) + '</ul>')
        list_buf.clear()

while i < n:
    line = lines[i]
    if line.startswith('```'):
        flush_list()
        if in_code:
            out.append('<pre><code>' + html.escape('\n'.join(code_buf), quote=False) + '</code></pre>')
            code_buf = []
            in_code = False
        else:
            in_code = True
        i += 1
        continue
    if in_code:
        code_buf.append(line)
        i += 1
        continue
    st = line.strip()
    if not st:
        flush_list()
        i += 1
        continue
    if st == '---':
        flush_list(); out.append('<hr/>'); i += 1; continue
    if st.startswith('# '):  # 原文一级标题 → 作为小节 h2
        flush_list(); out.append('<h2>' + inline(st[2:]) + '</h2>'); i += 1; continue
    if st.startswith('## '):
        flush_list(); out.append('<h2>' + inline(st[3:]) + '</h2>'); i += 1; continue
    if st.startswith('### '):
        flush_list(); out.append('<h3>' + inline(st[4:]) + '</h3>'); i += 1; continue
    if st.startswith('#### '):
        flush_list(); out.append('<h4>' + inline(st[5:]) + '</h4>'); i += 1; continue
    if st.startswith('> '):
        flush_list(); out.append('<blockquote>' + inline(st[2:]) + '</blockquote>'); i += 1; continue
    if st.startswith('|') and i + 1 < n and re.match(r'^\|[\s:\-\|]+\|?$', lines[i+1].strip()):
        flush_list()
        header = [c.strip() for c in st.strip('|').split('|')]
        i += 2
        rows = []
        while i < n and lines[i].strip().startswith('|'):
            rows.append([c.strip() for c in lines[i].strip().strip('|').split('|')])
            i += 1
        th = ''.join('<th>' + inline(c) + '</th>' for c in header)
        trs = ''.join('<tr>' + ''.join('<td>' + inline(c) + '</td>' for c in r) + '</tr>' for r in rows)
        out.append('<table><tr>' + th + '</tr>' + trs + '</table>')
        continue
    m = re.match(r'^(\d+)\.\s+(.*)$', st)
    if m:
        flush_list(); out.append('<p>' + inline(st) + '</p>'); i += 1; continue
    if st.startswith('- '):
        list_buf.append(st[2:]); i += 1; continue
    flush_list(); out.append('<p>' + inline(st) + '</p>'); i += 1

flush_list()
body_html = '\n'.join(out)

# 修正正文首段一处占位笔误
body_html = body_html.replace('<b>依据：</ PRD V1.5', '<b>依据：</b> PRD V1.5')

b64 = base64.b64encode(body_html.encode('utf-8')).decode('ascii')
args = {"file_id": "BAwSxNamrNos", "idx": 17626, "base64_html_text": b64}
args_path = os.path.join(os.path.dirname(__file__), 'appendix_c_args.json')
with io.open(args_path, 'w', encoding='utf-8') as f:
    json.dump(args, f, ensure_ascii=False)
print('html_bytes=', len(body_html.encode('utf-8')), 'b64_len=', len(b64))
print('args_json=', args_path)
