<p align="center">
  <img src="docs/images/icon.png" width="120" height="120" alt="ETS2/ATS NowPlayingHUD Icon">
</p>

<h1 align="center">ETS2/ATS NowPlayingHUD</h1>

<p align="center">
American Truck Simulator / Euro Truck Simulator 2 のHUD（ルートアドバイザーの縦並びウィジェット）に、<br>
PC で再生中の音楽・動画のアルバムアート・曲名・アーティスト名（・アルバム名）を、<br>
ゲーム内ラジオのウィジェットと同じ見た目で表示する Mod です。
</p>

<p align="center">
  <a href="README.md">English</a> | <a href="README_ja.md">日本語</a>
</p>

<p align="center">
  <a href="https://opensource.org/licenses/MIT"><img src="https://img.shields.io/badge/License-MIT-yellow.svg" alt="License"></a>
  <a href="https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD/releases/latest"><img alt="GitHub release (latest by date)" src="https://img.shields.io/github/v/release/Wea017net/ETS2-ATS-NowPlayingHUD?logo=github&label=Latest"></a>
  <a href="https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD/releases"><img alt="GitHub release (total downloads)" src="https://img.shields.io/github/downloads/Wea017net/ETS2-ATS-NowPlayingHUD/total"></a>
  <img src="https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD/actions/workflows/dotnet.yml/badge.svg" alt="Build Status">
</p>

## インストール

> [!IMPORTANT]
> ゲームの起動中はインストールできません。ゲームを終了してから始めてください。

1. [Releases](https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD/releases) から最新版の `ETS2-ATS-NowPlayingHUD_win-x64_<バージョン>.zip` をダウンロードします。
2. zipファイルを展開します。
3. 展開したフォルダの `ETS2-ATS-NowPlayingHUD.exe` を起動します。アプリはシステムトレイに常駐し、アイコンをクリックするとメニューが開きます。
4. ゲームを終了した状態で、トレイメニューの「ETS2: 未インストール」/「ATS: 未インストール」→「インストール」を選びます。
   「見つかりません」と表示されるときは、[Mod の管理と更新](#mod-の管理と更新)の手順でゲームのフォルダを指定してください。
5. ゲームの Mod マネージャーで「NowPlayingHUD」を有効にします。
6. PC で曲を再生し、ゲームを始めると、ルートアドバイザーの上に表示されます。

> [!TIP]
> トレイメニューに「● ゲームに表示中」と出れば、ゲーム側との接続に成功しています。
> 「Windows の起動時に開始」もトレイメニューで選べます。

## スクリーンショット
### Euro Truck Simulator 2
![ETS2 のゲーム画面の左下、ルートアドバイザーの上に、再生中の曲のアルバムアート、曲名、アーティスト名、再生時間が表示されている](docs/images/screenshot_ets2.webp)

### American Truck Simulator
![ATS のゲーム画面の右下、ルートアドバイザーの上に、再生中の曲のアルバムアート、曲名、アーティスト名、再生時間が表示されている](docs/images/screenshot_ats.webp)

## 対応アプリ
音楽プレーヤー、ブラウザなど、Windows に再生情報を渡して「クイック設定」に表示されるアプリであれば対応しています。

例えば、次のアプリに対応しています。
- Spotify
- Google Chrome
- Microsoft Edge
- メディア プレーヤー

> [!NOTE]
> 以下のアプリは Windows に再生情報を渡さないため、ゲーム内に表示できません。
> - Music Center for PC (Sony)

## 動作環境
### ゲーム
- Euro Truck Simulator 2
  動作確認済み: Steam版 1.62
- American Truck Simulator
  動作確認済み: Steam版 1.62

### アプリケーション

- Windows 11 64-bit

> [!NOTE]
> - Windows 11 on ARM, Windows 10 64-bit は動作未確認です。
> - macOS, Linux はサポート対象外です。

## 仕組み

```
音楽プレーヤー、ブラウザなど、Windows に再生情報を渡すアプリ
   │ Windows のメディア情報（System Media Transport Controls）
   ▼
ETS2-ATS-NowPlayingHUD.exe（システムトレイ常駐）
   - 曲情報とアルバムアートを取得し、280×64 のウィジェットを描画
   - 共有メモリ "Local\ETS2-ATS-NowPlayingHUD.frame" に書き込み
   ▼
amtrucks.exe / eurotrucks2.exe + bin\win_x64\plugins\ETS2-ATS-NowPlayingHUD.dll（native\ のプラグイン）
   - D3D11 をフックして目印入りテクスチャ（NPHUDTX1）を見つけ、毎フレーム中身を差し替え
     （SCS の UI 定義ではプログラムを動かせないため、画像はプラグイン経由で届けます）
   ▲
now_playing_hud.scs（ゲーム側 Mod）
   - /ui/adviser_gps.sii（ルートアドバイザーのある HUD の配置）に 280×64 の枠を 1 つ追加し、目印テクスチャを表示
```

## 挙動・機能
- 再生していないとき（再生アプリの終了・停止状態）はテクスチャが完全に透明になり、ウィジェットは非表示になります。

- トレイメニューの「HUD の見た目 → 3 行目の表示」で、3 行目を再生時間（`0:02 ▬▬▬▬ 3:42`、デフォルト）かアルバム名から選べます。
  再生時間の表示は、左が現在の時間、右が曲の長さで、バーの見た目はゲームの疲労ゲージに合わせています。
  時間の文字にはいつもゲームのフォントを使い、カスタムフォントと文字の高さ位置の設定は反映しません。
  ライブ配信など、アプリが再生位置を出していないときは、曲名とアーティスト名の 2 行だけを縦の中央に表示します。
  アルバム名を選んでいるときも、アルバム情報のない曲・動画は同じ 2 行表示になります。
  アーティスト名もなく曲名しか取れないときは、曲名 1 行を縦の中央に表示します。

- トレイメニューの「HUD の見た目 → 再生 / 停止 状態を表示」をオフにすると、右端の再生中のアニメーションと一時停止のアイコンを表示しません。
  空いた場所まで文字の表示を広げます。

- 正方形でないアルバムアート（動画のサムネイルなど）は全体をそのまま表示し、余白を同じ画像のぼかしで埋めます。
  トレイメニューの「HUD の見た目 → 正方形でないアートワーク」で、正方形に切り抜く表示と引き伸ばす表示にも変えられます。
  余白を埋めずに表示することもできます。縦長の画像では空いた分だけ文字を左に詰め、横長の画像は上下の中央に表示します。
  Spotify はローカル ファイルのアルバムアートを正方形に引き伸ばして Windows に渡すため、Spotify で再生しているときは、
  曲名とアルバム名が同じ音楽ファイルを Windows の検索インデックスから探し、そのファイルにある元の画像を使います。

- 文字はゲーム本体の HUD フォント（`/font/normal.font` / `normal_bold.font`、日本語・韓国語を含む）で描画します。

  初回起動時に base.scs からフォント画像を取り出し（GDeflate 圧縮をゲーム付属の `dstorage.dll` で展開）、
  `%LOCALAPPDATA%\ETS2-ATS-NowPlayingHUD\font` にキャッシュします。キャッシュは約 100 MB で、ゲームが更新されると自動的に作り直します。
  取り出し中は Segoe UI / Yu Gothic UI で代用します。

  ゲームのフォントにない文字（『』など）が 1 文字でもある行は、
  フォントが混ざって不自然にならないよう、その行全体を Yu Gothic UI / Segoe UI で描画します。

  トレイメニューの「HUD の見た目 → フォント → カスタム...」で、PC にインストールされている好きなフォントに替えられます。
  そのフォントにない文字は Windows が自動で別のフォントで補います。「デフォルト」でゲームのフォントに戻ります。

  フォントによって文字が全体的に上や下に寄るときは、同じサブメニューの「文字の高さ位置」の ▲上へ / ▼下へ で 0.5 単位ずつ微調整できます。
  メニューは開いたままなので、ゲーム画面を見ながら調整できます。値はフォントごとに保存します。
  ゲームのフォント（「デフォルト」）はゲームと同じ位置に置かれるので、高さ位置の項目はカスタムフォントのときだけ使えます。

- トレイメニューの「ウィジェットを表示」で、ウィジェットの表示・非表示を切り替えられます。
  「表示切替のホットキー」で好きなキー（Ctrl / Alt / Shift とキーの組み合わせ、またはファンクションキー）を設定すると、
  ゲーム中でもそのキーで切り替えられます。

- 曲情報は Windows のメディア表示に出るアプリすべてから取得します（メディア プレーヤー、音楽配信アプリ、ブラウザの YouTube など）。
  複数のアプリに曲情報があるときは、一時停止中のものより再生中のものを優先します。
  複数のアプリが同時に再生中のときは、Windows が「現在のメディア」として扱っているものを表示します。
  特定のアプリをいつも優先したいときは、トレイメニューの「優先するアプリ」で選びます。選んだアプリが一時停止中で、ほかのアプリが再生中でも、選んだアプリの曲を表示します
  （「一時停止中も表示」がオフのときは、選んだアプリが再生中のときだけ優先します）。
  選んだアプリに表示する曲がないときは、「自動」と同じ決め方でほかのアプリの曲を表示します。

- 背景はゲームの HUD パネルと同じ #1E1E1E で、不透明度はゲームの「ウィジェットオプション → 背景の不透明度」に合わせます。
  ゲームはこの設定を終了時にプロファイルの config.cfg へ書き込むため、**ゲーム中に変えた値は次にゲームを起動したときから反映**されます。

  トレイメニューの「HUD の見た目 → 背景の不透明度」で「カスタム...」を選ぶと、ゲームの設定を使わずにアプリ側で不透明度を決められます。
  スライダーを動かすとゲーム内の表示もすぐ変わり、OK で確定、キャンセルで元に戻ります。「自動」でゲームの設定に戻ります。

- ゲーム内の「オーディオプレーヤー」「ウィジェットを非表示のままにする」の設定には連動しません。Mod が有効で「ウィジェットを表示」がオンなら、曲の再生中は常に表示します。

## Mod の管理と更新

トレイメニューの「ETS2: …」/「ATS: …」は、ゲームごとの状態を表します。

| 表示 | 意味 | サブメニュー |
| --- | --- | --- |
| 見つかりません | そのゲームが Steam のライブラリにない | フォルダを指定... |
| 未インストール | プラグインか Mod がない | インストール |
| 再インストールが必要 | 入っているプラグインか Mod が古い。ゲームの起動中、またはプラグインの更新に管理者権限が必要なときに表示します（それ以外は自動で更新します） | 再インストール / アンインストール |
| インストール済み | 最新の状態 | 再インストール / アンインストール |

その下の「想定解像度: ETS2 2560x1440 / ATS …」は、各ゲームに入っている Mod がどのゲーム解像度に合わせて作られたかを表します。解像度を変えても、ゲームを終了すると Mod を自動で作り直します。

ゲームのフォルダは Steam のライブラリから自動で検索します。サブメニューの一番上に、使っているフォルダを表示します。

Steam 以外で買った場合や、Steam のライブラリにない場所にある場合は、サブメニューの「フォルダを指定...」でインストール フォルダ
（`base.scs` と `bin\win_x64\amtrucks.exe` / `eurotrucks2.exe` があるフォルダ）を選んでください。
`bin\win_x64` や Steam のライブラリのフォルダを選んでも、その中・その上からゲームのフォルダを見つけます。
指定したフォルダはフォントや素材の読み込みにも使います。
「自動で探す（Steam）」を選ぶと自動に戻ります。指定したフォルダからゲームがなくなったときも、自動で Steam から探します。

Mod は、インストールするときにその PC のゲームの HUD 定義（`/ui/adviser_gps.sii`）から作ります（ゲームのファイルは配布しません）。
テクスチャの解像度もゲームの解像度（`Documents\<ゲーム名>\config.cfg` の `r_mode_width` / `r_mode_height`）に合わせます（1440p なら 448×102 で画面と等倍）。
ゲームを一度も起動していなくて config.cfg がないときは、メインモニターの解像度に合わせます（初回のゲームはデスクトップの解像度で始まるため）。

インストール後は、アプリが自動で最新に保ちます。アプリの起動中は、ゲームの終了直後と 30 秒ごとに確認し、ゲームが閉じていれば次のように動作します。
- ゲームの解像度が変わったとき、ゲームのアップデートで HUD が変わったとき、アプリを更新したときは、Mod を作り直します。次にゲームを起動したときから反映されます。
- アプリを更新したときは、プラグインを入れ替えます。ゲームのフォルダに管理者権限が必要なときは勝手に確認を出さず、通知だけ出します。その場合はメニューから「再インストール」を選んでください。
- アンインストールしたゲームや、インストールしていないゲームには何もしません。
- 何をしたかは `%LOCALAPPDATA%\ETS2-ATS-NowPlayingHUD\install.log` に残ります。

> [!NOTE]
> ゲームの起動中に解像度を変えた場合、そのプレイ中は Mod の画像が引き伸ばされて表示されます（ゲームは Mod の画像を起動時に読み込むため）。次に起動したときから合います。

- インストールするときにゲームのフォルダに書き込めない場合（Program Files の下など）は、管理者として実行するかどうかの確認が出ます。
- インストールとアンインストールはコマンドでもできます。`ETS2-ATS-NowPlayingHUD.exe --install [all|ats|ets2]` でインストール、`--uninstall [all|ats|ets2]` で削除します（省略すると `all` = 両方）。

## 設定

トレイメニューか `%APPDATA%\ETS2-ATS-NowPlayingHUD\settings.json` で設定します。

> [!IMPORTANT]
> `settings.json` を直接編集するときは、先にアプリを終了してください。アプリは起動時にだけこのファイルを読み込み、トレイメニューで設定を変えるとファイル全体を書き直します。

| 項目 | 既定 | 内容 |
| --- | --- | --- |
| ShowWidget | true | ウィジェットを表示する（トレイメニュー / ホットキーで切り替え） |
| Hotkey | null | 表示切替のホットキー（例: `Ctrl+Shift+N`）。null = なし |
| ShowAlbum | false | 3 行目の表示（トレイメニュー「HUD の見た目 → 3 行目の表示」）。true = アルバム名、false = 再生時間（プログレスバー付き）。アルバム情報や再生位置がないときは 2 行を、曲名しかないときは 1 行を中央に表示 |
| CoverMode | "fit" | 正方形でないアルバムアートの表示方法（トレイメニュー「HUD の見た目 → 正方形でないアートワーク」）。`fit` = そのまま表示して余白をぼかしで埋める、`compact` = そのまま表示して余白を埋めない（縦長の画像では文字を左に詰める）、`crop` = 正方形に切り抜く、`stretch` = 正方形に引き伸ばす |
| ShowPlayState | true | 再生中のアニメーションと一時停止のアイコンを表示する（オフのときは、空いた場所まで文字の表示を広げる） |
| ShowWhenPaused | true | 一時停止中も表示する |
| PreferredApp | null | 優先して表示するアプリ（トレイメニュー「優先するアプリ」。`Chrome` など Windows が使うアプリの ID）。null = 自動（再生中のアプリ） |
| CustomFont | null | ウィジェットの文字のフォント名（トレイメニュー「HUD の見た目 → フォント」）。null = ゲームのフォント |
| TextOffsets | {} | 文字の高さ位置の調整（HUD 単位、+ = 下）。フォント名ごとの値で、カスタムフォントにだけ使い、ゲームのフォントには使いません |
| Language | null | トレイメニューの言語（ゲームの言語コード: `ja_jp`、`en_us`、`de_de` など。ATS / ETS2 の全 43 言語）。null = 自動（ゲームの言語、見つからなければ Windows の言語） |
| Fps | 48 | 再生中アニメーションとスクロールのフレームレート |
| BackgroundAlpha | -1 | 背景の不透明度（トレイメニュー「HUD の見た目 → 背景の不透明度」）。-1 = 自動: ゲームの「ウィジェットオプション → 背景の不透明度」に合わせる（プロファイルの config.cfg の `g_adviser_alpha`）、0〜255 = カスタム |
| GameDirs | {} | 手動で指定したゲームのフォルダ（トレイメニュー「フォルダを指定...」。例: `{"ATS": "E:\\Games\\American Truck Simulator"}`）。指定のないゲームは Steam から探す |
| GamePath | （自動） | フォント・素材の読み込み元のフォルダ（通常は不要。GameDirs / Steam より優先） |

## 注意

> [!WARNING]
> - `/ui/adviser_gps.sii` を丸ごと差し替えるため、ルートアドバイザーのある HUD の配置を変える他の Mod とは同時に使用できません（上にある方が優先）。
> - DirectX 11 でのみ動作します（プラグインが D3D11 をフックするため）。
> - TruckersMP では使用できません。

## うまく表示されないとき

- `<ゲームのフォルダ>\bin\win_x64\plugins\ETS2-ATS-NowPlayingHUD.log` に
  `marker texture detected via ...` が出ていれば、ゲームがウィジェットのテクスチャを読み込んでいます。
  `showing frames from the tray app` が出ていれば、アプリからの映像が届いています。
- 表示されない場合は、Mod が有効になっているか確認し、ログを添えて [GitHub の Issues](https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD/issues) で知らせてください。

> [!TIP]
> ゲームなしで動作を確認するには、`ETS2-ATS-NowPlayingHUD.exe --selftest out.png log.txt` を実行します。
> 今 Windows が認識している曲情報と、描画したウィジェットを保存します。

## ビルド

```powershell
.\build.ps1
```

必要なもの: Zig（プラグインの C コンパイル、`winget install zig.zig`）、.NET 10 SDK。
プラグイン（`dist\plugin\ETS2-ATS-NowPlayingHUD.dll`）はアプリの exe に埋め込まれるので、配布するのは `dist\app` だけで足ります。

ゲームなしでプラグインを試すには、アプリを起動した状態で
`build\nph_test.exe dist\plugin\ETS2-ATS-NowPlayingHUD.dll 4 out.bmp 448 102` を実行します。
ゲームと同じようにテクスチャを作り、プラグインが書き込んだ結果を out.bmp に保存します。

## アンインストール手順

- ゲームを終了した状態で、トレイメニューの「ETS2: …」/「ATS: …」→「アンインストール」を選びます。
  プラグインとそのログ、Mod を削除します。他のプラグイン・Mod には触りません。
- トレイメニューで「Windows の起動時に開始」をオフにしてから、アプリを終了します。
