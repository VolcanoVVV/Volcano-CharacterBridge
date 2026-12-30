"""Render SDK/Guide.md in place. Uses the same markdown-it-py version as build_book.py."""
import argparse
from html import escape
from pathlib import Path

from markdown_it import MarkdownIt

SDK = Path(__file__).resolve().parents[2] / 'SDK'
SHELL = """<!doctype html>
<html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>CharacterBridge · 双骨架角色指南</title>
<style>
*{box-sizing:border-box}body{margin:auto;max-width:1180px;display:grid;grid-template-columns:250px minmax(0,1fr);gap:3em;padding:2.5em 1.5em 5em;background:#f5f7f8;color:#193344;font:16px/1.8 system-ui,"Microsoft YaHei",sans-serif}
nav{position:sticky;top:2em;align-self:start;max-height:92vh;overflow:auto;padding:1.2em;border-top:4px solid #57d5bc;background:#132e3c;color:white;border-radius:.5em}
nav a{display:block;padding:.55em 0;color:#dafff7;text-decoration:none;font-size:.89em}
nav small{color:#9edbcc;letter-spacing:.11em}nav a:hover,a:focus-visible{text-decoration:underline}
a{color:#07635e}main{min-width:0;overflow-wrap:anywhere}h1,h2,h3{line-height:1.4}h1{margin:0 0 .6em}h2{padding-top:1.4em;border-top:1px solid #c7d7da;margin-top:2em}h3{color:#295364}
pre,code{background:#e4eef0;font:14px/1.6 Consolas,monospace}pre{padding:1.2em;overflow-x:auto;border-radius:.4em}
table{font-size: .92em;border-collapse:collapse;display:block;overflow-x:auto}
th{background:#d7e8e8}th,td{border:1px solid #bccfd4;padding:.6em;text-align:left;vertical-align:top}
@media(max-width:820px){body{display:block;padding:1em}nav{position:static;max-height:none;margin-bottom:2em}h1{font-size:1.65em}}
@media print{nav{display:none}body{display:block;padding:0;background:white;font-size:10pt}pre{white-space:pre-wrap}h2,h3{break-after:avoid}}
</style></head><body>
<nav aria-label="指南目录"><small>CHARACTERBRIDGE · 5.0</small>
<a href="开始制作.html">打开制作起步页 ↗</a>
{{NAV}}
<a href="#start">返回页首 ↑</a></nav>
<main id="start">{{BODY}}</main></body></html>
"""


def render():
    md = MarkdownIt('commonmark', {'html': False}).enable('table')
    tokens = md.parse((SDK / 'Guide.md').read_text(encoding='utf-8-sig'))
    links = []
    for i, token in enumerate(tokens):
        if token.type == 'heading_open' and token.tag == 'h2':
            anchor = f's{len(links) + 1}'
            token.attrSet('id', anchor)
            links.append(f'<a href="#{anchor}">{escape(tokens[i + 1].content)}</a>')
    if len(links) != 8:
        raise ValueError('Review the eight existing chapter anchors before renumbering')
    return SHELL.replace('{{NAV}}', '\n'.join(links)).replace('{{BODY}}', md.renderer.render(tokens, md.options, {}))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    output = SDK / 'Guide.html'
    data = render().encode('utf-8')
    if parser.parse_args().check:
        if output.read_bytes() != data:
            raise SystemExit('SDK/Guide.html stale. Run docs/tools/build_sdk_guide.py before refreshing SDK hashes.')
    else:
        output.write_bytes(data)
    print('SDK GUIDE PASS 8 chapters')
