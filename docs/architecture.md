# AS400 データ閲覧の設計図

## 現行の構成

WindowsのWinFormsがWebView2の画面を開き、検索、ファイルの読み書き、印刷を処理します。画面は `www/index.html` と `www/viewer.js`、操作の受付は `Program.cs` です。業務データの正式な保存場所を決めるときは、次の表を参照します。

```mermaid
flowchart LR
    AS["AS400"] -->|ODBCで参照| App["AS400 データ閲覧"]
    Excel["得意先Excel"] -->|Excel移行JSON| App
    Book["住所録復元アプリ"] -->|住所録JSON| App
    App --> Customer["得意先情報"]
    App --> Destination["送付先住所録"]
    App --> Ledger["未入金台帳"]
    App --> Archive["緊急時用の控え"]
    Customer --> Backup["得意先・送付先ZIP"]
    Destination --> Backup
```

## 開発時に見る場所

画面表示とイベントは [HTML](../www/index.html)・[JavaScript](../www/viewer.js)・[CSS](../www/layout.css) を使います。JavaScriptが送る `action` を [Program.cs](../Program.cs) の `HandleMessage` で検索すると、C#の処理をたどれます。

| 画面・操作 | 主な `action` | C#の入口 | 読み書きするデータ |
|---|---|---|---|
| QN検索・受注残・発注残 | `order-lookup`、`search`、`purchase-lookup` | [受注検索](../Search/Orders.cs)、[発注検索](../Search/PurchaseOrders.cs) | AS400の受注残・発注残 |
| 売掛残・買掛残 | `receivables`、`payables` | [売掛検索](../Search/Receivables.cs)、[買掛検索](../Search/Payables.cs) | AS400の売上・仕入明細と得意先の請求情報 |
| 得意先・仕入先マスター | `customer-master`、`supplier-master` | [マスター取得](../Masters/Masters.cs) | AS400のマスターとローカル設定 |
| マスターの表示項目・印刷レイアウト | `master-columns-load`、`master-columns-save`、`master-print-layout-save` | [表示列](../Masters/MasterColumns.cs)、[印刷レイアウト](../Masters/MasterPrintLayout.cs) | AS400の列定義、`appsettings.Local.json` |
| 仕入先の生産コード | `supplier-code-save`、`supplier-production-audit` | [生産コード](../Masters/SupplierManufacturingCodes.cs)、[未登録コードの確認](../Masters/ProductionCodeAudit.cs) | AS400の生産コードとローカルの上書き設定 |
| 請求書業務の得意先情報・請求条件一覧 | `customer-profiles`、`customer-profile-save`、`billing-references-refresh` | [得意先情報](../Customers/CustomerProfiles.cs) | `customer-profiles.json`、AS400の参照値 |
| 送付先住所録の取込・編集 | `address-book-preview`、`address-book-add-new`、`address-book-edit`、`address-book-register` | [住所録の操作](../Customers/AddressBookPreview.cs)、[JSONの検証](../Customers/AddressBookImport.cs)、[差分判定](../Customers/AddressBookMerge.cs) | 住所録JSON v2、`invoice-address-book.json` |
| Excel移行の確認・保存 | `excel-migration-preview`、`excel-migration-save`、`excel-migration-add-postal` | [Excel移行プレビュー](../Customers/ExcelMigrationPreview.cs)、[保存処理](../Customers/ExcelMigrationSave.cs) | Excel移行JSON v1、`customer-profiles.json`、`invoice-address-book.json` |
| 五十音順得意先名一覧 | `customer-profiles`、`kana-print` | [一覧の印刷](../www/kana-print.js) | 保存済み得意先情報、AS400の参照値、WebView2の印刷レイアウト |
| 長3封筒のプレビュー・印刷 | `envelope-closing-days`、`envelope-candidates`、`invoice-orders`、`envelope-print` | [締め日と売上候補](../Customers/InvoiceEnvelopeCandidates.cs)、[封筒プレビュー](../www/envelope.js)、[印刷画面の起動](../Program.cs) | AS400の今回・次回請求高、締め日、確認用の売上明細、請求書送付先、WebView2の印刷設定 |
| 請求書PDFの送付準備 | `invoice-dispatch-pick`、`invoice-dispatch-signatures`、`invoice-dispatch-preview`、`invoice-dispatch-save`、`invoice-dispatch-draft`、`fax-use-scan` | [PDF選択とOutlook下書き](../Customers/InvoiceDispatch.cs)、[送付準備画面](../www/invoice-dispatch.js) | スキャン原稿、選択ページ、拠点の宛先・テンプレート、WebView2の送信者設定、Outlookのローカル署名 |
| 請求書の先行FAX用PDF | `fax-pick`、`fax-preview`、`fax-save` | [FAX送付状の画面](../www/fax.js)、[A4 1枚への配置と保存](../Customers/InvoiceFaxPdf.cs) | 得意先情報の複数FAX送付先（`FaxDestinations`）、選んだスキャンPDF、WebView2に保存する発信元、出力先PDF |
| 得意先・送付先のバックアップ | `customer-backup` | [ZIP出力](../Customers/CustomerDataBackup.cs) | 得意先情報と送付先住所録、出力先ZIP |
| 未入金台帳・インボイス登録・消込 | `ledger-load`、`ledger-save`、`invoice-sales-search`、`invoice-customer`、`invoice-register`、`invoice-product-save`、`ledger-settle`、`ledger-settle-preview`、`ledger-settle-undo`、`ledger-import-receipt-group`、`ledger-import-receipt-ungroup`、`ledger-receipts-print` | [台帳](../Ledger/Ledger.cs)、[客先候補](../Search/InvoiceCustomers.cs)、[インボイス登録](../Ledger/InvoiceRegistration.cs)、[入金消込](../Ledger/LedgerPayments.cs) | 売上明細の参照、`receivables-ledger.json` |
| 台帳一覧の明細編集・分割 | `ledger-edit`、`ledger-split` | [台帳明細の編集](../Ledger/LedgerEditing.cs) | 分割後の合計を検証し、`receivables-ledger.json` の元明細を置き換える |
| 未入金の月別集計・Excel出力 | `ledger-report`、`ledger-excel` | [月別集計](../Ledger/LedgerMonthlyReport.cs)、[Excel出力の受付](../Ledger/LedgerWorkbookActions.cs) | `receivables-ledger.json`、出力先Excel |
| 消費税申告用売上集計 | `tax-sales`、`tax-sales-export` | [期間集計とExcel出力](../Search/TaxSalesReport.cs) | 売掛残の明細と得意先マスターのTKGROP |
| 一部入金の控除・売り下げ照合 | `ledger-deduction-edit`、`ledger-deduction-match`、`ledger-deduction-unmatch` | [控除と照合](../Ledger/LedgerDeductions.cs) | 入金IDに紐づけた帳簿残と台帳内のマイナス明細を `receivables-ledger.json` で管理 |
| 長期未入金・出荷日の確認 | `ledger-aging-save`、`ledger-shipment-date` | [台帳の設定](../Ledger/LedgerPreferences.cs)、[Excel出力](../Ledger/LedgerWorkbook.cs) | `ledger-preferences.json`、`receivables-ledger.json` |
| 入金予定・ルール | `ledger-forecast`、`ledger-forecast-print`、`ledger-rules-save`、`ledger-forecast-date` | [入金予定](../Ledger/LedgerForecast.cs)、[台帳の設定](../Ledger/LedgerPreferences.cs) | ローカル台帳の残額、手入力予定日、`ledger-preferences.json` |
| 未入金メール用テキスト | `invoice-mail-preview`、`invoice-mail-copy` | [メール用テキスト](../Ledger/InvoiceMail.cs) | 保存済みの未入金台帳で得意先・選択明細を検証し、本文をプレビューしてクリップボードにコピー |
| 金（Au）仕入の月次報告 | `gold-purchases`、`gold-copy`、`gold-mail-accounts`、`gold-mail-draft` | [月次集計](../Search/GoldPurchaseReport.cs) | 買掛残の納入日・品目番号・数量・単価、仕入先マスター、従来版Outlookの下書き |
| 客先納期別の受注残 | `order-delivery-report` | [受注残の客先納期集計](../Search/OrderDeliveryReport.cs) | 受注残の設定列 `CustomerDeliveryDate` があれば優先し、未設定なら `DeliveryDate` |
| 環境移行・業務データの自動バックアップ | `environment-export`、`environment-import`、`startup-archive-refresh` | [環境移行](../Archives/EnvironmentTransfer.cs) | 移行用JSON、`business-backups`、既存のローカル保存ファイル |
| 得意先・仕入先マスターの控え | `startup-archive-refresh` | [マスターの控え](../Archives/StartupMasters.cs) | DSNと対象列の設定で識別するローカルJSON |
| 緊急時用の控え | `startup-archive-refresh`、`receivable-archive-save`、`receivable-archive-search` | [起動時とオフライン切替](../Archives/StartupArchives.cs)、[控えの保存と検索](../Archives/ReceivableArchive.cs) | AS400、種類別のSQLite |
| サインオンの保存解除 | `forget-sign-in` | [資格情報の保存と解除](../Connection/SavedSignIn.cs) | Windows資格情報マネージャー |

## 項目の出典と更新場所

| 確認したい情報 | 画面の入口 | 取得・更新する場所 |
|---|---|---|
| 受注・発注・売上・仕入の明細 | QN検索・受注残・発注残・売掛残・買掛残 | AS400を参照。オフライン表示では取得日時・保存期間のある控えを参照 |
| AS400の社名・締め日・入金予定 | 請求書業務 → 送付先・請求設定 → 得意先情報 | AS400から更新。得意先情報の参照欄で確認 |
| 実際の締め日・入金予定、支払条件、請求区分・送付方法 | 請求書業務 → 送付先・請求設定 → 得意先情報 | 得意先の詳細で手入力する。AS400の登録値と別項目で保存 |
| 請求書メールの宛先・ひな形 | 請求書業務 → 送付先・請求設定 → 得意先情報 | Excel移行で保存した設定を詳細から参照 |
| 工場や営業所の住所・宛名・敬称 | 請求書業務 → 取り込み・バックアップ → 送付先住所録 | 得意先情報の「請求書の送付先」からも、同じ送付先を編集。専用コード、または既存のUUID一致で表示 |
| インボイス、帳簿残、入金消込 | 未入金台帳 | インボイス登録・入金消込・台帳一覧で業務に応じて操作。AS400への転記は手元で行う |

AS400の登録値とExcel由来の支払条件が異なるときは、詳細でそれぞれの値を確認し、取り決めを確認した値を「実際の締め日」「実際の入金予定」に入力します。実際の締め日が空欄の得意先を確認するには、一覧で参照先を「実際の締め日」、締め日を「未設定」にします。

## 識別と取込

- AS400への照会では半角カナを含む元の2文字コードを使います。住所録の会社と送付先は別々のUUIDで識別し、1社に複数の送付先を持てます。
- `CE0001` などは送付先を選ぶための表示番号です。QA・QB・QGは共通コードで、`QB0001` のように会社を区別します。注文の宛先を決めるときは、その取引の内容と送付先を照合します。
- 住所録JSON v2はプレビューで照合してから「新規だけ追加」で保存します。専用コードが得意先情報と一致しても、住所録側で新規なら追加します。既存UUIDと同じ内容はスキップし、変更や表示番号の衝突は「要確認」に回します。元のJSONは選択時だけ読み込みます。
- Excel移行JSON v1は得意先情報の空欄を補います。請求一覧の送付方法は照合用です。共通コード・複数候補・既存値との差分はプレビューで確認します。Excelの宛先は照合結果を確認して選択すると、新しい郵送先として追加できます。

## 保存と復元

| データ | 保存場所 | 保護する方法 |
|---|---|---|
| 得意先情報・請求書メール設定 | `%LOCALAPPDATA%\As400DataViewer\customer-profiles.json` | 「送付先住所録」の「バックアップを保存」 |
| 送付先住所録 | `%LOCALAPPDATA%\As400DataViewer\invoice-address-book.json` | 得意先情報と同じZIP。復元手順は [マスター一覧の操作と設定](master-lists.md) |
| 未入金台帳 | `%LOCALAPPDATA%\As400DataViewer\receivables-ledger.json` | 別ファイルとして退避。アプリの保存時は直前のファイルを `.bak` に保持 |
| 受注・発注・売掛・買掛の控え | `%LOCALAPPDATA%\As400DataViewer\*-archive.sqlite3` | AS400から再取得。取得した期間のオフライン検索に使う |
| 接続設定、サインオン | `appsettings.Local.json`、Windows資格情報マネージャー | 接続設定は利用環境ごとに管理。認証情報は [サインオンガイド](sign-in.md) |

## 請求書の封筒印刷

封筒の一括印刷は、**締め日と請求高で候補を確認 → 得意先ごとに送付先を印刷リストへ追加 → 全件プレビュー・印刷**の流れです。次回請求高（TKSEI5）がゼロ以外なら次回分を優先し、次回がゼロまたは空欄なら今回請求高（TKSEI4）を使います。候補外も全件表示から手動で選べます。海外非表示の判定にはAS400の直接輸出（TKGROP = G）、QG、得意先情報の国内・海外区分を使います。印刷リストは画面内で締め日を切り替えても保持し、送付先UUIDごとに1通にまとめます。注文・QNの明細は売上期間を指定したときの補足情報です。

## 文書の更新

- ボタン名や作業順を変えたときは [操作ガイド](user-guide.md) と、該当する個別ガイドを同じPRで更新します。
- 項目の出典、保存先、取込の優先順位を変えたときは、この設計図と取込・復元の手順を同じPRで更新します。画面の共通ルールは [画面設計ガイド](ui-design.md) に置きます。
- 画面の入口は [README](../README.md) からたどれるようにします。サンプルに使う会社名・住所・メールは架空データにします。

締日処理の「QN確認」は、確認済みのまとめ請求先だけ `InvoiceGroups` によって `SRX1800` のキーと結びます。初期値は A0 → `TKA ` です。取得したメンバーコードと請求先コードを売上照会に渡します。締日がある有効な請求先に紐づく構成員は、締日にかかわらず候補一覧から除外します。最後に選んだAS400締日はWebView2のローカル設定に保存します。

拠点ごとの固定宛先は得意先情報の `InvoiceSites` に保存する。郵送先は住所録の送付先UUIDを参照し、FAXとメールは拠点の設定として保存する。締日処理の請求高は得意先単位で、拠点は利用者が選ぶ。

請求書の送付方法は得意先情報の `InvoiceDeliveryMethods` または拠点の `InvoiceSites.Methods` に保存する。得意先の設定がない場合は既存の請求方法の郵送・メール・Bill Oneを使う。拠点の送付方法は拠点単位で登録する。宛先の登録状況は、対象に選んだ送付方法のボタンの案内に使う。
