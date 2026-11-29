"""Second pass after new_issues.py: turn textual cross-references into real issue links."""
import json, re, subprocess, sys
REPL = [
    (re.compile(r'(?<![\w/])mem-rs#(\d+)'), r'linksplatform/mem-rs#\1'),
    (re.compile(r'see the Size-units issue'), 'see #98'),
    (re.compile(r'see the benchmarks issue'), 'see #112'),
    (re.compile(r'the uniform on-disk format decision'), 'the uniform on-disk format decision (#101)'),
    (re.compile(r'C# twin of this bug is in the "failed resize leaves memory unmapped" issue'), 'C# twin of this bug is #97'),
    (re.compile(r'once the CS1589 issue is fixed'), 'once #120 is fixed'),
    (re.compile(r'Related: VirtualResizableDirectMemory \(#11\)'), 'Related: VirtualResizableDirectMemory (#11), mapping failure recovery (#97)'),
]
for n in range(int(sys.argv[1]), int(sys.argv[2]) + 1):
    body = subprocess.check_output(["gh", "issue", "view", str(n), "--repo", "linksplatform/Memory", "--json", "body", "-q", ".body"], text=True)
    new = body
    for rx, rep in REPL:
        new = rx.sub(rep, new)
    if new != body:
        subprocess.check_call(["gh", "issue", "edit", str(n), "--repo", "linksplatform/Memory", "--body", new], stdout=subprocess.DEVNULL)
        print("updated", n)
