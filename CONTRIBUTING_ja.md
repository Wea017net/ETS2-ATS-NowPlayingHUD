# ETS2/ATS NowPlayingHUD への貢献について

[English](CONTRIBUTING.md) | **日本語**

ETS2/ATS NowPlayingHUD に関心を持っていただき、ありがとうございます！

バグ報告、機能の提案、翻訳やドキュメントの改善、コードの修正など、さまざまな形での貢献を歓迎しています。
Issue と Pull Request は、英語でも日本語でも書けます。

## 貢献の方法

- 不具合の報告や再現手順の共有
- 新機能や改善案の提案
- トレイメニューの翻訳の修正
- ドキュメントの修正
- バグ修正や機能改善の Pull Request

大きな変更に着手する前には、まず Issue で方針を相談することをおすすめします。

## Issue の作成

[Issues](https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD/issues) に、バグ報告や機能提案を投稿できます。
投稿前に同じ内容の Issue がないか確認し、テンプレートのフォームに沿って記入してください。

バグ報告には、次のログがあると原因を調べやすくなります。
- プラグインのログ: `<ゲームのフォルダ>\bin\win_x64\plugins\ETS2-ATS-NowPlayingHUD.log`
- インストールのログ: `%LOCALAPPDATA%\ETS2-ATS-NowPlayingHUD\install.log`

> [!IMPORTANT]
> ログや画像を共有する前に、個人情報（Windows のユーザー名が入ったパスなど）が含まれていないか確認してください。

## 開発環境の準備

### 必要なもの

- Windows 11 64-bit
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Zig](https://ziglang.org/)（`winget install zig.zig`。リリースのビルドには 0.17.1 を使っています）
- Git

### ビルド

1. リポジトリを Fork し、Fork したリポジトリをクローンします。

   ```powershell
   git clone https://github.com/YOUR_USERNAME/ETS2-ATS-NowPlayingHUD.git
   cd ETS2-ATS-NowPlayingHUD
   ```

2. プラグインとアプリをビルドします。結果は `dist` フォルダに入ります。

   ```powershell
   .\build.ps1
   ```

アプリだけを変更したときは、2 回目から次のコマンドでもビルドできます。
プラグインは `build.ps1` が作ったものをアプリに埋め込むので、最初に一度は `build.ps1` を実行してください。

```powershell
dotnet publish app\ETS2-ATS-NowPlayingHUD -c Release -o dist\app
```

アプリの起動中は exe を上書きできません。ビルドする前に、トレイメニューの「終了」でアプリを終了してください。

> [!NOTE]
> 自分でビルドしたアプリも、匿名の利用状況データを作者の TelemetryDeck に送信します。
> 開発中は、トレイメニューの「匿名の利用状況データを送信」をオフにしてください。

### フォルダの構成

| 場所 | 内容 |
| --- | --- |
| `app/ETS2-ATS-NowPlayingHUD` | システムトレイに常駐するアプリ（C#）。曲情報の取得、ウィジェットの描画、プラグインと Mod のインストール |
| `native` | ゲームに読み込まれるプラグイン（C） |
| `native/test` | ゲームなしでプラグインを試すプログラム |

アプリとプラグインは共有メモリでやり取りします。`native/nph_shared.h` を変更するときは、`SharedChannel.cs` も同じ構成に直してください。

## 動作確認

ゲームなしでも、次のコマンドで確認できます。

```powershell
# 今の曲情報で描画したウィジェットを out.png に保存する
dist\app\ETS2-ATS-NowPlayingHUD.exe --selftest out.png log.txt
```

```powershell
# トレイメニューの文言を全言語分書き出す（抜けがあると ERROR と出る）
dist\app\ETS2-ATS-NowPlayingHUD.exe --selftest strings strings.txt
```

```powershell
# プラグインを試す（アプリを起動した状態で実行し、結果は out.bmp に保存する）
build\nph_test.exe dist\plugin\ETS2-ATS-NowPlayingHUD.dll 4 out.bmp 448 102
```

プラグインや Mod の作り方を変更したときは、できるだけ実際のゲーム（ETS2 か ATS）でも確認してください。

## 翻訳

トレイメニューの文言は、`app/ETS2-ATS-NowPlayingHUD` の `Strings.cs` と `StringsMore*.cs` にあります。

- 言語は、ゲームの言語コード（`ja_jp`、`de_de` など）ごとに分かれています。
- 文言の順番には意味があるので、並べ替えないでください。
- 項目を追加するときは、`Strings.cs` の `T` と、その項目を置くファイルの全言語に、同じ順番で追加してください。訳せない言語には英語の文言を入れてください。
- 変更したら、上の `--selftest strings` で確認してください。

日本語と英語以外の翻訳は、その言語を母語とする人の確認を受けていません。不自然な表現を見つけたら、ぜひ教えてください。

## Pull Request の作成

1. 最新の `main` ブランチから、作業用のブランチを作成します。

   ```powershell
   git checkout -b fix/short-description
   ```

2. 変更を加え、ビルドと動作確認をします。
3. 変更内容がわかるコミットメッセージを付けます。`feat:`、`fix:`、`docs:`、`chore:` などを先頭に付けてください。
4. Fork 先へ push し、このリポジトリの `main` ブランチに対して Pull Request を作成します。

Pull Request の説明には、変更の目的、主な変更点、確認した内容、関連する Issue（あれば）を書いてください。
ウィジェットやメニューの見た目を変更した場合は、変更前後のスクリーンショットがあるとレビューしやすくなります。

変更はできるだけ目的ごとに分け、無関係な修正を 1 つの Pull Request に含めないようにしてください。

## コーディングガイドライン

- 既存のコードのスタイルや命名規則に合わせてください。
- 読みやすさを重視し、必要以上に複雑な実装を避けてください。
- プラグインはゲームの中で動きます。エラーが起きてもゲームを止めず、描画を遅くしないようにしてください。
- 新しい依存関係を追加する場合は、理由とライセンスを Pull Request で説明し、[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) にも追記してください。
- 利用者に見える動作を変更した場合は、`README.md` と `README_ja.md` の両方を更新してください。片方の言語しか書けない場合は、Pull Request にそう書いてください。

> [!WARNING]
> 次のものはコミットしないでください。
> - ゲームから取り出したファイル（`.scs`、フォント、画像など）
> - パスワードやアクセストークンなどの認証情報

## ライセンスと権利について

このプロジェクトは [MIT License](LICENSE) のもとで公開されています。貢献されたコードも、同じライセンスのもとで配布されます。
提出する内容について、必要な権利や許可を持っていることを確認してください。

このプロジェクトは非公式のもので、SCS Software とは関係ありません。

## 行動上のお願い

相手を尊重した、建設的なコミュニケーションをお願いします。意見が異なる場合も、コードや提案の内容に焦点を当てて議論してください。
嫌がらせ、差別的な発言、個人攻撃などはお控えください。
