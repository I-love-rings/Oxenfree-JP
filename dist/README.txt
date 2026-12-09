Oxenfree 日本語化パッチ（非公式） v{VERSION}
================================================

■ 対応
PC 版「Oxenfree」（Epic Games 版）

■ これは何か
Epic Games 版のデータには公式の日本語訳が含まれていますが、ゲームの言語設定に「日本語」がありません。
このパッチは、言語設定から日本語を選べるようにします。
・言語の一覧の「简体中文」の位置を「日本語」に置き換えます
・日本語の表示には Zen Maru Gothic（丸ゴシック）を使います
訳文はゲームに入っている公式の日本語訳です。このパッチには訳文を含めていません。

■ インストール
1. zip をすべて展開します（中のファイルをばらばらにしないでください）。
2. ゲームを終了した状態で「インストール.bat」をダブルクリックします。
   ゲームフォルダは Epic Games Launcher の情報から自動で探します。
   見つからないときは、OXENFREE.exe があるフォルダを入力してください。
3. ゲームを起動し、オプションの言語の一覧で「日本語」を選びます。
   （Windows の表示言語が日本語なら、最初から日本語になっていることがあります）

上書きする同じ名前のファイル（他の MOD の winhttp.dll など）は、
ゲームフォルダ\OxenfreeJP_backup に退避してから入れます。ゲーム本体のファイルは書き換えません。

■ アンインストール（元に戻す）
ゲームを終了した状態で「アンインストール.bat」をダブルクリックします。
パッチのファイルを取り除き、OxenfreeJP_backup に退避したファイルを元に戻します。

手で戻す場合は、ゲームフォルダから次のものを削除してください。
・winhttp.dll
・doorstop_config.ini
・BepInEx フォルダ（他の BepInEx の MOD を使っている場合は BepInEx\plugins\OxenfreeJP だけ）
・Oxenfree日本語化パッチ_README.txt
OxenfreeJP_backup フォルダがあれば、その中身をゲームフォルダに戻してください。

■ 入っているもの
・BepInEx 5.4.23.2（MOD を読み込む仕組み。winhttp.dll・doorstop_config.ini・BepInEx フォルダ）
・BepInEx\plugins\OxenfreeJP\OxenfreeJP.dll（このパッチ本体）
・BepInEx\plugins\OxenfreeJP\zenmarugothic_u2020.bundle（日本語フォント Zen Maru Gothic）

■ 設定
BepInEx\config\jp.ilovering.oxenfreejp.cfg（初回起動で作られます）
・Enabled = false にすると日本語化を止めます

■ ライセンス
・パッチのプログラム: MIT License
・日本語フォント Zen Maru Gothic: SIL Open Font License 1.1（BepInEx\plugins\OxenfreeJP\OFL.txt）
・BepInEx: MIT License（BepInEx\BepInEx_LICENSE.txt）

■ 注意
非公式のパッチです。ゲームの権利者とは関係ありません。利用は自己責任でお願いします。
ゲームの更新でパッチが効かなくなることがあります。その場合は、いったんアンインストールしてください。

配布元: https://github.com/I-love-rings/Oxenfree-JP
