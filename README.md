# as400-data-viewer

AS400 データ閲覧は、Windowsで受注残・売掛残を検索し、未入金台帳・入金消込・Excel出力を扱う試作アプリです。WinForms上のWebView2に画面を表示し、WindowsのODBCユーザーDSNでAS400に接続します。

## 起動

.NET 8 SDKとWebView2 Runtimeを用意し、Excelで接続できるWindowsユーザーでこのフォルダーを開きます。次のコマンドで設定例から `appsettings.Local.json` を作り、DSN、スキーマ、テーブル、各列の値を実際の設定に置き換えます。このファイルはGitの除外対象です。

```powershell
Copy-Item appsettings.Example.json appsettings.Local.json
```

64ビットODBCドライバーの場合は次を実行します。32ビットの場合は、32ビット版.NET SDKを使い、`x64` を `x86` に変更します。

```powershell
dotnet run -p:PlatformTarget=x64
```

## ドキュメント

- [操作ガイド](docs/user-guide.md) — サインオン、検索、インボイス登録、未入金台帳、入金消込、帳票出力
- [画面設計ガイド](docs/ui-design.md) — WebView2の共通レイアウトと操作ルール
