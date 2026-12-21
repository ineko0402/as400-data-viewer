# AS400 データ閲覧

WindowsでAS400の受注・発注・売掛・買掛を検索するアプリです。未入金台帳、得意先・仕入先マスター、請求書の送付先も管理できます。AS400への接続にはODBCのユーザーDSNを使います。

## 起動

.NET 8 SDKとWebView2 Runtimeを用意し、Excelで接続できるWindowsユーザーでこのフォルダーを開きます。初回は次のコマンドで設定例から `appsettings.Local.json` を作り、DSN、スキーマ、テーブル、各列の値を実際の設定に置き換えます。このファイルはGitの除外対象です。

```powershell
Copy-Item appsettings.Example.json appsettings.Local.json
```

64ビットODBCドライバーの場合は次を実行します。32ビットの場合は、32ビット版.NET SDKを使い、`x64` を `x86` に変更します。

```powershell
dotnet run -p:PlatformTarget=x64
```

## ガイド

| 知りたいこと | 参照先 |
|---|---|
| 画面の開き方、検索・台帳・緊急時の操作 | [操作ガイド](docs/user-guide.md) |
| 得意先情報、送付先住所録、移行、バックアップ | [マスター一覧の操作と設定](docs/master-lists.md) |
| 接続時の認証とサインオン保存 | [サインオン情報の保存と解除](docs/sign-in.md) |
| データの出典、更新場所、保存先 | [アプリ設計図](docs/architecture.md) |
| 画面を追加・変更するときの共通ルール | [画面設計ガイド](docs/ui-design.md) |
