#!/usr/bin/env python3
"""Summarise one method from the ISIL dump: named calls in order, string literals, fields touched.
Usage: isil-summary.py <Type> <MethodName> [assembly=Assembly-CSharp] [--raw]"""
import re, sys, os
root = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "out", "isil", "IsilDump")
typ, meth = sys.argv[1], sys.argv[2]
asm = next((a for a in sys.argv[3:] if not a.startswith("--")), "Assembly-CSharp")
lines = open(os.path.join(root, asm, typ + ".txt"), errors="replace").read().split("\n")
starts = [i for i, l in enumerate(lines) if l.startswith("Method: ")]
for n, i in enumerate(starts):
    name = lines[i].split("(")[0].split()[-1]
    if name != meth: continue
    end = starts[n + 1] if n + 1 < len(starts) else len(lines)
    body = lines[i:end]
    isil = body[next((k for k, l in enumerate(body) if l.startswith("ISIL:")), 0):]
    print(lines[i], f"[{len(isil)} isil lines]")
    if "--raw" in sys.argv:
        print("\n".join(l[:230] for l in isil)); continue
    calls, seen = [], set()
    for l in isil:
        m = re.search(r"\b(?:Call|CallVoid)\s+([A-Za-z_][\w.<>`]*\.[\w.<>`]+)", l)
        if m and "ThrowHelper" not in m.group(1) and m.group(1) not in seen:
            seen.add(m.group(1)); calls.append(m.group(1))
    print(" calls:", ", ".join(calls))
    strs = sorted(set(re.findall(r'"([^"]{2,80})"', "\n".join(isil))) - {"il2cpp_vm_object_box"})
    print(" strings:", strs)
    fields = sorted(set(re.findall(r"\b(?:this|v\d+)\.([A-Za-z_]\w*)", "\n".join(isil))))
    print(" fields:", ", ".join(fields))
