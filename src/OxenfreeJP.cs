// OxenfreeJP.cs — Oxenfree 日本語化パッチ（BepInEx 5 プラグイン。Amazon Games 版・Epic Games 版の両方に対応）
//
// 2 つの版はエンジンもデータも違うので、起動時に見分けて処理を変えます。
//
// Amazon Games 版（Unity 5.3.6。英語のみ）
//   - 会話は DialogPackage の各行（DialogLine）。DialogLine.text の結果を translation_ja.tsv の訳に置き換える。
//   - メニューなど画面の文字は uGUI の Text / TextMesh に入る時点で訳す。
//   - 訳文ファイルの鍵は英語の文そのものではなく、その FNV-1a 64bit ハッシュ（英語原文を配布物に含めないため）。
//
// Epic Games 版（Unity 2020.3。公式の日本語訳が入っているが、オプションの言語一覧に日本語が無い）
//   - 言語一覧の「简体中文」を「日本語」に置き換える（Dialog.supportedLanguages の 6 番目を日本語と入れ替える）。
//   - 訳文はゲームの公式訳をそのまま使う（このプラグインは文章を変えない）。
//
// 両方の版で、日本語を含む Text のフォントを Zen Maru Gothic（AssetBundle に収めた動的フォント）にします。
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace OxenfreeJP
{
    [BepInPlugin(Guid, "Oxenfree JP", Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "jp.ilovering.oxenfreejp";
        public const string Version = "1.0.0";

        internal static ManualLogSource Log;
        internal static string Dir;
        internal static bool IsEpic;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<KeyCode> ReloadKey;
        internal static ConfigEntry<KeyCode> DumpKey;
        internal static ConfigEntry<bool> LogUntranslated;
        internal static ConfigEntry<float> AutoDump;

        void Awake()
        {
            Log = Logger;
            Dir = Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
            Enabled = Config.Bind("General", "Enabled", true,
                "true: 日本語化する。false: 何もしない（ゲーム本来の表示に戻す）");
            ReloadKey = Config.Bind("Debug", "ReloadKey", KeyCode.F10,
                "Amazon 版: translation_ja.tsv を読み直すキー（None で無効）");
            DumpKey = Config.Bind("Debug", "DumpKey", KeyCode.None,
                "確認用: 表示中のテキストとフォントをログに書き出すキー（None で無効）");
            LogUntranslated = Config.Bind("Debug", "LogUntranslated", false,
                "確認用（Amazon 版）: 訳が見つからなかった英語を BepInEx\\OxenfreeJP_untranslated.txt に書き出す");
            AutoDump = Config.Bind("Debug", "AutoDumpSeconds", 0f,
                "確認用: この秒数ごとに表示中のテキストをログに書き出す（0 で無効）");
            if (!Enabled.Value)
            {
                Log.LogInfo("Enabled = false のため日本語化は無効です");
                return;
            }

            IsEpic = AccessTools.TypeByName("FontManager") != null;
            Log.LogInfo("ゲームの版: " + (IsEpic ? "Epic Games 版（Unity 2020）" : "Amazon Games 版（Unity 5.3）") +
                        " / Unity " + Application.unityVersion);
            if (!IsEpic) Translations.Load();
            try
            {
                var h = new Harmony(Guid);
                Patches.Apply(h);
                int n = 0;
                foreach (var m in h.GetPatchedMethods()) { n++; Log.LogDebug("patched: " + m.DeclaringType + "." + m.Name); }
                Log.LogInfo("パッチを適用しました（" + n + " 箇所）");
            }
            catch (Exception e)
            {
                Log.LogError("パッチの適用に失敗しました: " + e);
            }
            var go = new GameObject("OxenfreeJP_Runner");
            go.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }
    }

    // ------------------------------------------------------------------ 訳文（Amazon 版）
    internal static class Translations
    {
        static Dictionary<ulong, string> map = new Dictionary<ulong, string>();
        // 訳文ごとの文節の切れ目（訳文中の位置）。TSV の「\|」から作る
        static Dictionary<string, int[]> phrases = new Dictionary<string, int[]>();
        static readonly HashSet<string> logged = new HashSet<string>();

        // FNV-1a 64bit（UTF-16 の各文字を 2 バイトとして）。tools\make_release.py と同じ計算
        internal static ulong Hash(string s)
        {
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                h ^= (byte)(c & 0xff); h *= 1099511628211UL;
                h ^= (byte)(c >> 8); h *= 1099511628211UL;
            }
            return h;
        }

        // 形式: ハッシュ（16 進 16 桁）<TAB>訳文。訳文中の改行は \n、タブは \t、バックスラッシュは \\。# で始まる行は注釈
        internal static void Load()
        {
            var m = new Dictionary<ulong, string>();
            var ph = new Dictionary<string, int[]>();
            string path = Path.Combine(Plugin.Dir, "translation_ja.tsv");
            try
            {
                foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    if (raw.Length == 0 || raw[0] == '#') continue;
                    int t = raw.IndexOf('\t');
                    if (t <= 0) continue;
                    var cuts = new List<int>();
                    string v = Unescape(raw.Substring(t + 1), cuts);
                    if (cuts.Count > 0) ph[v] = cuts.ToArray();
                    ulong k;
                    try { k = Convert.ToUInt64(raw.Substring(0, t).Trim(), 16); } catch { continue; }
                    if (v.Length > 0) m[k] = v;
                }
                map = m;
                phrases = ph;
                Plugin.Log.LogInfo("訳文 " + m.Count + " 件を読み込みました");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("訳文ファイルを読み込めませんでした: " + path + " : " + e.Message);
            }
        }

        static string Unescape(string s, List<int> cuts)
        {
            if (s.IndexOf('\\') < 0) return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char d = s[++i];
                    if (d == 'n') sb.Append('\n');
                    else if (d == 't') sb.Append('\t');
                    else if (d == '|') cuts.Add(sb.Length);
                    else sb.Append(d);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        // s の中の文節の切れ目（s での位置）。訳文そのもの、または「名前：訳文」の字幕なら分かる。分からなければ null
        internal static int[] Phrases(string s)
        {
            int[] p;
            if (phrases.TryGetValue(s, out p)) return p;
            int c = s.IndexOf("</color>：");
            int off;
            if (c >= 0) off = c + "</color>：".Length;
            else
            {
                // ラジオの「94.7：本文」
                c = s.IndexOf('：');
                if (c < 2 || c > 6) return null;
                off = c + 1;
            }
            if (!phrases.TryGetValue(s.Substring(off), out p)) return null;
            var r = new int[p.Length];
            for (int i = 0; i < p.Length; i++) r[i] = p[i] + off;
            return r;
        }

        // 英語の文と一致する訳（前後の空白は無視して照合）。無ければ null
        internal static string Get(string en)
        {
            if (string.IsNullOrEmpty(en) || en.Length > 2000) return null;
            string key = en.Trim();
            if (key.Length == 0) return null;
            string ja;
            if (map.TryGetValue(Hash(key), out ja)) return ja;
            if (Plugin.LogUntranslated.Value && !JpFont.HasJapanese(key) && HasWord(key) && logged.Add(key))
            {
                try
                {
                    File.AppendAllText(Path.Combine(Paths.BepInExRootPath, "OxenfreeJP_untranslated.txt"),
                        key.Replace("\r", "").Replace("\n", "\\n") + "\r\n", Encoding.UTF8);
                }
                catch { }
            }
            return null;
        }

        static bool HasWord(string s)
        {
            int run = 0;
            foreach (char c in s)
            {
                if (c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z') { if (++run >= 2) return true; }
                else run = 0;
            }
            return false;
        }
    }

    // ------------------------------------------------------------------ フォント
    internal static class JpFont
    {
        static Font font;
        static bool tried;
        // 元のフォント（日本語でなくなったときに戻す）
        static readonly Dictionary<int, Font> orig = new Dictionary<int, Font>();
        static readonly Dictionary<int, VerticalWrapMode> origV = new Dictionary<int, VerticalWrapMode>();

        internal static Font Font
        {
            get
            {
                if (!tried) Load();
                return font;
            }
        }

        static void Load()
        {
            tried = true;
            string name = Plugin.IsEpic ? "zenmarugothic_u2020.bundle" : "zenmarugothic_u5.bundle";
            string path = Path.Combine(Plugin.Dir, name);
            try
            {
                var ab = AssetBundle.LoadFromFile(path);
                if (ab == null) { Plugin.Log.LogError("フォントを読み込めませんでした: " + path); return; }
                var fonts = ab.LoadAllAssets<Font>();
                if (fonts.Length > 0)
                {
                    font = fonts[0];
                    font.hideFlags = HideFlags.HideAndDontSave;
                    UnityEngine.Object.DontDestroyOnLoad(font);
                    Plugin.Log.LogInfo("日本語フォントを読み込みました: " + font.name + " (dynamic=" + font.dynamic + ")");
                    Font.textureRebuilt += OnTextureRebuilt;
                }
                else Plugin.Log.LogError("フォントのバンドルに Font がありません: " + path);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("フォントの読み込みに失敗しました: " + e);
            }
        }

        // フォントの文字画像が作り直されたら、このフォントを使う Text をすべて描き直す
        // （ゲームの最初の画面「スタート」が描かれないままになるのを防ぐ）
        static void OnTextureRebuilt(Font f)
        {
            if (!ReferenceEquals(f, font)) return;
            dirtyFrames = 2;
        }

        internal static int dirtyFrames;

        internal static void RefreshTexts()
        {
            if (dirtyFrames <= 0 || ReferenceEquals(font, null)) return;
            dirtyFrames--;
            foreach (var t in Resources.FindObjectsOfTypeAll<Text>())
            {
                if (t != null && ReferenceEquals(t.font, font) && t.isActiveAndEnabled) t.SetAllDirty();
            }
        }

        internal static bool HasJapanese(string s)
        {
            if (s == null) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= 0x3000 && c <= 0x9fff || c >= 0xff00 && c <= 0xffef) return true;
            }
            return false;
        }

        // 日本語を含む文ならフォントを Zen Maru Gothic に、そうでなければ元のフォントに戻す
        internal static void Apply(Text t, string s)
        {
            if (ReferenceEquals(t, null)) return;
            int id = t.GetInstanceID();
            if (HasJapanese(s))
            {
                var f = Font;
                if (ReferenceEquals(f, null)) return;
                if (!ReferenceEquals(t.font, f))
                {
                    if (!orig.ContainsKey(id)) orig[id] = t.font;
                    t.font = f;
                }
                // Zen Maru Gothic は行の高さが英語のフォントより大きく、英語用の低い枠では
                // 行ごと消される（タイトル画面の「スタート」など）ので、縦にはみ出しても描く
                // （Epic 版はゲーム自身が FontManager 経由でこのフォントにする場合もある）
                if (!origV.ContainsKey(id)) origV[id] = t.verticalOverflow;
                t.verticalOverflow = VerticalWrapMode.Overflow;
            }
            else
            {
                Font o;
                if (orig.TryGetValue(id, out o))
                {
                    orig.Remove(id);
                    if (o != null) t.font = o;
                }
                VerticalWrapMode v;
                if (origV.TryGetValue(id, out v)) { t.verticalOverflow = v; origV.Remove(id); }
            }
        }

        internal static void Apply(TextMesh t, string s)
        {
            if (ReferenceEquals(t, null) || !HasJapanese(s)) return;
            var f = Font;
            if (ReferenceEquals(f, null) || ReferenceEquals(t.font, f)) return;
            t.font = f;
            var r = t.GetComponent<MeshRenderer>();
            if (r != null) r.sharedMaterial = f.material;
        }
    }

    // ------------------------------------------------------------------ Amazon 版: 表示言語を英語に固定
    internal static class AmazonLanguage
    {
        static FieldInfo field;
        static bool missing;

        // Dialog._textLanguage を英語に保つ（textLanguage の差し替えが呼び出し元に埋め込まれて効かない場合の備え）
        internal static void Keep()
        {
            if (missing) return;
            try
            {
                if (field == null)
                {
                    field = AccessTools.Field(AccessTools.TypeByName("Dialog"), "_textLanguage");
                    if (field == null) { missing = true; return; }
                }
                if (Convert.ToInt32(field.GetValue(null)) != (int)SystemLanguage.English)
                {
                    Plugin.Log.LogInfo("ゲームの表示言語を英語に戻しました（" + field.GetValue(null) + "）");
                    field.SetValue(null, SystemLanguage.English);
                }
            }
            catch (Exception e)
            {
                missing = true;
                Plugin.Log.LogWarning("表示言語を確認できませんでした: " + e.Message);
            }
        }
    }

    // ------------------------------------------------------------------ 字幕の話し手の名前
    // 字幕は「<color=#xxxxxx>REN</color>: 本文」の形で作られるので、名前の部分を日本語にする
    internal static class Speakers
    {
        const string Close = "</color>: ";
        static readonly Dictionary<string, string> names = new Dictionary<string, string>
        {
            { "ALEX", "アレックス" }, { "JONAS", "ジョナス" }, { "REN", "レン" }, { "NONA", "ノーナ" },
            { "CLARISSA", "クラリッサ" }, { "MICHAEL", "マイケル" }, { "MAGGIE", "マギー" },
            { "GHOST", "幽霊" }, { "GHOST ALEX", "幽霊のアレックス" }, { "RADIO", "ラジオ" },
            { "TOUR GUIDE", "ツアーガイド" },
        };

        internal static string Translate(string s)
        {
            if (s == null) return s;
            if (!s.StartsWith("<color=#")) return Radio(s);
            int gt = s.IndexOf('>');
            int end = s.IndexOf(Close, StringComparison.Ordinal);
            if (gt < 0 || end <= gt) return s;
            string ja;
            string name = s.Substring(gt + 1, end - gt - 1);
            string body = s.Substring(end + Close.Length);
            string bodyJa = Translations.Get(body);
            // 名前が一覧に無いもの（ラジオの周波数「88.3」など）は名前はそのままで、本文だけ訳す
            if (!names.TryGetValue(name.Trim().ToUpperInvariant(), out ja))
            {
                if (bodyJa == null) return s;
                ja = name;
            }
            // 「: 」の空白で改行されて名前だけが 1 行目に残らないよう、全角の「：」にする
            return s.Substring(0, gt + 1) + ja + "</color>：" + (bodyJa ?? body);
        }

        // ラジオの字幕「94.7: 本文」。周波数を外して本文を訳す
        static string Radio(string s)
        {
            int c = s.IndexOf(": ", StringComparison.Ordinal);
            if (c < 2 || c > 6) return s;
            for (int i = 0; i < c; i++) if (!char.IsDigit(s[i]) && s[i] != '.') return s;
            string ja = Translations.Get(s.Substring(c + 2));
            return ja == null ? s : s.Substring(0, c) + "：" + ja;
        }
    }

    // ------------------------------------------------------------------ 日本語の改行（禁則処理）
    // Unity 5.3 の Text は日本語をどの文字の前でも折り返すので、
    // 「。」「、」などが行頭に来たり、最後の行に 1〜2 文字だけ残ったりする。
    // 折り返し位置を TextGenerator で調べ、改行を自分で入れ直す。
    // メニュー項目の見た目合わせ（Amazon 版）。
    // ・選択中に出る筆書きの白いモヤ（親の SelectedImage）は英語に合わせて幅 260 固定なので、日本語の文字幅に合わせる
    // ・項目名が長すぎてチェックボックスや画面端にかかるときは文字を少し小さくする
    // ・エピソード選択の名前は折り返さず、収まらなければ文字を小さくする
    internal static class MenuFit
    {
        const float Pad = 25f;          // SelectedImage の左端から文字までの距離（シーンの値）
        const float MaxItem = 380f;     // 項目名の最大幅（チェックボックスの手前まで）
        const float MaxItemWide = 440f; // チェックボックスのない項目名の最大幅
        // 選択肢の吹き出しの文字の大きさ（元の何倍か）。前から順に試し、3 行に収まる最初のものを使う
        static readonly float[] ChoiceScales = { 0.84f, 0.76f, 0.68f, 0.62f };
        const int ChoiceMaxLines = 3;
        const float ChoiceLineSpacing = 0.8f;   // 選択肢の行間（元の何倍か）
        static readonly Dictionary<int, float> baseSpacing = new Dictionary<int, float>();
        const float CreditScale = 0.72f; // オープニングの出演者クレジットの文字の大きさ
        static readonly Type TalkOptionType = AccessTools.TypeByName("TalkOption");
        const float MaxEpisode = 360f;  // エピソード名の最大幅（隣の項目と重ならない幅）

        static bool IsBrushButton(RectTransform p)
        {
            var img = p.GetComponent<Image>();
            return img != null && img.sprite != null && img.sprite.name == "UIGlitchMap_invert"
                && p.GetComponent<Button>() != null && p.GetComponent<Animator>() != null;
        }
        static readonly Dictionary<int, int> baseSize = new Dictionary<int, int>();

        internal static void Fit(Text t, string s)
        {
            if (ReferenceEquals(t, null) || string.IsNullOrEmpty(s) || !JpFont.HasJapanese(s)) return;
            var parent = t.transform.parent as RectTransform;
            if (parent == null) return;
            if (TalkOptionType != null && t.GetComponentInParent(TalkOptionType) != null)
            {
                // 選択肢の吹き出しは 1 行 5 文字ほどしか入らず、「お願いだから」のような文節が途中で切れ、
                // 3 行になると吹き出しからはみ出す。文字を少し小さくして 1 行 6 文字入るようにする
                int id = t.GetInstanceID();
                int b;
                if (!baseSize.TryGetValue(id, out b)) { b = t.fontSize; baseSize[id] = b; }
                // 行間も詰める（日本語フォントは英語のフォントより行の高さが大きい）
                float ls;
                if (!baseSpacing.TryGetValue(id, out ls)) { ls = t.lineSpacing; baseSpacing[id] = ls; }
                if (t.lineSpacing != ls * ChoiceLineSpacing) t.lineSpacing = ls * ChoiceLineSpacing;
                // 文節で折り返した結果が 3 行に収まる一番大きい文字にする（長い選択肢ほど小さく）
                var size = t.rectTransform.rect.size;
                int want = Mathf.Max(10, Mathf.RoundToInt(b * ChoiceScales[0]));
                if (size.x > 1f)
                {
                    for (int k = 0; k < ChoiceScales.Length; k++)
                    {
                        want = Mathf.Max(10, Mathf.RoundToInt(b * ChoiceScales[k]));
                        t.fontSize = want;
                        if (LineBreak.LineCount(t, LineBreak.Compute(t, s, size), size) <= ChoiceMaxLines) break;
                    }
                }
                if (t.fontSize != want) t.fontSize = want;
            }
            else if (parent.name == "Labels" || (parent.parent != null && parent.parent.name == "Labels"))
            {
                // 地図の地名ラベル。枠（半透明の四角）は英語の 2 行表記に合わせた固定の大きさで、
                // 日本語だと 2 文字ずつ折り返して崩れる。折り返さず、枠を文字に合わせて広げる
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.verticalOverflow = VerticalWrapMode.Overflow;
                if (parent.name != "Labels" && parent.GetComponent<Image>() != null)
                {
                    // 文字は枠の左上から右 12・下 16 の位置に置かれる（シーンの値）。枠を文字＋余白（左右 12・上下 16）にする
                    var rt = t.rectTransform;
                    rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0f, 1f);
                    rt.offsetMin = new Vector2(12f, 16f); rt.offsetMax = new Vector2(-12f, -16f);
                    parent.sizeDelta = new Vector2(t.preferredWidth + 24f, t.preferredHeight + 32f);
                }
            }
            else if (parent.parent != null && parent.parent.name == "SignpostPopup")
            {
                // 道しるべの看板（矢印の板）。板の幅に 1 行で収まるまで文字を小さくする
                float w = t.rectTransform.rect.width;
                if (w > 1f) Shrink(t, w);
            }
            else if (s.StartsWith("出演\n"))
            {
                // オープニングの出演者クレジット（6 行）。日本語フォントは行の高さが大きく、画面下の字幕に重なるので小さくする
                int id = t.GetInstanceID();
                int b;
                if (!baseSize.TryGetValue(id, out b)) { b = t.fontSize; baseSize[id] = b; }
                int want = Mathf.Max(10, Mathf.RoundToInt(b * CreditScale));
                if (t.fontSize != want) t.fontSize = want;
            }
            else if (s.StartsWith("エピソード"))
            {
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                Shrink(t, MaxEpisode);
            }
            else if (parent.name == "SelectedImage")
            {
                // チェックボックスのある項目はその手前まで、ない項目は項目の幅いっぱいまで
                var item = parent.parent;
                float max = (item != null && item.Find("Toggle") != null) ? MaxItem : MaxItemWide;
                float w = Shrink(t, max);
                var sd = parent.sizeDelta;
                sd.x = Mathf.Max(w + Pad * 2f + 10f, 100f);
                parent.sizeDelta = sd;
            }
            else if (IsBrushButton(parent) && t.rectTransform.anchorMin.x == 0f && t.rectTransform.anchorMax.x == 1f)
            {
                // ボタン自体にモヤの画像があり、文字がボタンいっぱいに広がる形（オプションの「戻る」など）。
                // 英語より短い日本語ではモヤが長すぎるので、ボタンを縮める（伸ばしはしない）
                var rt = t.rectTransform;
                float inset = rt.offsetMin.x - rt.offsetMax.x;
                float want = Mathf.Max(t.preferredWidth + inset + 50f, 180f);
                var sd = parent.sizeDelta;
                if (want < sd.x) { sd.x = want; parent.sizeDelta = sd; }
            }
        }

        static float Shrink(Text t, float max)
        {
            int id = t.GetInstanceID();
            int b;
            if (!baseSize.TryGetValue(id, out b)) { b = t.fontSize; baseSize[id] = b; }
            if (t.fontSize != b) t.fontSize = b;
            float w = t.preferredWidth;
            if (w > max && w > 0f)
            {
                t.fontSize = Mathf.Max(10, Mathf.FloorToInt(b * max / w));
                w = t.preferredWidth;
            }
            return w;
        }
    }

    internal static class LineBreak
    {
        const string NoStart = "、。，．・：；？！!?,.)]}）］｝〕〉》」』】ゝゞーァィゥェォッャュョヮヵヶぁぃぅぇぉっゃゅょゎゕゖ…‥～〜’”\"'";
        const string NoEnd = "(（［｛〔〈《「『【‘“";
        static readonly FieldInfo TextField = AccessTools.Field(typeof(Text), "m_Text");
        static readonly TextGenerator gen = new TextGenerator();
        static bool busy;

        internal static void Fix(Text t, string s)
        {
            if (busy || ReferenceEquals(t, null) || string.IsNullOrEmpty(s) || !JpFont.HasJapanese(s)) return;
            if (t.horizontalOverflow == HorizontalWrapMode.Overflow) return;
            busy = true;
            try
            {
                var size = t.rectTransform.rect.size;
                if (size.x <= 1f) return;
                string cur = Compute(t, s, size);
                if (!ReferenceEquals(cur, s))
                {
                    TextField.SetValue(t, cur);
                    t.SetVerticesDirty();
                    t.SetLayoutDirty();
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("改行の調整に失敗しました: " + e.Message);
            }
            finally { busy = false; }
        }

        // 禁則と文節の切れ目を考えて改行を入れた文字列を返す（Text には書き込まない）
        internal static string Compute(Text t, string s, Vector2 size)
        {
            string cur = s;
            int[] cuts = Translations.Phrases(s);
            var added = new List<int>();   // 挿入した改行の位置（cur での位置）
            for (int n = 0; n < 8; n++)
            {
                var lines = Lines(t, cur, size);
                if (lines == null || lines.Count < 2) break;
                int at = -1;
                for (int i = 1; i < lines.Count && at < 0; i++)
                {
                    int st = lines[i].startCharIdx;
                    if (st <= 0 || st >= cur.Length || cur[st - 1] == '\n') continue;
                    int b = st;
                    // 行頭に来てはいけない文字・行末に残してはいけない文字の前後は分けない
                    while (b > 1 && cur[b - 1] != '\n' && (NoStart.IndexOf(cur[b]) >= 0 || NoEnd.IndexOf(cur[b - 1]) >= 0)) b--;
                    // 文節の途中なら、その行の中の一番近い文節の切れ目まで戻す（行が短くなりすぎない範囲で）
                    if (cuts != null && !IsCut(cuts, added, b))
                    {
                        int prev = lines[i - 1].startCharIdx;
                        int keep = Math.Max(2, Visible(cur, prev, b) / 2);
                        for (int q = b - 1; q > prev; q--)
                        {
                            if (cur[q - 1] == '\n') break;
                            if (IsCut(cuts, added, q) && Visible(cur, prev, q) >= keep) { b = q; break; }
                        }
                    }
                    if (b != st) at = b;
                }
                if (at < 0)
                {
                    // 最後の行が 2 文字以下なら、前の行の「、」の後ろか中ほどで改行する
                    var last = lines[lines.Count - 1];
                    int st = last.startCharIdx, prev = lines[lines.Count - 2].startCharIdx;
                    if (st > 0 && st < cur.Length && cur[st - 1] != '\n' && Visible(cur, st, cur.Length) <= 2)
                    {
                        int c = cur.LastIndexOf('、', st - 1, st - prev);
                        if (c < 0) c = cur.LastIndexOf(' ', st - 1, st - prev);
                        int b = c > prev ? c + 1 : -1;
                        // 「、」が無ければ、前の行の中の一番後ろの文節の切れ目（「もう｜やめてよ！」）
                        if (b < 0 && cuts != null)
                            for (int q = st - 1; q > prev + 1; q--)
                                if (IsCut(cuts, added, q)) { b = q; break; }
                        if (b < 0) b = (prev + cur.Length) / 2;
                        while (b > prev + 1 && (NoStart.IndexOf(cur[b]) >= 0 || NoEnd.IndexOf(cur[b - 1]) >= 0)) b--;
                        if (b > prev && b < st) at = b;
                    }
                }
                if (at < 0) break;
                cur = cur.Substring(0, at) + "\n" + cur.Substring(at);
                for (int k = 0; k < added.Count; k++) if (added[k] >= at) added[k]++;
                added.Add(at);
            }
            return cur;
        }

        // Compute の結果が何行になるか
        internal static int LineCount(Text t, string s, Vector2 size)
        {
            var lines = Lines(t, s, size);
            return lines == null ? 0 : lines.Count;
        }

        // cur の位置 q（その前で改行する位置）が文節の切れ目か。挿入した改行の分だけずらして元の位置に直す
        static bool IsCut(int[] cuts, List<int> added, int q)
        {
            int o = q;
            for (int k = 0; k < added.Count; k++) if (added[k] < q) o--;
            return Array.IndexOf(cuts, o) >= 0;
        }

        static IList<UILineInfo> Lines(Text t, string s, Vector2 size)
        {
            var st = t.GetGenerationSettings(size);
            st.verticalOverflow = VerticalWrapMode.Overflow;
            gen.Invalidate();
            if (!gen.Populate(s, st)) return null;
            return gen.lines;
        }

        // タグ（<color=…> など）と空白を除いた文字数
        static int Visible(string s, int from, int to)
        {
            int n = 0; bool tag = false;
            for (int i = from; i < to; i++)
            {
                char c = s[i];
                if (c == '<') tag = true;
                else if (c == '>' && tag) tag = false;
                else if (!tag && !char.IsWhiteSpace(c)) n++;
            }
            return n;
        }
    }

    // ------------------------------------------------------------------ Epic 版: 言語一覧の「简体中文」→「日本語」
    internal static class EpicLanguage
    {
        internal const int ChineseSimplified = 40; // UnityEngine.SystemLanguage
        internal const int Japanese = 22;
        internal const int Slot = 5;               // 言語一覧での位置（0: English … 5: 简体中文 6: Русский）
        static bool done;

        // Dialog.supportedLanguages の 5 番目（简体中文）と日本語を入れ替える。
        // 設定 text_language はこの一覧の番号で保存されるので、以後「5」が日本語を表す。
        internal static void Setup()
        {
            if (done) return;
            done = true;
            try
            {
                var dialog = AccessTools.TypeByName("Dialog");
                var listF = AccessTools.Field(dialog, "supportedLanguages");
                var list = (IList)listF.GetValue(null);
                if (list == null) { done = false; return; } // Dialog の静的初期化の途中
                int ja = -1;
                for (int i = 0; i < list.Count; i++) if (Convert.ToInt32(list[i]) == Japanese) ja = i;
                if (ja < 0 || list.Count <= Slot) { Plugin.Log.LogWarning("言語一覧に日本語がありません"); return; }
                if (Convert.ToInt32(list[Slot]) != Japanese)
                {
                    object tmp = list[Slot];
                    list[Slot] = list[ja];
                    list[ja] = tmp;
                }
                // OS の言語が日本語のとき、初回の既定値が日本語になるように
                var secF = AccessTools.Field(dialog, "secondarySupportedLanguages");
                if (secF != null)
                {
                    var sec = (IList)secF.GetValue(null);
                    bool has = false;
                    foreach (var x in sec) if (Convert.ToInt32(x) == Japanese) has = true;
                    if (!has) sec.Add(Enum.ToObject(typeof(SystemLanguage), Japanese));
                }
                // 保存済みの設定「5」は起動時に（入れ替え前の一覧で）简体中文と読まれるので日本語に直す
                var cur = AccessTools.Field(dialog, "_textLanguage");
                if (Convert.ToInt32(cur.GetValue(null)) == ChineseSimplified)
                    cur.SetValue(null, Enum.ToObject(typeof(SystemLanguage), Japanese));
                Plugin.Log.LogInfo("言語一覧の 6 番目を日本語にしました（現在の言語: " + cur.GetValue(null) + "）");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("言語一覧の書き換えに失敗しました: " + e);
            }
        }
    }

    // ------------------------------------------------------------------ Harmony パッチ
    internal static class Patches
    {
        static readonly FieldInfo TextField = AccessTools.Field(typeof(Text), "m_Text");

        internal static void Apply(Harmony h)
        {
            var self = typeof(Patches);
            h.Patch(AccessTools.PropertySetter(typeof(Text), "text"),
                prefix: new HarmonyMethod(self, "TextSetPrefix"), postfix: new HarmonyMethod(self, "TextSetPostfix"));
            h.Patch(AccessTools.Method(typeof(Text), "OnEnable"), postfix: new HarmonyMethod(self, "TextOnEnable"));
            h.Patch(AccessTools.PropertySetter(typeof(TextMesh), "text"),
                prefix: new HarmonyMethod(self, "TextMeshSetPrefix"), postfix: new HarmonyMethod(self, "TextMeshSetPostfix"));

            if (Plugin.IsEpic)
            {
                var dialog = AccessTools.TypeByName("Dialog");
                h.Patch(AccessTools.PropertyGetter(dialog, "textLanguage"), prefix: new HarmonyMethod(self, "EnsureLanguages"));
                h.Patch(AccessTools.Method(dialog, "GetTextLanguageIndex"), prefix: new HarmonyMethod(self, "EnsureLanguages"));
                h.Patch(AccessTools.Method(dialog, "SetTextLanguage", new[] { typeof(int) }), prefix: new HarmonyMethod(self, "EnsureLanguages"));
                h.Patch(AccessTools.Method(AccessTools.TypeByName("SettingDropdown"), "Start"),
                    prefix: new HarmonyMethod(self, "EnsureLanguages"), postfix: new HarmonyMethod(self, "DropdownStart"));
                var fm = AccessTools.TypeByName("FontManager");
                var get = AccessTools.Method(fm, "GetFontForLanguageAndFontType");
                if (get != null) h.Patch(get, postfix: new HarmonyMethod(self, "FontForLanguage"));
            }
            else
            {
                var line = AccessTools.TypeByName("DialogLine");
                h.Patch(AccessTools.PropertyGetter(line, "text"), postfix: new HarmonyMethod(self, "LineText"));
                // 会話は英語を日本語に置き換えるので、ゲームの表示言語は常に英語として扱う
                // （OS の言語や設定によってはスペイン語などのダミー文・空文が選ばれ、字幕の本文が消える）
                h.Patch(AccessTools.PropertyGetter(AccessTools.TypeByName("Dialog"), "textLanguage"),
                    prefix: new HarmonyMethod(self, "AmazonTextLanguage"));
                // 字幕が画面効果の下に入って白く褪せるので、字幕を最後に描く
                var sub = AccessTools.TypeByName("Subtitle");
                h.Patch(AccessTools.Method(sub, "Show"), postfix: new HarmonyMethod(self, "SubtitleShow"));
                h.Patch(AccessTools.Method(sub, "Update"), postfix: new HarmonyMethod(self, "SubtitleUpdate"));
            }
        }

        static readonly FieldInfo SubtitleText = AccessTools.Field(AccessTools.TypeByName("Subtitle"), "text");

        static void SubtitleShow(object __instance)
        {
            var t = SubtitleText == null ? null : SubtitleText.GetValue(__instance) as Text;
            if (t == null) return;
            // 字幕は専用のカメラ・キャンバス（描画順 -40）で描かれ、霧や白いフェードなどの画面効果の下に入って
            // 白く褪せて見える。字幕のカメラを他のどのカメラよりも後に描くようにして、効果の上に出す
            var canvas = t.canvas;
            var cam = canvas != null ? canvas.worldCamera : null;
            if (cam != null)
            {
                float max = float.MinValue;
                foreach (var c in Camera.allCameras) if (c != cam && c.depth > max) max = c.depth;
                if (max != float.MinValue && cam.depth <= max) cam.depth = max + 1f;
            }
            try { Backdrop(t); } catch (Exception e) { Plugin.Log.LogWarning("字幕の背景を付けられませんでした: " + e.Message); }
        }

        // 字幕の後ろに半透明の黒い帯を敷く（明るい場面やクレジットと重なっても読めるように）。
        // 帯は字幕と同じキャンバスにあるので、字幕のフェードイン・アウトに合わせて一緒に消える
        static readonly TextGenerator backGen = new TextGenerator();
        const float BackPadX = 24f, BackPadY = 8f;
        static readonly Color BackColor = new Color(0f, 0f, 0f, 0.5f);

        static readonly Dictionary<int, Vector3> backOffset = new Dictionary<int, Vector3>();

        // 字幕は Update で毎フレーム位置が動く（複数の字幕を積み上げるため）ので、帯もそれに合わせる
        static void SubtitleUpdate(object __instance)
        {
            var t = SubtitleText == null ? null : SubtitleText.GetValue(__instance) as Text;
            if (t == null) return;
            Vector3 c;
            if (!backOffset.TryGetValue(t.GetInstanceID(), out c)) return;
            var tr = t.rectTransform;
            var bt = tr.parent != null ? tr.parent.Find("JPBackdrop") : null;
            if (bt == null) return;
            bt.localPosition = tr.localPosition + tr.localRotation * Vector3.Scale(c, tr.localScale);
        }

        static void Backdrop(Text t)
        {
            var tr = t.rectTransform;
            var parent = tr.parent;
            if (parent == null) return;
            var bt = parent.Find("JPBackdrop") as RectTransform;
            Image img;
            if (bt == null)
            {
                var go = new GameObject("JPBackdrop", typeof(RectTransform));
                bt = (RectTransform)go.transform;
                bt.SetParent(parent, false);
                bt.SetSiblingIndex(tr.GetSiblingIndex());   // 字幕の文字より奥
                bt.anchorMin = bt.anchorMax = new Vector2(0.5f, 0.5f);
                bt.pivot = new Vector2(0.5f, 0.5f);
                img = go.AddComponent<Image>();
                img.color = BackColor;
                img.raycastTarget = false;
            }
            else img = bt.GetComponent<Image>();

            string s = t.text;
            if (string.IsNullOrEmpty(s) || string.IsNullOrEmpty(s.Trim())) { bt.gameObject.SetActive(false); return; }
            // 文字が実際に描かれる範囲を求める（ずれないよう Text と同じ設定で文字配置を計算する）
            var size = tr.rect.size;
            var st = t.GetGenerationSettings(size);
            st.verticalOverflow = VerticalWrapMode.Overflow;
            backGen.Invalidate();
            if (!backGen.Populate(s, st)) { bt.gameObject.SetActive(false); return; }
            var verts = backGen.verts;
            if (verts.Count == 0) { bt.gameObject.SetActive(false); return; }
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < verts.Count; i++)
            {
                var p = verts[i].position;
                if (p.x < minX) minX = p.x; if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y; if (p.y > maxY) maxY = p.y;
            }
            float unit = t.pixelsPerUnit > 0f ? 1f / t.pixelsPerUnit : 1f;
            minX *= unit; maxX *= unit; minY *= unit; maxY *= unit;
            // 頂点の座標は文字枠の基準点（pivot）からの位置
            var center = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, 0f);
            backOffset[t.GetInstanceID()] = center;
            bt.localPosition = tr.localPosition + tr.localRotation * Vector3.Scale(center, tr.localScale);
            bt.sizeDelta = new Vector2(maxX - minX + BackPadX * 2f, maxY - minY + BackPadY * 2f);
            bt.gameObject.SetActive(true);
        }

        static bool AmazonTextLanguage(ref SystemLanguage __result)
        {
            __result = SystemLanguage.English;
            return false;
        }

        // ---- 共通: uGUI Text
        static void TextSetPrefix(ref string value)
        {
            if (Plugin.IsEpic) return;
            var ja = Translations.Get(value);
            if (ja != null) { value = ja; return; }
            value = Speakers.Translate(value);
        }

        static void TextSetPostfix(Text __instance, string value)
        {
            JpFont.Apply(__instance, value);
            if (!Plugin.IsEpic) { MenuFit.Fit(__instance, value); LineBreak.Fix(__instance, value); }
        }

        static void TextOnEnable(Text __instance)
        {
            string s = (string)TextField.GetValue(__instance);
            if (!Plugin.IsEpic)
            {
                var ja = Translations.Get(s);
                if (ja != null) { __instance.text = ja; return; }
            }
            JpFont.Apply(__instance, s);
            if (!Plugin.IsEpic) { MenuFit.Fit(__instance, s); LineBreak.Fix(__instance, s); }
        }

        static void TextMeshSetPrefix(ref string value)
        {
            if (Plugin.IsEpic) return;
            var ja = Translations.Get(value);
            if (ja != null) value = ja;
        }

        static void TextMeshSetPostfix(TextMesh __instance, string value)
        {
            JpFont.Apply(__instance, value);
        }

        // ---- Amazon 版: 会話
        static void LineText(ref string __result)
        {
            var ja = Translations.Get(__result);
            if (ja != null) __result = ja;
        }

        // ---- Epic 版: 言語
        static void EnsureLanguages()
        {
            EpicLanguage.Setup();
        }

        static void DropdownStart(MonoBehaviour __instance)
        {
            var dd = __instance.GetComponent<Dropdown>();
            if (dd == null || dd.options == null || dd.options.Count <= EpicLanguage.Slot) return;
            if (dd.options[0].text != "English") return;
            dd.options[EpicLanguage.Slot].text = "日本語";
            dd.RefreshShownValue();
            Plugin.Log.LogInfo("言語の選択肢を「日本語」にしました（選択中: " + dd.value + "）");
        }

        static void FontForLanguage(SystemLanguage language, ref Font __result)
        {
            if ((int)language != EpicLanguage.Japanese) return;
            var f = JpFont.Font;
            if (!ReferenceEquals(f, null)) __result = f;
        }
    }

    // ------------------------------------------------------------------ 毎フレームの処理（キー入力）
    internal class Runner : MonoBehaviour
    {
        float nextDump = 5f;

        void Update()
        {
            if (Plugin.AutoDump.Value > 0f && Time.realtimeSinceStartup >= nextDump)
            {
                nextDump = Time.realtimeSinceStartup + Plugin.AutoDump.Value;
                Dump();
            }
            if (Plugin.IsEpic) EpicLanguage.Setup();
            else AmazonLanguage.Keep();
            // フォントは最初の Update で先に読み込む（読み込みの失敗をすぐログに出すため）
            if (JpFont.Font == null) { }
            JpFont.RefreshTexts();
            if (!Plugin.IsEpic && Plugin.ReloadKey.Value != KeyCode.None && Input.GetKeyDown(Plugin.ReloadKey.Value))
                Translations.Load();
            if (Plugin.DumpKey.Value != KeyCode.None && Input.GetKeyDown(Plugin.DumpKey.Value))
                Dump();
        }

        static void Dump()
        {
            var sb = new StringBuilder("表示中のテキスト:\n");
            foreach (var t in Resources.FindObjectsOfTypeAll<Text>())
            {
                if (!t.isActiveAndEnabled || string.IsNullOrEmpty(t.text)) continue;
                var r = t.rectTransform.rect;
                var cr = t.canvasRenderer;
                var m = t.materialForRendering;
                sb.AppendFormat("  [{0}] font={1} size={2} fit={3} box={4:0}x{5:0} color={6} crAlpha={7:0.00} mat={8} tex={9} parent={10} : {11}\n",
                    t.name, t.font != null ? t.font.name : "null", t.fontSize, t.resizeTextForBestFit, r.width, r.height,
                    t.color, cr != null ? cr.GetAlpha() : -1f,
                    m != null ? m.name + "/" + (m.shader != null ? m.shader.name : "?") : "null",
                    t.mainTexture != null ? t.mainTexture.name + " " + t.mainTexture.width + "x" + t.mainTexture.height : "null",
                    t.transform.parent != null ? t.transform.parent.name : "",
                    t.text.Replace("\n", "\\n"));
                foreach (var c in t.GetComponents<Component>()) sb.Append("      comp: " + c.GetType().FullName + "\n");
            }
            foreach (var t in Resources.FindObjectsOfTypeAll<TextMesh>())
            {
                if (t == null || !t.gameObject.activeInHierarchy || string.IsNullOrEmpty(t.text)) continue;
                sb.AppendFormat("  <TextMesh {0}> font={1} : {2}\n", t.name, t.font != null ? t.font.name : "null", t.text.Replace("\n", "\\n"));
            }
            Plugin.Log.LogInfo(sb.ToString());
        }
    }
}
