#!/usr/bin/env python3
# -*- coding: utf-8 -*-
r"""OxenfreeJP.dll をビルドして 配布用\BepInEx\plugins\OxenfreeJP に出力します。
Windows 標準の .NET Framework 付属 csc.exe（C# 5）を使うので、Visual Studio や .NET SDK は不要です。
Amazon 版（Unity 5.3 / .NET 3.5）の DLL を参照してビルドし、同じ DLL を Epic 版（Unity 2020）でも使います。
ゲーム本体のクラス（Assembly-CSharp）は名前で探すので参照しません。
  py -3 build_plugin.py ["Amazon 版のゲームフォルダ"]   （既定: D:\Amazon Games\Library\Oxenfree）
"""
import os, subprocess, sys, tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
GAME = sys.argv[1] if len(sys.argv) > 1 else r"D:\Amazon Games\Library\Oxenfree"
MANAGED = os.path.join(GAME, "Oxenfree_Data", "Managed")
CORE = os.path.join(ROOT, "配布用", "BepInEx", "core")
OUT = os.path.join(ROOT, "配布用", "BepInEx", "plugins", "OxenfreeJP", "OxenfreeJP.dll")
CSC = r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

refs = [os.path.join(MANAGED, n + ".dll") for n in "mscorlib System System.Core UnityEngine UnityEngine.UI".split()]
refs += [os.path.join(CORE, "BepInEx.dll"), os.path.join(CORE, "0Harmony.dll")]
os.makedirs(os.path.dirname(OUT), exist_ok=True)
args = ["-nologo", "-nostdlib", "-target:library", "-optimize", "-utf8output", "-nowarn:1701,1702",
        '-out:"%s"' % OUT] + ['-r:"%s"' % r for r in refs] + ['"%s"' % os.path.join(HERE, "OxenfreeJP.cs")]
rsp = os.path.join(tempfile.gettempdir(), "oxenfreejp_build.rsp")
with open(rsp, "w", encoding="utf-8-sig") as f:
    f.write("\n".join(args))
r = subprocess.run([CSC, "-noconfig", "@" + rsp], capture_output=True)
print(r.stdout.decode("utf-8", "replace"))
print("ビルド成功: " + OUT if r.returncode == 0 else "ビルド失敗")
sys.exit(r.returncode)
