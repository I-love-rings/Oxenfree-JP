# Oxenfree 日本語化パッチ（非公式）

PC 版「Oxenfree」（Epic Games 版）の言語設定で日本語を選べるようにする非公式パッチです。

Epic Games 版のデータには公式の日本語訳が含まれていますが、言語設定に「日本語」がありません。このパッチは、言語設定から日本語を選べるようにします。訳文はゲームに入っている公式のものを使い、このリポジトリには訳文もゲームのデータも含めていません。

- ダウンロード: [Releases](../../releases/latest) の `Oxenfree_JP_Patch_v*.zip`
- 利用者向けの説明: [dist/README.txt](dist/README.txt)（配布 zip の README.txt）

## 使い方（要約）

1. zip をすべて展開する
2. ゲームを終了した状態で `インストール.bat` を実行する（ゲームフォルダは自動で探す。見つからなければ入力する）
3. ゲームを起動し、オプションの言語の一覧で「日本語」を選ぶ

元に戻すときは `アンインストール.bat` を実行してください。上書きしたファイルは `OxenfreeJP_backup` から戻します。

## しくみ

BepInEx 5 のプラグイン（`src/OxenfreeJP.cs`）で、ゲームの処理を Harmony で書き換えます。

| 項目 | 内容 |
|---|---|
| 言語の一覧 | `Dialog.supportedLanguages` の 6 番目（简体中文）を日本語（`SystemLanguage.Japanese`）と入れ替え、設定画面の一覧の表示も「日本語」にする。前に简体中文を選んで保存していた場合は日本語として読む |
| フォント | `FontManager.GetFontForLanguageAndFontType` が日本語のときに返すフォントを Zen Maru Gothic にする。フォントは Unity 2020.3 の AssetBundle（`zenmarugothic_u2020.bundle`）に入れてある |

プラグインのソースには Amazon Games 版向けの処理も入っていますが、この配布物は Epic Games 版用です（Epic Games 版ではその処理は動きません）。

## フォルダ構成

```
dist/                     配布 zip の中身
  インストール.bat / アンインストール.bat / OxenfreeJP_install.ps1
  README.txt              利用者向けの説明
  files/                  ゲームフォルダに入れるもの（BepInEx 5.4.23.2 とプラグイン）
src/
  OxenfreeJP.cs           プラグイン本体
  build_plugin.py         OxenfreeJP.dll のビルド（.NET Framework 付属の csc.exe）
  build_font_bundle.py    Zen Maru Gothic のフォント AssetBundle を作る（UnityPy・fonttools）
tools/make_release.py     dist/ から配布 zip を作る
fonts/                    Zen Maru Gothic のライセンス（OFL）と作者
```

## ビルド

```powershell
py -3 src\build_plugin.py "<Unity の UnityEngine.dll などがある Managed フォルダの親>"
py -3 tools\make_release.py 1.0.0
```

`build_plugin.py` の出力先は開発用フォルダの構成になっているので、できた `OxenfreeJP.dll` を `dist/files/BepInEx/plugins/OxenfreeJP/` に置いてから zip を作ってください。

## ライセンス

- プログラム: MIT License（[LICENSE](LICENSE)）
- 日本語フォント: [Zen Maru Gothic](https://fonts.google.com/specimen/Zen+Maru+Gothic)（SIL Open Font License 1.1、[fonts/OFL.txt](fonts/OFL.txt)）
- BepInEx: MIT License（[dist/files/BepInEx/BepInEx_LICENSE.txt](dist/files/BepInEx/BepInEx_LICENSE.txt)）
- ゲーム本体と公式の日本語訳の著作権は各権利者に帰属します。このリポジトリにゲームのデータは含めていません
