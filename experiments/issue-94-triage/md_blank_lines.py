"""Insert the blank lines markdownlint MD022/MD032 asks for (around headings and lists).

Usage: python3 -I md_blank_lines.py FILE.md [...]
Code fences are left untouched; rendering on GitHub is unchanged.
"""
import re
import sys

LIST = re.compile(r'^(\s*)([*+-]|\d+[.)])\s')


def fix(lines):
    out, fence = [], False
    for line in lines:
        prev = out[-1] if out else ''
        if line.lstrip().startswith('```'):
            fence = not fence
            out.append(line)
            continue
        if fence:
            out.append(line)
            continue
        blank = not line.strip()
        is_list = LIST.match(line) is not None
        prev_list = LIST.match(prev) is not None or (prev.startswith('  ') and prev.strip())
        prev_heading = prev.startswith('#')
        if not blank and out and prev.strip():
            if prev_heading:
                out.append('')
            elif is_list and not prev_list:
                out.append('')
            elif not is_list and prev_list and not line.startswith(' '):
                out.append('')
        if line.startswith('#') and out and out[-1].strip():
            out.append('')
        out.append(line)
    return out


for path in sys.argv[1:]:
    with open(path, encoding='utf-8') as f:
        text = f.read()
    new = '\n'.join(fix(text.split('\n')))
    if new != text:
        with open(path, 'w', encoding='utf-8') as f:
            f.write(new)
        print('fixed', path)
