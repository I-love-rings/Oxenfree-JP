#!/usr/bin/env python3
# -*- coding: utf-8 -*-
r"""dist\ の中身から配布用 zip（Oxenfree_JP_Patch_v<版>.zip）を作ります。
  py -3 tools\make_release.py 1.0.0
README.txt の {VERSION} は版の番号に置き換えます。
"""
import os, sys, zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DIST = os.path.join(ROOT, "dist")
ver = sys.argv[1] if len(sys.argv) > 1 else "1.0.0"
out = os.path.join(ROOT, "Oxenfree_JP_Patch_v%s.zip" % ver)
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
    for base, _, files in os.walk(DIST):
        for fn in sorted(files):
            p = os.path.join(base, fn)
            arc = os.path.relpath(p, DIST).replace(os.sep, "/")
            if fn == "README.txt" and base == DIST:
                text = open(p, encoding="utf-8").read().replace("{VERSION}", ver)
                z.writestr(arc, ("﻿" + text).replace("\r\n", "\n").replace("\n", "\r\n").encode("utf-8"))
            else:
                z.write(p, arc)
print("作りました: %s（%.1f MB）" % (out, os.path.getsize(out) / 1048576))
