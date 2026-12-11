# as400-data-viewer

AS400 データ閲覧

WindowsでAS400の受注残を検索する試作です。WinForms上のWebView2に結果を表示し、ODBCのユーザーDSNで接続します。

## 起動

.NET 8 SDKとWebView2 Runtimeを用意し、Excelで接続できるWindowsユーザーでこのフォルダーを開きます。次のコマンドで設定例から `appsettings.Local.json` を作り、DSN、スキーマ、テーブル、各列の値を実際の設定に置き換えます。このファイルはGitの除外対象です。

```powershell
Copy-Item appsettings.Example.json appsettings.Local.json
```

64ビットODBCドライバーの場合は次を実行します。32ビットの場合は、32ビット版.NET SDKを使い、`x64` を `x86` に変更します。

```powershell
dotnet run -p:PlatformTarget=x64
```

## AS400へのサインオン

検索時にODBCが認証エラー（SQLSTATE `28000`）を返すと、アプリにサインオン画面が開きます。IBM iのユーザーIDとパスワードを入力すると、同じ検索を1回やり直します。成功した入力はアプリの実行中だけ再利用します。設定ファイルへの追記は不要です。

## 検索と出力

- QNは完全一致です。客先コードは仕様番号の先頭2文字です。両方を指定すると両条件を満たす行が対象になります。
- 一度に最大100件を表示します。該当件数が上限を超えた場合、QNや客先コードで条件を絞り込めます。Accessの受注年による絞り込みは適用していません。
- 一覧の列見出しは日本語です。Accessの変換対象だった6つの日付列は `yyyy-MM-dd` で表示し、0は空欄にします。
- CSVとPDFは画面に表示された行を保存します。CSVはUTF-8 BOM付きです。先頭ゼロを保持したい列は、ExcelのCSV取り込みで列の型を文字列に指定します。
