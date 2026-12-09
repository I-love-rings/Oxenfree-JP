#!/usr/bin/env python3
# -*- coding: utf-8 -*-
r"""Zen Maru Gothic を Unity の動的フォント（Font）として収めた AssetBundle を、Amazon 版用と Epic 版用に作ります。

  Amazon 版: Unity 5.3.6p8（SerializedFile 形式 15） → zenmarugothic_u5.bundle
  Epic 版  : Unity 2020.3.39f1（SerializedFile 形式 22） → zenmarugothic_u2020.bundle

ゲームのファイルは「入れ物の形」としてだけ使います（Epic 版の会話バンドル 1 つを読み込み、中身を全部捨てて
AssetBundle 情報・Font・マテリアル・空テクスチャの 4 つを新しく作る）。型情報（TypeTree）は UnityPy に
同梱の各 Unity 版のクラス定義から作るので、ゲームのデータは出力に残りません。
マテリアルのシェーダーは Unity 組み込みの GUI/Text Shader（library/unity default resources の 10101）を参照します。

  work\venv\Scripts\python -I src\build_font_bundle.py
必要: UnityPy, fonttools（work\venv に入れてある）
"""
import copy, hashlib, os, sys
import UnityPy
from UnityPy.enums import ClassIDType
from UnityPy.files.ObjectReader import ObjectReader
from UnityPy.files.SerializedFile import SerializedType, FileIdentifier
from UnityPy.helpers.Tpk import get_typetree_node
from UnityPy.helpers.UnityVersion import UnityVersion
from fontTools.ttLib import TTFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
EPIC = r"D:\Epic Games\Oxenfree"
TEMPLATE = os.path.join(EPIC, "OXENFREE_Data", "StreamingAssets", "AssetBundles", "adler_items")
TTF = os.path.join(ROOT, "fonts", "ZenMaruGothic-Medium.ttf")
OUTDIR = os.path.join(ROOT, "配布用", "BepInEx", "plugins", "OxenfreeJP")
FONT_NAME = "ZenMaruGothic-Medium"
FAMILY = "Zen Maru Gothic"
BUNDLE_NAME = "zenmarugothicjp"

TARGETS = [
    # (出力名, Unity 版, SerializedFile 形式, UnityFS 形式, 太さ)
    # Amazon 版は字幕が灰色の背景に重なって細字では読みにくいので Bold
    ("zenmarugothic_u5.bundle", "5.3.6p8", 15, 6, "Bold"),
    ("zenmarugothic_u2020.bundle", "2020.3.39f1", 22, 8, "Medium"),
]

CID = {"AssetBundle": 142, "Font": 128, "Material": 21, "Texture2D": 28}
PID = {"AssetBundle": 1, "Font": 2, "Material": 3, "Texture2D": 4}


def default_value(node):
    """型情報ノードから既定値（0・空文字・空配列）を作る"""
    t = node.m_Type
    ch = node.m_Children
    if t == "string":
        return ""
    if ch and ch[0].m_Type == "Array":
        return []
    if t in ("bool",):
        return False
    if t in ("float", "double"):
        return 0.0
    if t in ("SInt8", "UInt8", "char", "SInt16", "UInt16", "short", "unsigned short", "int", "unsigned int",
             "SInt32", "UInt32", "SInt64", "UInt64", "long long", "unsigned long long", "FileSize", "Type*"):
        return 0
    if t == "TypelessData":
        return b""
    if t == "pair":
        return (default_value(ch[0]), default_value(ch[1]))
    if t == "map":
        return []
    return {c.m_Name: default_value(c) for c in ch}


def ptr(pid, fid=0):
    return {"m_FileID": fid, "m_PathID": pid}


def make_type(cab, cid, version):
    st = SerializedType.__new__(SerializedType)
    st.class_id = cid
    st.is_stripped_type = False
    st.script_type_index = -1
    st.script_id = None
    st.old_type_hash = b"\x00" * 16
    st.node = get_typetree_node(cid, version)
    # UnityPy のクラス定義には書き出しに要る項目が無いので補う
    for i, n in enumerate(st.node.traverse()):
        n.m_Index = i
        if n.m_TypeFlags is None:
            n.m_TypeFlags = 1 if n.m_Type == "Array" else 0
        if n.m_VariableCount is None:
            n.m_VariableCount = 0
        if n.m_MetaFlag is None:
            n.m_MetaFlag = 0
        if n.m_RefTypeHash is None:
            n.m_RefTypeHash = 0
    st.m_ClassName = st.m_NameSpace = st.m_AssemblyName = None
    st.type_dependencies = ()
    st.type_tree_content_hash = None
    st.type_tree_serialized_size = None
    return st


def build(out_name, unity_ver, sf_ver, fs_ver):
    env = UnityPy.load(TEMPLATE)
    bundle = env.file
    cab_name = [k for k in bundle.files if k.startswith("CAB-") and "." not in k][0]
    cab = bundle.files[cab_name]

    # バンドルと SerializedFile の版を書き換える
    bundle.version = fs_ver
    bundle.version_engine = unity_ver
    bundle.version_player = "5.x.x"
    bundle._uses_block_alignment = fs_ver >= 7
    cab.header.version = sf_ver
    cab.set_version(unity_ver)
    cab.unity_version = unity_ver
    version = UnityVersion.from_str(unity_ver)
    cab._enable_type_tree = True
    cab.big_id_enabled = 0
    cab.script_types = []
    cab.ref_types = [] if sf_ver >= 20 else None
    cab.userInformation = ""
    if sf_ver < 22:
        cab.header.reserved = b"\x00\x00\x00"

    # 外部参照: Unity 組み込みリソース（GUI/Text Shader）
    ext = FileIdentifier.__new__(FileIdentifier)
    ext.temp_empty = ""
    ext.guid = bytes.fromhex("0000000000000000e000000000000000")
    ext.type = 0
    ext.path = "library/unity default resources" if sf_ver < 20 else "Library/unity default resources"
    cab.externals = [ext]

    cab.types = [make_type(cab, CID[n], version) for n in ("AssetBundle", "Font", "Material", "Texture2D")]
    tindex = {t.class_id: i for i, t in enumerate(cab.types)}
    cab.objects = {}

    def new_obj(name, tree):
        cid = CID[name]
        st = cab.types[tindex[cid]]
        o = ObjectReader(cab, cab.reader, PID[name], cid if sf_ver < 16 else tindex[cid], st, cid,
                         ClassIDType(cid), 0, 0, None, 0)
        o.save_typetree(tree, st.node)
        cab.objects[PID[name]] = o
        return o

    nodes = {n: cab.types[tindex[CID[n]]].node for n in CID}

    # --- Font（Unity のインポート時と同じく 16pt 換算の寸法） ---
    tt = TTFont(TTF)
    upm = tt["head"].unitsPerEm
    hh = tt["hhea"]
    size = 16
    ft = default_value(nodes["Font"])
    ft.update({
        "m_Name": FONT_NAME,
        "m_LineSpacing": (hh.ascent - hh.descent + hh.lineGap) * size / upm,
        "m_DefaultMaterial": ptr(PID["Material"]),
        "m_FontSize": float(size),
        "m_Texture": ptr(PID["Texture2D"]),
        "m_AsciiStartOffset": 0,
        "m_Tracking": 1.0,  # 文字送りの倍率（0 だと全部の文字が同じ位置に重なる）
        "m_CharacterSpacing": 1 if sf_ver < 20 else 0,  # ゲームの元のフォントと同じ値
        "m_CharacterPadding": 1,
        "m_ConvertCase": -2,  # 動的フォント
        "m_PixelScale": 0.1,
        "m_FontData": list(open(TTF, "rb").read()),
        "m_Ascent": hh.ascent * size / upm,
        "m_FontNames": [FAMILY],
        "m_FallbackFonts": [],
        "m_FontRenderingMode": 0,
    })
    if "m_Descent" in ft:
        ft["m_Descent"] = hh.descent * size / upm
    if "m_UseLegacyBoundsCalculation" in ft:
        ft["m_UseLegacyBoundsCalculation"] = False
    if "m_ShouldRoundAdvanceValue" in ft:
        ft["m_ShouldRoundAdvanceValue"] = True
    new_obj("Font", ft)

    # --- マテリアル ---
    mt = default_value(nodes["Material"])
    mt["m_Name"] = "Font Material"
    mt["m_Shader"] = ptr(10101, 1)
    mt["m_CustomRenderQueue"] = -1
    props = mt["m_SavedProperties"]
    tex_env = {"m_Texture": ptr(PID["Texture2D"]), "m_Scale": {"x": 1.0, "y": 1.0}, "m_Offset": {"x": 0.0, "y": 0.0}}
    if "m_TexEnvs" in props:
        key = "_MainTex"
        # 5.3 では FastPropertyName（{'name': str}）、2020 では文字列
        tnode = [c for c in nodes["Material"].m_Children if c.m_Name == "m_SavedProperties"][0]
        envs = [c for c in tnode.m_Children if c.m_Name == "m_TexEnvs"][0]
        first = envs.m_Children[0].m_Children[1].m_Children[0]  # pair の first
        k = {"name": key} if first.m_Type == "FastPropertyName" else key
        props["m_TexEnvs"] = [(k, tex_env)]
    new_obj("Material", mt)

    # --- 空テクスチャ（実行時に作り直される） ---
    tx = default_value(nodes["Texture2D"])
    tx.update({"m_Name": "Font Texture", "m_Width": 4, "m_Height": 4, "m_CompleteImageSize": 16,
               "m_TextureFormat": 1, "m_ImageCount": 1, "m_TextureDimension": 2, "m_ColorSpace": 1})
    if "m_MipCount" in tx:
        tx["m_MipCount"] = 1
    if "m_MipMap" in tx:
        tx["m_MipMap"] = False
    tx["m_TextureSettings"].update({"m_FilterMode": 1, "m_Aniso": 1, "m_MipBias": 0.0})
    for k in ("m_WrapMode", "m_WrapU", "m_WrapV", "m_WrapW"):
        if k in tx["m_TextureSettings"]:
            tx["m_TextureSettings"][k] = 1
    tx["image data"] = b"\x00" * 16
    if "m_StreamData" in tx:
        tx["m_StreamData"] = {"offset": 0, "size": 0, "path": ""}
    if "m_IsReadable" in tx:
        tx["m_IsReadable"] = False
    new_obj("Texture2D", tx)

    # --- AssetBundle 情報 ---
    at = default_value(nodes["AssetBundle"])
    at["m_Name"] = at["m_AssetBundleName"] = BUNDLE_NAME
    at["m_PreloadTable"] = [ptr(PID["Font"]), ptr(PID["Material"]), ptr(PID["Texture2D"])]
    at["m_Container"] = [("assets/fonts/zenmarugothic.ttf",
                          {"preloadIndex": 0, "preloadSize": 3, "asset": ptr(PID["Font"])})]
    at["m_MainAsset"] = {"preloadIndex": 0, "preloadSize": 0, "asset": ptr(0)}
    at["m_RuntimeCompatibility"] = 1
    at["m_Dependencies"] = []
    at["m_IsStreamedSceneAssetBundle"] = False
    new_obj("AssetBundle", at)

    # CAB 名を変え、テンプレートの .resource などを外す
    cab_new = "CAB-" + hashlib.md5(("OxenfreeJP/ZenMaruGothic/" + unity_ver).encode()).hexdigest()
    for k in list(bundle.files.keys()):
        del bundle.files[k]
    cab.name = cab_new
    cab.flags = 4
    bundle.files[cab_new] = cab
    cab.mark_changed()
    bundle.mark_changed()

    os.makedirs(OUTDIR, exist_ok=True)
    out = os.path.join(OUTDIR, out_name)
    data = bundle.save(packer="none")  # 配布 zip で圧縮されるので無圧縮でよい
    open(out, "wb").write(data)

    # 確認：読み直して中身を表示
    chk = UnityPy.load(out)
    print("==", out_name, chk.file.version_engine, os.path.getsize(out), "bytes")
    for o in chk.objects:
        t = o.read_typetree()
        print("  ", o.type.name, o.path_id, t.get("m_Name"), len(t.get("m_FontData", [])) or "")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    for name, ver, sf_ver, fs_ver, weight in TARGETS:
        TTF = os.path.join(ROOT, "fonts", "ZenMaruGothic-%s.ttf" % weight)
        FONT_NAME = "ZenMaruGothic-" + weight
        build(name, ver, sf_ver, fs_ver)
