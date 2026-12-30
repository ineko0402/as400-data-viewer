const orderForm = document.querySelector('#orders');
const purchaseOrderForm = document.querySelector('#purchase-orders');
const lookupForm = document.querySelector('#order-lookup');
const supplierTabs = document.querySelector('#supplier-tabs');
let supplierTab = 'list';
const supplierCodeEdit = document.querySelector('#supplier-code-edit');
const supplierCodeTarget = document.querySelector('#supplier-code-target');
const supplierPrintSettings = document.querySelector('#supplier-print-settings');
const supplierPrintCount = document.querySelector('#supplier-print-count');
const supplierPrintSave = document.querySelector('#supplier-print-save');
const supplierAuditRefresh = document.querySelector('#supplier-audit-refresh');
let printExclusions = new Set();
let supplierPrintDirty = false;
let editingSupplier = '';
const masterColumns = document.querySelector('#master-columns');
const masterColumnsToggle = document.querySelector('#master-columns-toggle');
const masterColumnsForm = masterColumns.querySelector('form');
const masterColumnsLoad = document.querySelector('#master-columns-load');
const masterColumnsSave = document.querySelector('#master-columns-save');
const masterColumnsSource = document.querySelector('#master-columns-source');
const masterColumnList = masterColumns.querySelector('.master-column-list');
let masterColumnsLoaded = false;
const masterFilter = document.querySelector('#master-filter');
const masterSearchTools = document.querySelector('#master-search-tools');
const masterQuery = document.querySelector('#master-query');
const masterPrint = document.querySelector('#master-print');
const masterPrintLayout = document.querySelector('#master-print-layout');
const masterPrintLayoutToggle = document.querySelector('#master-print-layout-toggle');
const masterPrintForm = masterPrintLayout.querySelector('form');
const masterPrintPreview = document.querySelector('#master-print-preview');
const masterPrintPages = document.querySelector('#master-print-pages');
const masterPaper = document.querySelector('#master-paper');
let masterTerm = '';
const receivableForm = document.querySelector('#receivables');
const archiveForm = document.querySelector('#receivable-archive-search');
const archiveTabs = document.querySelector('#archive-tabs');
let archiveKind = 'receivables';
const archiveDateLabels = { receivables: '売上日', payables: '納入日', orders: '受注日', purchases: '納期' };
const archiveTools = document.querySelector('#receivable-archive-tools');
const archiveSnapshot = document.querySelector('#receivable-archive-snapshot');
const archiveEstimate = document.querySelector('#receivable-archive-estimate');
let existingArchive = false;
const invoiceSearchForm = document.querySelector('#invoice-sales-search');
const invoiceNavigation = document.querySelector('#invoice-navigation');
const invoiceParty = document.querySelector('#invoice-party');
const invoicePrev = document.querySelector('#invoice-prev');
const invoiceNext = document.querySelector('#invoice-next');
const invoiceOverseas = document.querySelector('#invoice-overseas');
const invoiceUnregistered = document.querySelector('#invoice-unregistered');
const payableForm = document.querySelector('#payables');
const navigation = document.querySelector('#view');
const drawer = document.querySelector('#drawer-toggle');
const sidebar = document.querySelector('#sidebar');
const overlay = document.querySelector('#drawer-overlay');
const lookupTabs = document.querySelector('#lookup-tabs');
let lookupTab = 'sales';
const tabs = [...document.querySelectorAll('#ledger-tabs [role=tab]')];
const resultPanel = document.querySelector('#result-panel');
const filters = document.querySelector('#filter-chips');
const results = document.querySelector('.results');
const ledgerCustomer = document.querySelector('#ledger-customer');
const cards = document.querySelector('#ledger-cards');
const sortStates = {
  customers: { label: 'コード', direction: 1 },
  suppliers: { label: '仕入先コード', direction: 1 },
  productionAudit: { label: '生産コード', direction: 1 },
  orders: { label: '受注日', direction: -1 },
  orderLookup: { label: '', direction: 1 },
  purchaseOrders: { label: '発注日', direction: -1 },
  purchaseLookup: { label: '発注日', direction: -1 },
  receivables: { label: '', direction: 1 },
  receivableArchive: { label: '売上日', direction: -1 },
  invoiceRegistration: { label: '', direction: 1 },
  payables: { label: '注文書番号', direction: 1 },
  ledger: { label: 'invoice', direction: 1 }
};
let currentView = 'orderLookup';
const detailSearchHeaders = new Map();
const stableDetailSearchActions = new Set(['search', 'order-lookup', 'purchase-lookup', 'receivables', 'payables']);
let currentTab = 'list';
let displayedQuery = null;
let ordinaryRows = null;
let busyNow = false;
let tableRequestPending = false;
let suggestionRequestPending = '';
const partySuggestions = {};
let suggestionTimer;
const suggestionInputs = [...document.querySelectorAll('[data-party-suggest]'), ledgerCustomer];
const balances = document.querySelector('#balances');
const balanceLabels = ['得意先名', '前月末売掛残', '前回請求', '前々回請求', '前々々回以前'];
const invoiceForm = document.querySelector('#invoice-form');
const invoicePreview = document.querySelector('#invoice-preview');
let selectedSales = [];
const controls = document.querySelectorAll('button');
const pdfButton = document.querySelector('[data-action=pdf]');
const pdfLabel = pdfButton.firstChild;

function labelMasterPdf(master) {
  pdfLabel.textContent = master ? '一覧表出力 ' : 'PDF ';
  pdfButton.setAttribute('aria-label', master ? '一覧表出力' : 'PDF保存');
  pdfButton.title = master ? '一覧表出力（PDF）' : 'PDF保存';
}
const status = document.querySelector('#status');
const summary = document.querySelector('#summary');
const head = document.querySelector('#detail-table thead');
const body = document.querySelector('#detail-table tbody');
const ledgerImport = document.querySelector('#ledger-import');
const ledgerImportOpen = document.querySelector('#ledger-import-open');
const ledgerImportReview = document.querySelector('#ledger-import-review');
const ledgerImportError = document.querySelector('#ledger-import-error');
const ledgerText = document.querySelector('#ledger-text');
const ledgerSave = document.querySelector('#ledger-save');
const ledgerTools = document.querySelector('#ledger-tools');
const ledgerEditTools = document.querySelector('#ledger-edit-tools');
const ledgerEditMode = document.querySelector('#ledger-edit-mode');
const ledgerEditOpen = document.querySelector('#ledger-edit-open');
const ledgerSplitOpen = document.querySelector('#ledger-split-open');
const ledgerEditor = document.querySelector('#ledger-editor');
const ledgerEditorForm = document.querySelector('#ledger-editor-form');
const ledgerEditorParts = document.querySelector('#ledger-editor-parts');
const ledgerEditorError = document.querySelector('#ledger-editor-error');
const ledgerEditorTotal = document.querySelector('#ledger-editor-total');
const ledgerEditorSave = document.querySelector('#ledger-editor-save');
const ledgerEditorAdd = document.querySelector('#ledger-editor-add');
const ledgerEditorOriginal = document.querySelector('#ledger-editor-original');
let ledgerEditing = false;
let ledgerEditIndex = null;
let ledgerSplit = false;
let ledgerEditPending = false;
const ledgerReport = document.querySelector('#ledger-report');
const settlement = document.querySelector('#settlement');
const settlementTotal = document.querySelector('#settlement-total');
const receiptResult = document.querySelector('#receipt-result');
const pageTitle = document.querySelector('h1');
let displayedLedgerRows = [];
const ledgerOrder = new Intl.Collator('ja-JP', { numeric: true });
let ledgerData = null;
let settling = false;
const selectedLedger = new Set();
let ledgerPreviewReady = false;
const host = window.chrome.webview;
const offlineArchiveNotice = document.querySelector('#offline-archive-notice');
const archiveReconnect = document.querySelector('#archive-reconnect');
let offlineArchiveMode = false;
const purchaseDateField = purchaseOrderForm.elements.dateField;
let onlinePurchaseDateField = purchaseDateField.value;
let hasRows = false;

function setBusy(busy) {
  busyNow = busy;
  ledgerCustomer.disabled = busy;
  masterQuery.disabled = busy;
  masterColumnsForm.elements.filter.disabled = busy || !masterColumnsLoaded;
  for (const input of masterColumnList.querySelectorAll('input')) input.disabled = busy || input.hasAttribute('data-fixed');
  supplierCodeEdit.elements.code.disabled = busy;
  for (const field of body.querySelectorAll('.supplier-print-exclusion')) field.disabled = busy;
  for (const button of body.querySelectorAll('.supplier-code-button')) button.disabled = busy;
  ledgerText.disabled = busy;
  for (const input of document.querySelectorAll('.invoice-select input, #invoice-form input')) input.disabled = busy;
  for (const button of controls) {
    const masterPrintAction = ordinaryRows?.master && ['pdf', 'print'].includes(button.dataset.action);
    const forecastPrint = button.dataset.action === 'print' && currentView === 'ledger' && currentTab === 'forecast';
    const exportDisabled = Boolean(button.dataset.action) && (masterPrintAction
      ? !ordinaryRows.printRows?.length : forecastPrint ? !body.querySelector('.forecast-count') : !hasRows);
    button.disabled = busy || exportDisabled || (button === ledgerSave && !ledgerPreviewReady) ||
      (button.id === 'ledger-receipts-print' && !document.querySelector('#ledger-receipts-results table'));
  }
  for (const input of body.querySelectorAll('.ledger-edit-select input')) input.disabled = busy || !ledgerData?.editable?.[Number(input.value)];
  for (const input of ledgerEditorParts.querySelectorAll('input, button')) input.disabled = busy;
  refreshLedgerEditControls();
  if (ledgerEditor.open) updateLedgerEditorTotal();
  refreshExcelPostalButton();
  masterColumnsSave.disabled = busy || !masterColumnsLoaded;
  supplierPrintSave.disabled = busy || !supplierPrintDirty;
  masterPrintPreview.disabled = busy || !ordinaryRows?.printRows?.length;
  for (const field of masterPrintForm.querySelectorAll('input')) field.disabled = busy;
  invoicePrev.disabled = busy || invoiceParty.selectedIndex <= 0;
  invoiceNext.disabled = busy || invoiceParty.selectedIndex >= invoiceParty.options.length - 1;
  for (const field of invoiceSearchForm.querySelectorAll('input, select')) field.disabled = busy;
  invoiceForm.querySelector('button').disabled = busy || selectedSales.length === 0;
  for (const input of settlement.querySelectorAll('input, select')) input.disabled = busy;
  for (const input of body.querySelectorAll('.payment-select input')) {
    input.disabled = busy || !ledgerData?.selectable[Number(input.value)];
  }
  for (const button of head.querySelectorAll('button')) button.disabled = busy;
  if (typeof refreshLedgerVoucherControls === 'function') refreshLedgerVoucherControls();
  for (const button of document.querySelectorAll('[data-action]')) {
    if (settling) button.disabled = true;
  }
}

function makeRow(tag, values) {
  const row = document.createElement('tr');
  for (const value of values) {
    const cell = document.createElement(tag);
    if (tag === 'th') cell.scope = 'col';
    cell.textContent = value;
    row.append(cell);
  }
  return row;
}

function setDetailHeaders(row) {
  const stable = ['orderLookup', 'orders', 'purchaseOrders', 'receivables', 'payables', 'ledger'].includes(currentView)
    && (currentView !== 'ledger' || ['list', 'settle'].includes(currentTab));
  const table = head.closest('table');
  table.classList.toggle('stable-detail-columns', stable);
  if (stable) {
    let width = 0;
    for (const cell of row.cells) {
      const label = cell.textContent.trim();
      const size = cell.matches('.payment-select, .ledger-edit-select') ? 4 :
        /仕様番号|注文書番号|品名|型名|客先名|仕入先名|備考|摘要|ひも付けたQN/.test(label) ? 12 :
        /金額|単価|帳簿|外貨|消込額|未入金/.test(label) ? 10 :
        /コード|状態|区分|単位/.test(label) ? 6 : 8;
      width += size;
      cell.style.setProperty('--detail-column', size + 'rem');
    }
    table.style.setProperty('--detail-table-width', width + 'rem');
  }
  head.replaceChildren(row);
}

function enableRowClick(row, control) {
  row.classList.add('clickable-detail-row');
  row.addEventListener('click', event => {
    if (busyNow || control.disabled || event.target.closest('button, input, a, label, select, textarea, summary') ||
        window.getSelection()?.type === 'Range') return;
    control.focus({ preventScroll: true });
    control.click();
  });
}

function showTableMessage(message, error = false) {
  const row = makeRow('td', [message]);
  row.className = error ? 'table-message is-error' : 'table-message';
  row.cells[0].colSpan = head.rows[0]?.cells.length || 1;
  row.cells[0].setAttribute('role', error ? 'alert' : 'status');
  body.replaceChildren(row);
}

function resetResults() {
  clearLedgerReceiptsPrint();
  hasRows = false;
  status.textContent = '';
  ledgerData = null;
  ledgerEditing = false;
  ledgerEditIndex = null;
  ordinaryRows = null;
  displayedQuery = null;
  filters.replaceChildren();
  results.scrollTop = 0;
  cards.hidden = true;
  displayedLedgerRows = [];
  selectedLedger.clear();
  settlement.hidden = true;
  document.querySelector('#ledger-voucher-panel').hidden = true;
  ledgerTools.hidden = true;
  document.querySelector('#ledger-forecast-tools').hidden = true;
  document.querySelector('#ledger-aging-open').hidden = true;
  receiptResult.hidden = true;
  document.querySelector('#ledger-receipts').hidden = true;
  document.body.classList.remove('monthly-report', 'master-print-mode', 'detail-print-paginated');
  document.querySelector('#detail-print-pages').replaceChildren();
  masterPaper.textContent = '';
  masterPrintLayoutToggle.hidden = true;
  masterPrintLayout.close();
  labelMasterPdf(false);
  pageTitle.textContent = navigation.querySelector('[aria-current]').textContent;
  selectedSales = [];
  invoiceForm.hidden = true;
  invoiceNavigation.hidden = true;
  invoicePreview.textContent = '';
  head.closest('table').classList.remove('stable-detail-columns');
  head.replaceChildren();
  body.replaceChildren();
  balances.hidden = true;
  ledgerPreviewReady = false;
  summary.textContent = '';
}

const numericColumn = /数量|単価|金額|[（(]円|USD|明細数|発信周波数|受注残数|レート/;
function activeSortState() {
  if (currentView === 'suppliers' && supplierTab === 'audit') return sortStates.productionAudit;
  if (currentView === 'ledger' && currentTab === 'invoice') return sortStates.invoiceRegistration;
  return sortStates[currentView === 'orderLookup' && lookupTab === 'purchases' ? 'purchaseLookup' : currentView];
}

function compareRows(left, right, headers) {
  const state = activeSortState();
  const index = headers.indexOf(state.label);
  if (index < 0) return 0;
  const a = left[index];
  const b = right[index];
  if (!a || !b) return Number(!a) - Number(!b);
  if (ordinaryRows?.master && ['コード', '仕入先コード'].includes(state.label)) {
    return state.direction * compareMasterCodes(a, b);
  }
  const numeric = numericColumn.test(state.label) && Number.isFinite(Number(a)) && Number.isFinite(Number(b));
  return state.direction * (numeric ? Number(a) - Number(b) : ledgerOrder.compare(a, b));
}

function compareMasterCodes(a, b) {
  function key(code) {
    return code.length < 2 ? code :
      code[0] + (/[ｱ-ﾝ]/.test(code[1]) ? '0' : '1') + code.slice(1);
  }
  const left = key(a);
  const right = key(b);
  return left < right ? -1 : left > right ? 1 : 0;
}

function addSortHeaders(row, labels, onSort) {
  const state = activeSortState();
  for (const [index, label] of labels.entries()) {
    const cell = row.cells[index];
    const button = document.createElement('button');
    button.type = 'button';
    const active = state.label === label;
    button.textContent = label;
    button.dataset.sortArrow = active ? state.direction === 1 ? '▲' : '▼' : '↕';
    button.setAttribute('aria-label', label + 'を' + (active && state.direction === 1 ? '降順' : '昇順') + 'に並べ替え');
    if (active) cell.setAttribute('aria-sort', state.direction === 1 ? 'ascending' : 'descending');
    button.onclick = () => {
      const direction = state.label === label ? -state.direction : 1;
      state.label = label;
      state.direction = direction;
      onSort();
      results.scrollTop = 0;
      const newButton = [...head.querySelectorAll('button')].find(item => item.textContent === label);
      newButton?.focus({ preventScroll: true });
    };
    cell.replaceChildren(button);
  }
}

function sortOrdinaryTable(labels) {
  const rows = [...body.querySelectorAll('tr[data-index]')].sort((a, b) => compareRows(
    ordinaryRows.rows[Number(a.dataset.index)], ordinaryRows.rows[Number(b.dataset.index)], labels));
  body.append(...rows);
  const offset = Number(Boolean(ordinaryRows.invoice));
  const headers = head.rows[0];
  for (const cell of headers.cells) cell.removeAttribute('aria-sort');
  const activeIndex = labels.indexOf(activeSortState().label);
  if (activeIndex >= 0) headers.cells[activeIndex + offset].setAttribute('aria-sort',
    activeSortState().direction === 1 ? 'ascending' : 'descending');
  for (const [index, label] of labels.entries()) {
    const button = headers.cells[index + offset].querySelector('button');
    const {label: active, direction} = activeSortState();
    button.dataset.sortArrow = active === label ? direction === 1 ? '▲' : '▼' : '↕';
    button.setAttribute('aria-label', label + 'を' + (active === label && direction === 1 ? '降順' : '昇順') + 'に並べ替え');
  }
}

function renderFilterChips() {
  filters.replaceChildren();
  function appendChip(value, clear) {
    if (!value) return;
    const chip = document.createElement('button');
    chip.type = 'button';
    chip.textContent = value + ' ×';
    chip.setAttribute('aria-label', '検索条件「' + value + '」を解除');
    chip.onclick = () => { if (!busyNow) clear(); };
    filters.append(chip);
  }
  if (ledgerData && !ledgerData.preview) appendChip(ledgerCustomer.value.trim(), () => {
    ledgerCustomer.value = '';
    delete ledgerCustomer.dataset.selectedCode;
    selectedLedger.clear();
    ledgerEditIndex = null;
    renderLedgerDetails();
    ledgerCustomer.focus();
  });
  if (ordinaryRows?.master) appendChip(masterTerm, () => {
    masterQuery.value = '';
    masterFilter.requestSubmit();
    masterQuery.focus();
  });
  if (displayedQuery) {
    const configurations = {
      orders: [orderForm, ['customerTerm']],
      purchaseOrders: [purchaseOrderForm, ['supplierTerm', 'purchaseNumber']],
      orderLookup: [lookupForm, lookupTab === 'purchases' ? ['purchaseNumber'] : ['qn', 'orderNumber']],
      receivables: [receivableForm, ['qn', 'customerTerm']],
      receivableArchive: [archiveForm, ['qn', 'archiveCustomer', 'archiveNumber']],
      invoiceRegistration: [invoiceSearchForm, ['qn', 'customerTerm']],
      payables: [payableForm, ['supplierTerm']]
    };
    const [form, keys] = configurations[currentView === 'ledger' && currentTab === 'invoice' ? 'invoiceRegistration' : currentView];
    for (const key of keys) appendChip(displayedQuery[key], () => {
      for (const name of Object.keys(displayedQuery)) {
        if (form.elements.namedItem(name)) form.elements[name].value = displayedQuery[name];
      }
      updatePeriodMinimum(form);
      const partyInput = form.querySelector('[data-party-suggest]');
      const partyTerm = partyInput ? partyInput.name + 'Term' : '';
      if (partyInput) {
        partyInput.value = displayedQuery[partyTerm];
        partyInput.dataset.selectedCode = displayedQuery[partyInput.name];
      }
      const inputFor = name => name === partyTerm ? partyInput : form.elements[name];
      const field = inputFor(key);
      field.value = '';
      if (key === partyTerm) delete field.dataset.selectedCode;
      if (![receivableForm, invoiceSearchForm, payableForm, archiveForm].includes(form) &&
          !displayedQuery.start && !displayedQuery.end && keys.every(name => !inputFor(name).value)) {
        resetResults();
        showTableMessage(orderPrompt());
        setBusy(false);
      } else form.requestSubmit();
      field.focus();
    });
    if (form === purchaseOrderForm && (displayedQuery.start || displayedQuery.end)) {
      const { start, end, dateField, purchaseNumber, supplier } = form.elements;
      const label = [...dateField.options].find(option => option.value === displayedQuery.dateField)?.textContent;
      const period = [displayedQuery.start || '', displayedQuery.end || ''].join(' ～ ');
      appendChip(label + ' ' + period, () => {
        dateField.value = displayedQuery.dateField;
        purchaseNumber.value = displayedQuery.purchaseNumber;
        supplier.value = displayedQuery.supplierTerm;
        supplier.dataset.selectedCode = displayedQuery.supplier;
        start.value = '';
        end.value = '';
        updatePeriodMinimum(form);
        if (purchaseNumber.value || supplier.value) form.requestSubmit();
        else {
          resetResults();
          showTableMessage(orderPrompt());
          setBusy(false);
        }
        start.focus();
      });
    }

  }
}

function dateText(date) {
  return [date.getFullYear(), date.getMonth() + 1, date.getDate()]
    .map(value => String(value).padStart(2, '0')).join('-');
}

function updatePeriodMinimum(form) {
  const { start, end } = form.elements;
  if (start && end) end.min = start.value > start.min ? start.value : start.min;
}

const today = new Date();
settlement.elements.date.value = dateText(today);
ledgerReport.elements.month.value = dateText(new Date(today.getFullYear(), today.getMonth() - 1, 1)).slice(0, 7);
const monthStart = dateText(new Date(today.getFullYear(), today.getMonth(), 1));
const monthEnd = dateText(new Date(today.getFullYear(), today.getMonth() + 1, 0));
for (const form of [purchaseOrderForm, receivableForm, invoiceSearchForm, payableForm]) {
  form.elements.start.value = monthStart;
  form.elements.end.value = monthEnd;
  updatePeriodMinimum(form);
  form.elements.start.addEventListener('input', () => updatePeriodMinimum(form));
}

function setDrawer(open) {
  sidebar.classList.toggle('open', open);
  overlay.hidden = !open;
  drawer.setAttribute('aria-expanded', String(open));
  drawer.setAttribute('aria-label', open ? 'メニューを閉じる' : 'メニューを開く');
  if (open) navigation.querySelector('[aria-current]').focus();
}
drawer.addEventListener('click', () => setDrawer(drawer.getAttribute('aria-expanded') === 'false'));
overlay.addEventListener('click', () => { setDrawer(false); drawer.focus(); });
document.addEventListener('keydown', event => {
  if (event.key === 'Escape' && !overlay.hidden) { setDrawer(false); drawer.focus(); }
});
matchMedia('(max-width:720px)').addEventListener('change', () => setDrawer(false));

const billingWorkspace = document.querySelector('#billing-workspace');
const billingTabs = document.querySelector('#billing-tabs');
const billingPages = [];

function openBillingPage(page) {
  const workspace = document.querySelector('main.workspace');
  const current = billingPages.at(-1);
  const returnFocus = document.activeElement;
  const tab = document.getElementById(billingTabs.querySelector('[aria-selected=true]').getAttribute('aria-controls'));
  if (current) {
    current.scroll = workspace.scrollTop;
    current.page.hidden = true;
  }
  billingPages.push({ page, returnFocus, scroll: 0 });
  tab.append(page);
  page.hidden = false;
  workspace.scrollTop = 0;
  const heading = page.querySelector('h2');
  heading.tabIndex = -1;
  if (current) heading.focus({ preventScroll: true });
}

function closeBillingPage(page, restoreFocus = true) {
  if (billingPages.at(-1)?.page !== page) return;
  const { returnFocus } = billingPages.pop();
  page.hidden = true;
  page.dispatchEvent(new Event('close'));
  const previous = billingPages.at(-1);
  if (previous) previous.page.hidden = false;
  document.querySelector('main.workspace').scrollTop = previous?.scroll ?? 0;
  if (restoreFocus && returnFocus instanceof HTMLElement && returnFocus.getClientRects().length)
    returnFocus.focus({ preventScroll: true });
}

function leaveBillingPages() {
  while (billingPages.length) closeBillingPage(billingPages.at(-1).page, false);
}

const billingReferenceStatus = document.querySelector('#billing-reference-status');
let billingReferencesPending = false;

function selectBillingTab(selected) {
  leaveBillingPages();
  for (const tab of billingTabs.querySelectorAll('[role=tab]')) {
    const active = tab === selected;
    tab.setAttribute('aria-selected', String(active));
    tab.tabIndex = active ? 0 : -1;
    document.getElementById(tab.getAttribute('aria-controls')).hidden = !active;
  }
  const entry = {
    'billing-targets-tab': '#envelope-batch-open',
    'billing-settings-tab': '#customer-profiles-open',
    'billing-import-tab': '#address-book-preview-open'
  };
  document.querySelector(entry[selected.id]).click();
}

document.querySelector('#billing-reference-refresh').addEventListener('click', () => {
  billingReferencesPending = true;
  billingReferenceStatus.textContent = 'AS400の得意先情報を読み込み中…';
  setBusy(true);
  host.postMessage({ action: 'billing-references-refresh' });
});

for (const tab of billingTabs.querySelectorAll('[role=tab]'))
  tab.addEventListener('click', () => {
    if (tab.getAttribute('aria-selected') !== 'true') selectBillingTab(tab);
  });
bindTabKeys(billingTabs);

for (const button of navigation.querySelectorAll('button')) {
  button.addEventListener('click', () => {
    if (!canLeaveSupplierPrint()) return;
    if (currentView === 'billing') leaveBillingPages();
    currentView = button.dataset.view;
    resultPanel.dataset.view = currentView;
    for (const item of navigation.querySelectorAll('button')) item.removeAttribute('aria-current');
    button.setAttribute('aria-current', 'page');
    setDrawer(false);
    if (matchMedia('(max-width:720px)').matches) drawer.focus();

    const sales = currentView === 'receivables';
    const archive = currentView === 'receivableArchive';
    const purchases = currentView === 'payables';
    const ledger = currentView === 'ledger';
    const billing = currentView === 'billing';
    billingWorkspace.hidden = !billing;
    const taxSales = currentView === 'taxSales';
    document.querySelector('#tax-sales-workspace').hidden = !taxSales;
    resultPanel.hidden = billing || taxSales;
    const master = ['customers', 'suppliers'].includes(currentView);
    supplierTabs.hidden = currentView !== 'suppliers';
    masterSearchTools.hidden = !master;
    customerMasterRefresh.hidden = currentView !== 'customers';
    resetMasterColumns(!master);
    supplierCodeEdit.hidden = true;
    supplierPrintSettings.hidden = true;
    supplierAuditRefresh.hidden = true;
    supplierPrintDirty = false;
    masterTerm = '';
    masterQuery.value = '';
    orderForm.hidden = currentView !== "orders";
    purchaseOrderForm.hidden = currentView !== "purchaseOrders";
    lookupForm.hidden = currentView !== "orderLookup";
    receivableForm.hidden = !sales;
    archiveTools.hidden = !archive;
    archiveTabs.hidden = !archive;
    archiveForm.hidden = true;
    archiveEstimate.textContent = '';
    archiveSnapshot.textContent = '';
    invoiceSearchForm.hidden = true;
    payableForm.hidden = !purchases;
    lookupTabs.hidden = currentView !== 'orderLookup';
    document.querySelector('#ledger-tabs').hidden = !ledger;
    ledgerCustomer.value = '';
    delete ledgerCustomer.dataset.selectedCode;
    if (ledger) {
      selectLedgerTab('list');
      return;
    }
    settling = false;
    ledgerImportOpen.hidden = true;
    ledgerImportReview.hidden = true;
    resultPanel.removeAttribute('role');
    resultPanel.setAttribute('aria-labelledby', 'page-title');
    if (currentView === 'orderLookup') {
      selectLookupTab(lookupTab, false);
      return;
    }
    resetResults();
    if (billing) {
      setBusy(false);
      selectBillingTab(document.querySelector('#billing-targets-tab'));
      return;
    }
    if (taxSales) {
      setBusy(false);
      refreshTaxSalesControls();
      return;
    }
    if (archive) {
      selectArchiveTab(archiveKind);
      return;
    }
    if (currentView === 'suppliers') {
      selectSupplierTab('list');
      return;
    }
    if (master) {
      search({ action: 'customer-master' });
      return;
    }
    showTableMessage(purchases ? '納入日の期間を指定してください。' :
      sales ? '売上日の期間を指定してください。' : orderPrompt());
    setBusy(false);
  });
}

function selectLedgerTab(tab) {
  currentTab = tab;
  settling = tab === 'settle';
  document.querySelector('#ledger-receipts').hidden = true;
  ledgerImportOpen.hidden = tab !== 'list';
  ledgerImportReview.hidden = true;
  ledgerReport.hidden = tab !== 'report';
  invoiceSearchForm.hidden = tab !== 'invoice';
  resultPanel.setAttribute('role', 'tabpanel');
  for (const button of tabs) {
    const active = button.dataset.tab === tab;
    button.setAttribute('aria-selected', String(active));
    button.tabIndex = active ? 0 : -1;
    if (active) resultPanel.setAttribute('aria-labelledby', button.id);
  }
  if (tab === 'invoice') {
    resetResults();
    showTableMessage('インボイスに登録する売上明細を検索してください。');
    setBusy(false);
  } else if (tab === 'forecast') {
    search({ action: 'ledger-forecast' });
  } else if (tab === 'report') {
    search({ action: 'ledger-report', month: ledgerReport.elements.month.value + '-01' });
    ledgerTools.hidden = false;
    ledgerCustomer.parentElement.hidden = true;
  } else {
    search({ action: 'ledger-load' });
  }
}
for (const tab of tabs) tab.addEventListener('click', () => selectLedgerTab(tab.dataset.tab));
function bindTabKeys(tablist) {
  const buttons = [...tablist.querySelectorAll('[role=tab]')];
  tablist.addEventListener('keydown', event => {
    if (!['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key) || busyNow) return;
    event.preventDefault();
    const index = buttons.indexOf(event.target);
    const next = event.key === 'Home' ? 0 : event.key === 'End' ? buttons.length - 1 :
      (index + (event.key === 'ArrowRight' ? 1 : -1) + buttons.length) % buttons.length;
    buttons[next].focus();
    buttons[next].click();
  });
}

bindTabKeys(document.querySelector('#ledger-tabs'));
bindTabKeys(lookupTabs);
bindTabKeys(supplierTabs);

function selectSupplierTab(tab) {
  supplierTab = tab;
  const audit = tab === 'audit';
  masterSearchTools.hidden = audit;
  resetMasterColumns(tab !== 'list');
  supplierCodeEdit.hidden = true;
  supplierAuditRefresh.hidden = !audit;
  supplierPrintSettings.hidden = true;
  supplierPrintDirty = false;
  if (!audit) masterQuery.value = masterTerm;
  resultPanel.setAttribute('role', 'tabpanel');
  for (const button of supplierTabs.querySelectorAll('[role=tab]')) {
    const active = button.dataset.tab === tab;
    button.setAttribute('aria-selected', String(active));
    button.tabIndex = active ? 0 : -1;
    if (active) resultPanel.setAttribute('aria-labelledby', button.id);
  }
  search({ action: audit ? 'supplier-production-audit' : 'supplier-master' });
}

for (const button of supplierTabs.querySelectorAll('[role=tab]')) {
  button.addEventListener('click', () => {
    if (button.dataset.tab !== supplierTab && canLeaveSupplierPrint()) selectSupplierTab(button.dataset.tab);
  });
}


function selectLookupTab(tab, searchAgain = true) {
  lookupTab = tab;
  const purchases = tab === 'purchases';
  const { qn, orderNumber, purchaseNumber } = lookupForm.elements;
  if (searchAgain && purchases && !purchaseNumber.value.trim()) purchaseNumber.value = qn.value.trim();
  for (const [input, active] of [[qn, !purchases], [orderNumber, !purchases],
    [purchaseNumber, purchases]]) {
    input.disabled = !active;
    input.parentElement.hidden = !active;
  }
  resultPanel.setAttribute('role', 'tabpanel');
  for (const button of lookupTabs.querySelectorAll('[role=tab]')) {
    const active = button.dataset.tab === tab;
    button.setAttribute('aria-selected', String(active));
    button.tabIndex = active ? 0 : -1;
    if (active) resultPanel.setAttribute('aria-labelledby', button.id);
  }
  resetResults();
  const headers = detailSearchHeaders.get(purchases ? 'orderLookup:purchase-lookup' : 'orderLookup:order-lookup');
  if (headers) setDetailHeaders(makeRow('th', headers));
  showTableMessage(orderPrompt());
  setBusy(false);
  if (searchAgain && (purchases ? purchaseNumber : qn).value.trim()) lookupForm.requestSubmit();
}

for (const button of lookupTabs.querySelectorAll('[role=tab]')) {
  button.addEventListener('click', () => {
    if (button.dataset.tab !== lookupTab) selectLookupTab(button.dataset.tab);
  });
}

function search(message) {
  resetResults();
  const previousHeaders = detailSearchHeaders.get(currentView + ':' + message.action);
  if (previousHeaders) setDetailHeaders(makeRow('th', previousHeaders));
  if (['search', 'order-lookup', 'purchase-lookup', 'receivables', 'invoice-sales-search', 'payables', 'receivable-archive-search'].includes(message.action)) displayedQuery = message;
  if (stableDetailSearchActions.has(message.action)) {
    renderFilterChips();
    summary.textContent = [message.start, message.end].filter(Boolean).join(' ～ ');
  }
  tableRequestPending = true;
  showTableMessage((message.action.startsWith('ledger-') || message.action.endsWith('-master')) ? '読み込み中…' : '検索中…');
  setBusy(true);
  host.postMessage(message);
}

function normalizeCustomerTerm(value) {
  return value.trim().normalize('NFKC').toLocaleLowerCase('ja-JP');
}

function partyQuery(input) {
  const term = input.value.trim();
  const exact = partySuggestions[input.name]?.filter(([code]) =>
    normalizeCustomerTerm(code) === normalizeCustomerTerm(term)) ?? [];
  return { [input.name]: input.dataset.selectedCode || (exact.length === 1 ? exact[0][0] : ''),
    [input.name + 'Term']: term };
}

function ledgerCustomerOptions(data) {
  const options = new Map();
  function add(code, name) {
    const key = normalizeCustomerTerm(code + ': ' + name);
    if (code || name) options.set(key, [code, name]);
  }
  if (currentTab === 'paid') {
    for (const receipt of data.receipts ?? []) add(receipt.code, receipt.customer);
  } else {
    for (const [name, code] of data.rows) add(code, name);
  }
  return [...options.values()];
}

function matchesLedgerCustomer(code, name, query) {
  if (ledgerCustomer.hasAttribute('data-selected-code')) {
    const selected = normalizeCustomerTerm(ledgerCustomer.dataset.selectedCode);
    if (selected && !['qa', 'qb', 'qg'].includes(selected)) return normalizeCustomerTerm(code) === selected;
    return normalizeCustomerTerm(code + ': ' + name) === query;
  }
  return normalizeCustomerTerm(code).includes(query) || normalizeCustomerTerm(name).includes(query);
}

function showSuggestions(input) {
  const menu = input.parentElement.querySelector('.customer-options');
  menu.replaceChildren();
  input.removeAttribute('aria-activedescendant');
  const term = normalizeCustomerTerm(input.value);
  const source = input === ledgerCustomer ? partySuggestions.ledger : partySuggestions[input.name];
  const items = term && document.activeElement === input && !input.hasAttribute('data-selected-code')
    ? (source ?? []).filter(([code, name]) =>
      normalizeCustomerTerm(code).startsWith(term) || normalizeCustomerTerm(name).includes(term))
      .sort(([left], [right]) => Number(normalizeCustomerTerm(right) === term) -
        Number(normalizeCustomerTerm(left) === term)).slice(0, 8)
    : [];
  for (const [index, [code, name]] of items.entries()) {
    const option = document.createElement('div');
    option.id = menu.id + '-' + index;
    option.setAttribute('role', 'option');
    option.setAttribute('aria-selected', 'false');
    option.textContent = code + ': ' + name;
    option.onmousedown = event => event.preventDefault();
    option.onclick = () => {
      input.value = option.textContent;
      input.dataset.selectedCode = code;
      input.focus();
      showSuggestions(input);
      if (input === ledgerCustomer) filterLedgerCustomer();
    };
    menu.append(option);
  }
  menu.hidden = items.length === 0;
  if (items.length > 0) {
    const label = input.parentElement.getBoundingClientRect();
    menu.style.top = Math.ceil((input.form ?? input).getBoundingClientRect().bottom - label.top + 3) + 'px';
  }
  input.setAttribute('aria-expanded', String(!menu.hidden));
}

window.addEventListener('resize', () => {
  const input = document.activeElement;
  if (suggestionInputs.includes(input) && input.getAttribute('aria-expanded') === 'true') showSuggestions(input);
});

for (const [index, input] of suggestionInputs.entries()) {
  const menu = document.createElement('div');
  menu.id = 'customer-options-' + index;
  menu.className = 'customer-options';
  menu.hidden = true;
  menu.setAttribute('role', 'listbox');
  menu.setAttribute('aria-label', input.name === 'supplier' ? '仕入先の候補' : '得意先の候補');
  input.parentElement.classList.add('customer-lookup');
  input.parentElement.append(menu);
  input.setAttribute('aria-label', input.parentElement.firstChild.textContent.trim());
  input.setAttribute('role', 'combobox');
  input.setAttribute('aria-autocomplete', 'list');
  input.setAttribute('aria-controls', menu.id);
  input.setAttribute('aria-expanded', 'false');

  function scheduleSuggestions() {
    clearTimeout(suggestionTimer);
    showSuggestions(input);
    if (input === ledgerCustomer || offlineArchiveMode || partySuggestions[input.name] || !input.value.trim()) return;
    suggestionTimer = setTimeout(() => {
      if (busyNow || document.activeElement !== input || !input.value.trim()) return;
      suggestionRequestPending = input.name;
      setBusy(true);
      host.postMessage({ action: input.name + '-suggestions' });
    }, 220);
  }
  input.addEventListener('input', event => {
    delete input.dataset.selectedCode;
    if (!event.isComposing) scheduleSuggestions();
  });
  input.addEventListener('compositionend', scheduleSuggestions);
  input.addEventListener('focus', scheduleSuggestions);
  input.addEventListener('blur', () => {
    menu.hidden = true;
    input.setAttribute('aria-expanded', 'false');
    input.removeAttribute('aria-activedescendant');
  });
  input.addEventListener('keydown', event => {
    if (event.isComposing || menu.hidden) return;
    const options = [...menu.children];
    const active = options.findIndex(option => option.id === input.getAttribute('aria-activedescendant'));
    if (event.key === 'Escape') {
      event.preventDefault();
      menu.hidden = true;
      input.setAttribute('aria-expanded', 'false');
      input.removeAttribute('aria-activedescendant');
    } else if (event.key === 'Enter' && active >= 0) {
      event.preventDefault();
      options[active].click();
    } else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      const next = event.key === 'ArrowDown' ? (active + 1) % options.length :
        active <= 0 ? options.length - 1 : active - 1;
      for (const [i, option] of options.entries()) option.setAttribute('aria-selected', String(i === next));
      input.setAttribute('aria-activedescendant', options[next].id);
      options[next].scrollIntoView({ block: 'nearest' });
    }
  });
}

document.querySelector('#forget-sign-in').addEventListener('click', () => {
  if (!window.confirm('Windowsに保存したAS400サインオン情報を削除しますか？')) return;
  setBusy(true);
  host.postMessage({ action: 'forget-sign-in' });
});

function orderPrompt() {
  if (currentView === 'purchaseOrders') return '仕入先コード、仕入先名、発注番号、期間のいずれかを入力してください。';
  if (currentView !== 'orderLookup') return '客先名か客先コードを入力してください。';
  return lookupTab === 'purchases' ? '発注番号を入力してください。' : 'QNか注文書番号を入力してください。';
}

for (const [form, action] of [[orderForm, 'search'], [lookupForm, 'order-lookup'], [purchaseOrderForm, 'purchase-lookup']]) {
  form.addEventListener('submit', event => {
    event.preventDefault();
    if (busyNow) return;
    const values = Object.fromEntries([...new FormData(form)].map(([key, value]) => [key, value.trim()]));
    const lookupAction = form === lookupForm && lookupTab === 'purchases' ? 'purchase-lookup' : action;
    const party = form.querySelector('[data-party-suggest]');
    search({ action: lookupAction, ...values, ...(party ? partyQuery(party) : {}) });
  });
}

for (const [form, action] of [[receivableForm, 'receivables'], [invoiceSearchForm, 'invoice-sales-search']]) {
  const { start, end, customer, qn } = form.elements;
  form.querySelector('.clear-sales-search').addEventListener('click', () => {
    for (const field of [start, end, customer, qn]) field.value = '';
    updatePeriodMinimum(form);
    delete customer.dataset.selectedCode;
    showSuggestions(customer);
    resetResults();
    showTableMessage(form === invoiceSearchForm ? 'インボイスに登録する売上明細を検索してください。'
      : '売上日の期間を指定してください。');
    setBusy(false);
    start.focus();
  });
  form.addEventListener('submit', event => {
    event.preventDefault();
    if (busyNow) return;
    const query = { action, ...partyQuery(customer), start: start.value, end: end.value, qn: qn.value.trim() };
    if (form === invoiceSearchForm) {
      if (!confirmInvoiceChange()) return;
      query.overseasOnly = invoiceOverseas.checked;
      query.unregisteredOnly = invoiceUnregistered.checked;
    }
    search(query);
  });
}

function confirmInvoiceChange() {
  const dirty = selectedSales.length || ['number', 'shipment', 'freight', 'freightYen'].some(key => invoiceForm.elements[key].value)
    || [...body.querySelectorAll('.invoice-dollars')].some(input => input.value);
  return invoiceForm.hidden || !dirty || window.confirm('入力中のインボイスを破棄して表示を切り替えますか？');
}

function moveInvoiceCustomer(index) {
  const choice = invoiceParty.options[index];
  if (busyNow || !choice || !confirmInvoiceChange()) {
    invoiceParty.value = ordinaryRows?.customerCode ?? '';
    return;
  }
  displayedQuery.customer = choice.value;
  displayedQuery.customerTerm = choice.text;
  tableRequestPending = true;
  setBusy(true);
  host.postMessage({ action: 'invoice-customer', code: choice.value });
}

invoicePrev.onclick = () => moveInvoiceCustomer(invoiceParty.selectedIndex - 1);
invoiceNext.onclick = () => moveInvoiceCustomer(invoiceParty.selectedIndex + 1);
invoiceParty.onchange = () => moveInvoiceCustomer(invoiceParty.selectedIndex);
invoiceSearchForm.addEventListener('input', event => {
  if (event.target !== invoiceParty) invoiceNavigation.hidden = true;
});
for (const filter of [invoiceOverseas, invoiceUnregistered]) {
  filter.onchange = () => {
    if (!ordinaryRows?.invoice) return;
    if (!confirmInvoiceChange()) {
      filter.checked = !filter.checked;
      invoiceNavigation.hidden = false;
      return;
    }
    resetResults();
    if (invoiceSearchForm.checkValidity()) invoiceSearchForm.requestSubmit();
    else showTableMessage('売上日の期間を指定してください。');
  };
}

function displayInvoiceCustomer(data) {
  const options = data.invoiceCustomers.map(([code, name]) => new Option([code, name].filter(Boolean).join(': '), code));
  invoiceParty.replaceChildren(...options);
  invoiceParty.value = data.customerCode;
  const { start, end, qn } = invoiceSearchForm.elements;
  invoiceNavigation.hidden = options.length === 0 || start.value !== displayedQuery.start ||
    end.value !== displayedQuery.end || qn.value.trim() !== displayedQuery.qn;
  const position = invoiceParty.selectedIndex + 1;
  document.querySelector('#invoice-position').textContent = position + ' / ' + options.length + '社';
  const customer = invoiceSearchForm.elements.customer;
  if (position && displayedQuery.customerTerm) {
    customer.value = invoiceParty.selectedOptions[0].text;
    customer.dataset.selectedCode = data.customerCode;
    displayedQuery.customer = data.customerCode;
    displayedQuery.customerTerm = customer.value;
  }
  if (data.invoiceSaved && !position) {
    customer.value = '';
    delete customer.dataset.selectedCode;
    displayedQuery.customer = displayedQuery.customerTerm = '';
  }
  selectedSales = [];
  invoicePreview.textContent = '';
  results.scrollTop = 0;
  for (const key of ['number', 'shipment', 'freight', 'freightYen']) invoiceForm.elements[key].value = '';
}

function selectArchiveTab(kind) {
  archiveKind = kind;
  sortStates.receivableArchive = { label: archiveDateLabels[kind], direction: -1 };
  const suppliers = kind === 'payables' || kind === 'purchases';
  document.querySelector('#archive-party-label').textContent = suppliers ? '仕入先コード・仕入先名' : '得意先コード・客先名';
  document.querySelector('#archive-number-label').textContent = kind === 'purchases' ? '発注番号' : '注文番号';
  archiveForm.reset();
  archiveForm.hidden = true;
  archiveSnapshot.textContent = '';
  archiveEstimate.textContent = '';
  resultPanel.setAttribute('role', 'tabpanel');
  for (const button of archiveTabs.querySelectorAll('button')) {
    const active = button.dataset.tab === kind;
    button.setAttribute('aria-selected', String(active));
    button.tabIndex = active ? 0 : -1;
    if (active) resultPanel.setAttribute('aria-labelledby', button.id);
  }
  resetResults();
  showTableMessage('保存済みの控えを確認しています。');
  setBusy(true);
  host.postMessage({ action: 'receivable-archive-info', archiveKind });
}

for (const button of archiveTabs.querySelectorAll('button')) {
  button.addEventListener('click', () => {
    if (!busyNow && button.dataset.tab !== archiveKind) selectArchiveTab(button.dataset.tab);
  });
}
bindTabKeys(archiveTabs);

archiveForm.elements.start.addEventListener('input', () => updatePeriodMinimum(archiveForm));
archiveForm.addEventListener('submit', event => {
  event.preventDefault();
  if (!busyNow) search({ action: 'receivable-archive-search', archiveKind, ...Object.fromEntries(new FormData(archiveForm)) });
});

document.querySelector('#estimate-receivable-archive').addEventListener('click', () => {
  if (busyNow) return;
  archiveEstimate.textContent = '';
  status.textContent = 'AS400で件数と容量を調べています…';
  setBusy(true);
  host.postMessage({ action: 'receivable-archive-estimate', archiveKind });
});

document.querySelector('#save-receivable-archive').addEventListener('click', () => {
  if (busyNow) return;
  if (existingArchive && !window.confirm('このタブの保存済みデータを、現在の3カ月分に入れ替えますか？')) return;
  status.textContent = 'AS400から明細を取得しています…';
  setBusy(true);
  host.postMessage({ action: 'receivable-archive-save', archiveKind });
});

function archiveSize(bytes) {
  return bytes >= 1024 * 1024 ? (bytes / (1024 * 1024)).toFixed(1) + ' MiB' : Math.ceil(bytes / 1024) + ' KiB';
}

document.querySelector('#payables-clear-period').addEventListener('click', () => {
  payableForm.elements.start.value = '';
  payableForm.elements.end.value = '';
  updatePeriodMinimum(payableForm);
  resetResults();
  showTableMessage('納入日の期間を指定してください。');
  setBusy(false);
  payableForm.elements.start.focus();
});

payableForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow) return;
  const { supplier, start, end } = payableForm.elements;
  search({ action: 'payables', ...partyQuery(supplier), start: start.value, end: end.value });
});

function canLeaveSupplierPrint() {
  return !supplierPrintDirty || window.confirm('保存していない印刷対象の変更を破棄しますか？');
}

function updateSupplierPrintCount() {
  const excluded = ordinaryRows.rows.filter(row => printExclusions.has(row[0])).length;
  supplierPrintCount.textContent = '印刷対象 ' + integerFormat.format(ordinaryRows.rows.length - excluded) +
    '件 ／ 対象外 ' + integerFormat.format(excluded) + '件';
  const saved = ordinaryRows.printExcluded ?? [];
  supplierPrintDirty = saved.length !== printExclusions.size || saved.some(code => !printExclusions.has(code));
  supplierPrintSave.disabled = busyNow || !supplierPrintDirty;
}

function renderMasterRows() {
  const term = masterTerm.normalize('NFKC').toLocaleLowerCase('ja-JP');
  const fragment = document.createDocumentFragment();
  let matches = 0;
  for (const [index, values] of ordinaryRows.rows.entries()) {
    if (term && !values.slice(0, 2).some(value =>
      value.normalize('NFKC').toLocaleLowerCase('ja-JP').includes(term))) continue;
    const row = makeRow('td', values);
    row.dataset.index = index;
    if (ordinaryRows.supplierMaster && supplierTab === 'print') {
      const checkbox = document.createElement('input');
      checkbox.type = 'checkbox';
      checkbox.className = 'supplier-print-exclusion';
      checkbox.checked = printExclusions.has(values[0]);
      checkbox.setAttribute('aria-label', values[0] + ' ' + values[1] + 'を印刷対象外にする');
      checkbox.addEventListener('change', () => {
        if (checkbox.checked) printExclusions.add(values[0]);
        else printExclusions.delete(values[0]);
        updateSupplierPrintCount();
      });
      row.insertCell().append(checkbox);
    } else if (ordinaryRows.supplierMaster) {
      const edit = document.createElement('button');
      edit.type = 'button';
      edit.className = 'supplier-code-button';
      edit.textContent = values[2] || '編集';
      edit.setAttribute('aria-label', values[0] + ' ' + values[1] + 'の生産コードを編集');
      edit.onclick = () => {
        editingSupplier = values[0];
        supplierCodeTarget.textContent = values[0] + ' ' + values[1];
        supplierCodeEdit.elements.code.value = values[2];
        supplierCodeEdit.hidden = false;
        supplierCodeEdit.elements.code.focus();
      };
      row.cells[2].replaceChildren(edit);
    }
    fragment.append(row);
    matches++;
  }
  body.replaceChildren(fragment);
  sortOrdinaryTable(ordinaryRows.headers);
  hasRows = matches > 0 && !(ordinaryRows.supplierMaster && supplierTab === 'print');
  if (matches === 0) showTableMessage('該当する明細がありません。');
  summary.textContent = integerFormat.format(matches) + '件';
  renderFilterChips();
}

function savedMasterPrintLayout(data) {
  return { fontSize: data.printFontSize, groups: data.printGroups, rowHeight: data.printRowHeight,
    codeWidth: data.printCodeWidth, nameWidth: data.printNameWidth, detailWidth: data.printDetailWidth };
}

function draftMasterPrintLayout() {
  return Object.fromEntries([...masterPrintForm.querySelectorAll('input')]
    .map(field => [field.name, field.valueAsNumber]));
}

function masterPrintGroupWidth({ codeWidth, nameWidth, detailWidth }) {
  return codeWidth + nameWidth + detailWidth;
}

function masterPrintCapacity({ rowHeight, groups }) {
  // Reserve room for the title and repeated column headers on each A4 page.
  return (Math.floor(178 / rowHeight) - 1) * groups;
}

function updateMasterPrintPages() {
  const layout = draftMasterPrintLayout();
  const width = masterPrintGroupWidth(layout) * layout.groups + (layout.groups - 1) * 1.6;
  const error = width > 281.00001 ? '横幅がA4横の印刷可能幅（281 mm）を超えています。列幅か組数を減らしてください。' : '';
  masterPrintForm.elements.nameWidth.setCustomValidity(error);
  if (!masterPrintForm.checkValidity()) {
    masterPrintPages.textContent = error;
    return;
  }
  const count = ordinaryRows.printRows.length;
  const pages = Math.ceil(count / masterPrintCapacity(layout));
  const textMayClip = layout.rowHeight * 72 / 25.4 < layout.fontSize + 1;
  masterPrintPages.textContent = count === 0 ? '印刷対象がありません。' : 'A4横 ' + pages + 'ページ' +
    (textMayClip ? ' ／ 行の高さが小さいため、文字が切れる場合があります。' : '');
}

function makeMasterPrintRow(tag, values) {
  const row = makeRow(tag, values);
  for (const cell of row.cells) {
    const content = document.createElement('span');
    content.textContent = cell.textContent;
    cell.replaceChildren(content);
  }
  return row;
}

function renderMasterPrint(target, data, layout) {
  const { fontSize, groups, rowHeight, codeWidth, nameWidth, detailWidth } = layout;
  const { printRows } = data;
  const capacity = masterPrintCapacity(layout);
  const pages = document.createDocumentFragment();
  target.style.setProperty('--master-columns', groups);
  target.style.setProperty('--master-font-size', fontSize + 'pt');
  target.style.setProperty('--master-row-height', rowHeight + 'mm');
  target.style.setProperty('--master-group-width', masterPrintGroupWidth(layout) + 'mm');
  const labels = data.supplierMaster ? ['コード', '仕入先名', '生産'] : data.headers.slice(0, 3);
  const now = new Date();
  const timeText = dateText(now).replaceAll('-', '/') + ' ' +
    new Intl.DateTimeFormat('ja-JP', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(now);
  for (let offset = 0; offset < printRows.length; offset += capacity) {
    const page = document.createElement('section');
    page.className = 'master-print-page';
    const heading = document.createElement('header');
    const title = document.createElement('h1');
    title.textContent = data.printTitle;
    const time = document.createElement('time');
    time.dateTime = now.toISOString();
    time.textContent = timeText;
    heading.append(title, time);
    const block = document.createElement('div');
    block.className = 'master-print-columns';
    const pageRows = printRows.slice(offset, offset + capacity);
    const perGroup = Math.ceil(pageRows.length / groups);
    for (let group = 0; group < groups; group++) {
      const groupRows = pageRows.slice(group * perGroup, (group + 1) * perGroup);
      if (!groupRows.length) break;
      const table = document.createElement('table');
      const columns = document.createElement('colgroup');
      for (const width of [codeWidth, nameWidth, detailWidth]) {
        const column = document.createElement('col');
        column.style.width = width + 'mm';
        columns.append(column);
      }
      table.append(columns);
      table.createTHead().append(makeMasterPrintRow('th', labels));
      const detail = table.createTBody();
      for (const [code, name, extra] of groupRows) {
        detail.append(makeMasterPrintRow('td', [code, data.supplierMaster || data.useFullName ? name : Array.from(name).slice(0, 20).join(''), extra]));
      }
      block.append(table);
    }
    page.append(heading, block);
    pages.append(page);
  }
  target.replaceChildren(pages);
}

function prepareMasterPrint(data, layout = savedMasterPrintLayout(data)) {
  renderMasterPrint(masterPrint, data, layout);
  masterPaper.textContent = '@media print { @page { size: A4 landscape; margin: 8mm; } }';
  document.body.classList.add('master-print-mode');
}

masterPrintForm.addEventListener('input', updateMasterPrintPages);
masterPrintPreview.addEventListener('click', () => {
  if (busyNow || !ordinaryRows?.printRows?.length || !masterPrintForm.reportValidity()) return;
  prepareMasterPrint(ordinaryRows, draftMasterPrintLayout());
  setBusy(true);
  status.textContent = '';
  host.postMessage({ action: 'print' });
});

masterPrintForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow || !ordinaryRows?.master) return;
  setBusy(true);
  masterSettingsStatus(masterPrintLayout, '保存中…');
  host.postMessage({ action: 'master-print-layout-save', masterType: currentView, ...draftMasterPrintLayout() });
});

function masterSettingsStatus(panel, message) {
  panel.querySelector('.master-settings-status').textContent = message;
}

for (const [button, panel] of [[masterColumnsToggle, masterColumns], [masterPrintLayoutToggle, masterPrintLayout]]) {
  button.addEventListener('click', () => {
    masterSettingsStatus(panel, '');
    if (panel === masterPrintLayout) loadSavedMasterPrintLayout(ordinaryRows);
    panel.showModal();
  });
  const cancel = () => panel === masterColumns ? resetMasterColumns(false) : panel.close();
  panel.querySelector('.master-settings-cancel').addEventListener('click', cancel);
  panel.addEventListener('cancel', event => {
    event.preventDefault();
    if (!busyNow) cancel();
  });
}

function loadSavedMasterPrintLayout(data) {
  for (const [name, value] of Object.entries(savedMasterPrintLayout(data))) {
    masterPrintForm.elements[name].value = value;
  }
  updateMasterPrintPages();
}

function resetMasterColumns(hidden) {
  masterColumnsToggle.hidden = hidden;
  masterColumns.close();
  masterColumnsLoaded = false;
  masterColumnsForm.reset();
  masterColumnsSource.hidden = true;
  masterColumnList.hidden = true;
  masterColumnList.replaceChildren();
}

function renderMasterColumns(data) {
  const configured = new Map(data.configuredColumns.map(({ field, label }) => [field, label]));
  const catalog = new Map(data.masterColumns.map(column => [column.field, column]));
  const fixed = new Map(data.fixedColumns.map(({ field, label }) => [field, label]));
  const ordered = new Set([...fixed.keys(), ...configured.keys(), ...catalog.keys()]);
  const fragment = document.createDocumentFragment();
  for (const field of ordered) {
    const { description = '', type = '' } = catalog.get(field) ?? {};
    const row = document.createElement('div');
    const choice = document.createElement('label');
    const check = document.createElement('input');
    check.type = 'checkbox';
    check.value = field;
    const fixedLabel = fixed.get(field);
    check.checked = fixed.has(field) || configured.has(field);
    if (fixed.has(field)) check.setAttribute('data-fixed', '');
    const info = document.createElement('span');
    info.textContent = fixed.has(field)
      ? [fixedLabel, field, '常に表示'].filter(Boolean).join(' / ')
      : [field, description, type].filter(Boolean).join(' / ');
    const label = document.createElement('input');
    label.type = 'text';
    label.value = configured.get(field) ?? (description || field);
    label.hidden = fixed.has(field) || !check.checked;
    label.setAttribute('aria-label', field + 'の表示名');
    check.addEventListener('change', () => { label.hidden = !check.checked; });
    row.dataset.search = normalizeCustomerTerm([info.textContent, description, label.value].join(' '));
    choice.append(check, info);
    row.append(choice, label);
    fragment.append(row);
  }
  masterColumnList.replaceChildren(fragment);
  masterColumnList.hidden = false;
  masterColumnsSource.textContent = data.table;
  masterColumnsSource.hidden = false;
  masterColumnsLoaded = true;
  masterColumnsForm.elements.filter.value = '';
}

masterColumnsForm.elements.filter.addEventListener('input', event => {
  const term = normalizeCustomerTerm(event.target.value);
  for (const row of masterColumnList.children) row.hidden = !row.dataset.search.includes(term);
});

masterColumnsLoad.addEventListener('click', () => {
  if (busyNow) return;
  masterSettingsStatus(masterColumns, 'AS400の項目を読み込み中…');
  setBusy(true);
  host.postMessage({ action: 'master-columns-load', masterType: currentView });
});

masterColumnsForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow || !masterColumnsLoaded) return;
  const columns = [...masterColumnList.querySelectorAll('input[type=checkbox]:checked:not([data-fixed])')]
    .map(check => ({ field: check.value, label: check.closest('label').nextElementSibling.value.trim() }));
  setBusy(true);
  masterSettingsStatus(masterColumns, '保存中…');
  host.postMessage({ action: 'master-columns-save', masterType: currentView, columns });
});

masterFilter.addEventListener('submit', event => {
  event.preventDefault();
  if (!ordinaryRows?.master) return;
  masterTerm = masterQuery.value.trim();
  results.scrollTop = 0;
  renderMasterRows();
  setBusy(false);
});

document.querySelector('#supplier-code-cancel').addEventListener('click', () => {
  supplierCodeEdit.hidden = true;
  masterQuery.focus();
});

supplierCodeEdit.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow) return;
  setBusy(true);
  host.postMessage({ action: 'supplier-code-save', supplier: editingSupplier, code: supplierCodeEdit.elements.code.value });
});

supplierPrintSave.addEventListener('click', () => {
  if (busyNow || !supplierPrintDirty) return;
  const excluded = [...new Set(ordinaryRows.rows.map(row => row[0]))].filter(code => printExclusions.has(code));
  setBusy(true);
  host.postMessage({ action: 'supplier-print-save', excluded });
});

supplierAuditRefresh.addEventListener('click', () => {
  if (!busyNow) search({ action: 'supplier-production-refresh' });
});

function updateInvoicePreview() {
  selectedSales = [];
  const months = new Map();
  for (const checkbox of body.querySelectorAll('.invoice-select input[type="checkbox"]:checked')) {
    const cell = checkbox.closest('td');
    const dollars = cell.parentElement.querySelector('.invoice-dollars').value;
    selectedSales.push({ index: Number(checkbox.value), dollars });
    const month = cell.dataset.month;
    const totals = months.get(month) ?? { book: 0, dollars: 0 };
    totals.book += Number(cell.dataset.book);
    totals.dollars += Number(dollars);
    if (!dollars) totals.pending = true;
    months.set(month, totals);
  }
  const freight = Number(invoiceForm.elements.freight.value);
  const lines = [...months].sort(([a], [b]) => a.localeCompare(b));
  if (lines.length) lines[0][1].dollars += freight;
  invoicePreview.textContent = lines.map(([month, totals]) =>
    month + '：' + totals.book.toLocaleString('ja-JP') + '円 ／ ' + (totals.pending ? 'USD未入力' : totals.dollars.toFixed(2) + ' USD')
  ).join('　');
  setBusy(false);
}

const payableQuantityFormat = new Intl.NumberFormat('ja-JP', { maximumFractionDigits: 12 });
const integerFormat = new Intl.NumberFormat('ja-JP', { maximumFractionDigits: 0 });
const twoDecimalFormat = new Intl.NumberFormat('ja-JP', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

const ledgerAmountFormats = [
  [3, integerFormat], [6, twoDecimalFormat], [9, integerFormat], [10, integerFormat], [13, integerFormat]
];

function formatNumberCells(row, values, columnFormats) {
  for (const [index, format] of columnFormats) {
    const value = values[index];
    if (value.trim() !== '' && Number.isFinite(Number(value))) {
      row.cells[index].textContent = format.format(Number(value));
    }
  }
}

function formatOrderAmount(value) {
  const match = /^([+-]?)([0-9]+)(?:\.([0-9]*))?$/.exec(value.trim());
  if (!match) return value;
  const [, sign, integer, fraction] = match;
  const decimals = fraction?.replace(/0+$/, '');
  return (sign === '-' ? '-' : '') + integerFormat.format(BigInt(integer)) + (decimals ? '.' + decimals : '');
}

function formatSalesRow(row, values) {
  formatNumberCells(row, values, [[2, integerFormat], [3, twoDecimalFormat], [8, integerFormat]]);
  row.cells[8].classList.add('amount');
}

function alignLedgerAmounts(row) {
  for (const [index] of ledgerAmountFormats) row.cells[index].classList.add('amount');
}

function addInvoiceSelection(row, sale, index) {
  const cell = document.createElement('td');
  cell.className = 'invoice-select';
  cell.dataset.month = sale[7].slice(0, 7);
  cell.dataset.book = sale[8];
  const checkbox = document.createElement('input');
  checkbox.type = 'checkbox';
  checkbox.value = index;
  checkbox.setAttribute('aria-label', 'QN ' + sale[0] + ' を選択');
  const dollars = document.createElement('input');
  dollars.type = 'number';
  dollars.step = '0.01';
  dollars.placeholder = '商品代金 USD';
  dollars.setAttribute('aria-label', 'QN ' + sale[0] + ' の商品代金 USD');
  checkbox.addEventListener('change', updateInvoicePreview);
  dollars.addEventListener('input', updateInvoicePreview);
  cell.append(checkbox);
  dollars.className = 'invoice-dollars';
  dollars.placeholder = '後で入力可';
  const amount = row.insertCell();
  amount.className = 'invoice-select';
  amount.append(dollars);
  row.prepend(cell);
}

invoiceForm.elements.freight.addEventListener('input', updateInvoicePreview);
invoiceForm.addEventListener('submit', event => {
  event.preventDefault();
  if (!selectedSales.length) return;
  for (const checkbox of body.querySelectorAll('.invoice-select input:checked')) {
    const input = checkbox.closest('tr').querySelector('.invoice-dollars');
    if (!input.reportValidity()) return;
  }
  if (selectedSales.some(line => line.dollars === '') &&
      !window.confirm('商品代金が空欄の明細があります。登録後に台帳一覧から入力しますか？')) {
    return;
  }
  const fields = Object.fromEntries(new FormData(invoiceForm));
  setBusy(true);
  host.postMessage({ action: 'invoice-register', ...fields, lines: selectedSales });
});

let manualSettlementMode = false;
settlement.elements.mode.addEventListener('change', () => {
  manualSettlementMode = true;
});

function refreshSettlementTotal() {
  const selected = [...selectedLedger].map(index => ledgerData.rows[index]);
  if (!selected.length) manualSettlementMode = false;
  if (!manualSettlementMode) {
    const yenOnly = selected.length > 0 && selected.every(row => row[6] !== '' && Number(row[6]) === 0);
    settlement.elements.mode.value = yenOnly ? 'jpy' : '';
  }
  invalidateLedgerVoucher();
  document.querySelector('#ledger-voucher-jump').disabled = !selected.length;
  const yen = selected.reduce((total, row) => total + Number(row[10]), 0);
  const dollars = selected.reduce((total, row) => total + Number(row[6]), 0);
  const hasDollars = selected.length > 0 && selected.every(row => row[6] !== '');
  settlementTotal.textContent = selected.length + '行 ／ 帳簿残 ' + integerFormat.format(yen) + '円' +
    (hasDollars ? ' ／ ' + twoDecimalFormat.format(dollars) + ' USD' : '') +
    (hasDollars && dollars !== 0 ? ' ／ レート ' + twoDecimalFormat.format(yen / dollars) : '');
  setBusy(false);
}

document.querySelector('#ledger-voucher-jump').addEventListener('click', () => {
  settlement.elements.mode.focus();
  document.querySelector('#ledger-voucher-panel').scrollIntoView({ block: 'nearest' });
});
document.querySelector('#ledger-selection-jump').addEventListener('click', () => {
  const target = body.querySelector('.payment-select input:checked') ??
    body.querySelector('.payment-select input:not(:disabled)') ?? results;
  target.focus();
  target.scrollIntoView({ block: 'nearest' });
});

function renderLedgerDetails() {
  const headers = makeRow('th', ledgerData.headers);
  alignLedgerAmounts(headers);
  addSortHeaders(headers, ledgerData.headers, renderLedgerDetails);
  if (settling || ledgerEditing) {
    const selection = makeRow('th', ['選択']).cells[0];
    selection.className = settling ? 'payment-select' : 'ledger-edit-select';
    headers.prepend(selection);
  }
  setDetailHeaders(headers);
  const query = ledgerCustomer.value.trim().normalize('NFKC').toLocaleLowerCase('ja-JP');
  const indices = ledgerData.rows.map((_, index) => index).filter(index => {
    if (ledgerData.preview) return true;
    const row = ledgerData.rows[index];
    return matchesLedgerCustomer(row[1], row[0], query);
  });
  indices.sort((a, b) => compareRows(ledgerData.rows[a], ledgerData.rows[b], ledgerData.headers));
  displayedLedgerRows = indices;

  const fragment = document.createDocumentFragment();
  for (const index of indices) {
    const values = ledgerData.rows[index];
    const row = makeRow('td', values);
    formatNumberCells(row, values, ledgerAmountFormats);
    alignLedgerAmounts(row);
    const pending = ledgerData.pendingProducts?.[index];
    if (pending && !ledgerData.preview) {
      if (currentTab === 'list') {
        row.cells[6].append(closingButton('USD未入力', () => openProductEditor(index, pending)));
      } else {
        row.cells[6].textContent = 'USD未入力';
      }
    }
    if (!ledgerData.preview && ['list', 'settle'].includes(currentTab)) {
      const level = currentTab === 'list' ? ledgerData.agingLevels?.[index] : 0;
      if (level) {
        row.classList.add('ledger-aged-' + level);
        row.title = `出荷日から${level === 2 ? ledgerData.aging.Orange : ledgerData.aging.Yellow}カ月以上`;
      }
      if (ledgerData.shipmentConflicts?.[index]) {
        const shipment = row.cells[5];
        const repair = closingButton(values[5] || '未登録', () => openLedgerDateEditor({
          index, date: values[5], description: [values[0], values[4]].join(' ／ '), shipment: true,
          version: ledgerData.version
        }));
        repair.title = '同じインボイスの出荷日が異なります。クリックして修正';
        repair.setAttribute('aria-label', repair.textContent + ' 同じインボイスの出荷日が異なります。修正');
        shipment.classList.add('ledger-shipment-conflict');
        shipment.replaceChildren(repair);
      }
    }
    if (settling) {
      const cell = document.createElement('td');
      cell.className = 'payment-select';
      const checkbox = document.createElement('input');
      checkbox.type = 'checkbox';
      checkbox.value = index;
      checkbox.checked = selectedLedger.has(index);
      checkbox.disabled = !ledgerData.selectable[index];
      checkbox.setAttribute('aria-label', values[0] + ' ' + values[4] + ' ' + values[2]);
      checkbox.addEventListener('change', () => {
        if (checkbox.checked) selectedLedger.add(index);
        else selectedLedger.delete(index);
        refreshSettlementTotal();
      });
      cell.append(checkbox);
      row.prepend(cell);
      enableRowClick(row, checkbox);
    }
    if (ledgerEditing) {
      const cell = row.insertCell(0);
      cell.className = 'ledger-edit-select';
      const choice = document.createElement('input');
      choice.type = 'radio';
      choice.name = 'ledger-edit-row';
      choice.value = index;
      choice.checked = ledgerEditIndex === index;
      choice.disabled = !ledgerData.editable[index];
      choice.setAttribute('aria-label', values[0] + ' ' + (values[4] || 'インボイス不明') + ' ' + values[2]);
      choice.addEventListener('change', () => {
        ledgerEditIndex = index;
        refreshLedgerEditControls();
      });
      cell.append(choice);
    }
    fragment.append(row);
  }
  body.replaceChildren(fragment);
  hasRows = indices.length > 0 && !ledgerData.preview;
  if (indices.length === 0) {
    showTableMessage(query ? '該当する明細がありません。' : '保存済みの台帳明細がありません。');
  }
  ledgerEditTools.hidden = currentTab !== 'list' || ledgerData.preview || !ledgerData.version ||
    !ledgerData.editable?.some(Boolean);
  settlement.hidden = !settling || !ledgerData.version;
  document.querySelector('#ledger-voucher-panel').hidden = settlement.hidden;
  ledgerCustomer.parentElement.hidden = ledgerData.preview;
  if (currentTab === 'paid') summary.textContent = '';
  document.querySelector('#ledger-aging-open').hidden = currentTab !== 'list' || ledgerData.preview;
  document.querySelector('#invoice-mail-open').hidden = currentTab !== 'list' || ledgerData.preview || !ledgerData.version;
  summary.textContent = indices.length.toLocaleString('ja-JP') + '件';
  renderFilterChips();
  renderLedgerReceipts();
  if (settling) refreshSettlementTotal();
  else setBusy(busyNow);
}

const ledgerReceipts = document.querySelector('#ledger-receipts');
const ledgerReceiptsMonth = document.querySelector('#ledger-receipts-month');
const ledgerReceiptsResults = document.querySelector('#ledger-receipts-results');
const ledgerReceiptsPrint = document.querySelector('#ledger-receipts-print');
const ledgerReceiptsPaper = document.querySelector('#ledger-receipts-paper');

function visibleLedgerReceipts() {
  const query = normalizeCustomerTerm(ledgerCustomer.value.trim());
  const month = ledgerReceiptsMonth.value;
  return (ledgerData?.receipts ?? []).filter(receipt => (!month || receipt.date.startsWith(month)) &&
    matchesLedgerCustomer(receipt.code, receipt.customer, query));
}

function renderLedgerReceipts() {
  ledgerReceipts.hidden = currentTab !== 'paid' || !ledgerData || ledgerData.preview;
  if (ledgerReceipts.hidden) return;
  const table = closingTable(['入金日・内訳', '得意先', 'インボイス', '売上月', '消込前の帳簿残（円）', '外貨（USD）', 'レート', '操作']);
  const days = new Map();
  for (const receipt of visibleLedgerReceipts()) {
    if (!days.has(receipt.date)) days.set(receipt.date, []);
    days.get(receipt.date).push(receipt);
  }
  table.tBodies[0].remove();
  for (const [date, entries] of days) {
    const body = table.createTBody();
    const identified = entries.filter(receipt => receipt.id);
    const imported = new Map();
    for (const receipt of entries.filter(receipt => !receipt.id)) {
      const name = ['', 'QA', 'QB', 'QG'].includes(receipt.code) ? receipt.customer : '';
      const key = JSON.stringify([receipt.code, name]);
      if (!imported.has(key)) imported.set(key, []);
      imported.get(key).push(receipt);
    }
    const amount = entries.reduce((sum, receipt) => sum + receipt.amountValue, 0);
    const knownUsd = entries.filter(receipt => receipt.usdValue != null);
    const dollars = knownUsd.reduce((sum, receipt) => sum + receipt.usdValue, 0);
    const summary = makeRow('td', [date + ' 日計', '', `入金 ${identified.length}件` +
      (imported.size ? ` ／ 取込分 ${imported.size}組` : ''), '', integerFormat.format(amount),
      knownUsd.length ? twoDecimalFormat.format(dollars) +
        (knownUsd.length < entries.length ? '（判明分）' : '') : '—', '', '']);
    summary.className = 'ledger-receipt-day-total';
    body.append(summary);

    let receiptNumber = 0;
    for (const receipt of identified) {
      const label = `入金 ${++receiptNumber}`;
      const row = makeRow('td', [label, [receipt.code, receipt.customer].filter(Boolean).join(' ／ '),
        receipt.invoices, '合計', receipt.amount, receipt.usd ?? '—', receipt.rate ?? '—', '']);
      const undo = closingButton(receipt.importedGroup ? 'まとめを削除' : '消込を取り消す', () => {
        const question = receipt.importedGroup
          ? `${receipt.date} の取込分（${receipt.customer} ／ ${receipt.invoices}）のまとめを削除しますか？`
          : `${receipt.date} の消込（${receipt.customer} ／ ${receipt.invoices}）を未入金に戻しますか？`;
        if (!window.confirm(question)) return;
        setBusy(true);
        host.postMessage({ action: receipt.importedGroup ? 'ledger-import-receipt-ungroup' : 'ledger-settle-undo',
          id: receipt.id, version: ledgerData.version });
      });
      undo.classList.add('danger-action');
      row.cells[7].append(undo);
      for (const deduction of receipt.deductions ?? []) {
        const detail = document.createElement('details');
        const status = deduction.matched ? '売り下げ照合済み' : '売り下げ待ち';
        detail.append(previewText('summary', `${deduction.invoice} ${status} ／ ${integerFormat.format(deduction.yen)} 円`));
        const foreign = deduction.usd == null ? '' : ` ／ ${twoDecimalFormat.format(deduction.usd)} USD`;
        detail.append(previewText('p', `元インボイス ${deduction.originalInvoice} ／ ${deduction.reason}${foreign}`));
        if (deduction.credit)
          detail.append(previewText('p', `売り下げ ${deduction.credit.invoice} ／ ${deduction.credit.date} ／ ${integerFormat.format(deduction.credit.yen)} 円`));
        if (deduction.matched) {
          detail.append(closingButton('照合を取り消す', () => {
            setBusy(true);
            host.postMessage({ action: 'ledger-deduction-unmatch', index: deduction.index, version: ledgerData.version });
          }));
        } else {
          detail.append(closingButton('円額を変更', () => openLedgerDeduction(deduction, false)),
            closingButton('売り下げと照合', () => openLedgerDeduction(deduction, true)));
        }
        row.cells[7].append(detail);
      }
      if (receipt.voucher) {
        const detail = document.createElement('details');
        detail.append(previewText('summary', '保存した伝票'));
        if (receipt.voucher.DepositUsd != null)
          detail.append(previewText('p', `着金 ${twoDecimalFormat.format(receipt.voucher.DepositUsd)} USD`));
        detail.append(ledgerVoucherTable(receipt.voucher));
        row.cells[7].append(detail);
      }
      body.append(row);
      for (const month of receipt.displayMonths ?? []) {
        const detail = makeRow('td', ['', '', '', month.month, month.amount, month.usd ?? '—', month.rate ?? '—', '']);
        detail.className = 'ledger-receipt-month-detail';
        body.append(detail);
      }
    }
    for (const receipts of imported.values()) {
      const first = receipts[0];
      const known = receipts.filter(receipt => receipt.usdValue != null);
      const total = receipts.reduce((sum, receipt) => sum + receipt.amountValue, 0);
      const usd = known.reduce((sum, receipt) => sum + receipt.usdValue, 0);
      const row = makeRow('td', ['取込分', [first.code, first.customer].filter(Boolean).join(' ／ '), '', '',
        integerFormat.format(total), known.length ? twoDecimalFormat.format(usd) +
          (known.length < receipts.length ? '（判明分）' : '') : '—', '—', '']);
      const details = document.createElement('details');
      details.append(previewText('summary', `インボイス内訳（${receipts.length}件）`));
      const list = document.createElement('ul');
      for (const receipt of receipts) {
        const item = previewText('li', [receipt.invoices || '番号なし', receipt.amount + '円',
          receipt.usd ? receipt.usd + ' USD' : ''].filter(Boolean).join(' ／ '));
        const months = document.createElement('ul');
        for (const month of receipt.displayMonths ?? []) {
          months.append(previewText('li', [month.month, month.amount + '円',
            month.usd ? month.usd + ' USD' : ''].filter(Boolean).join(' ／ ')));
        }
        if (months.children.length) item.append(months);
        list.append(item);
      }
      details.append(list);
      const eligible = (ledgerData.groupableImports ?? []).flatMap((allowed, index) => {
        if (!allowed) return [];
        const candidate = ledgerData.rows[index];
        const matchName = ['', 'QA', 'QB', 'QG'].includes(first.code);
        return candidate[1] === first.code && candidate[8] === first.date && (!matchName || candidate[0] === first.customer)
          ? [{ index, candidate }] : [];
      });
      if (eligible.length) {
        const choices = document.createElement('fieldset');
        choices.append(previewText('legend', '同じ振込の明細を選択'));
        const selected = new Set();
        const group = closingButton('同じ入金としてまとめる', () => {
          if (!selected.size || !window.confirm(`選択した${selected.size}行を同じ入金としてまとめますか？`)) return;
          setBusy(true);
          host.postMessage({ action: 'ledger-import-receipt-group', version: ledgerData.version, indexes: [...selected] });
        });
        group.disabled = true;
        for (const { index, candidate } of eligible) {
          const checkbox = document.createElement('input');
          checkbox.type = 'checkbox';
          checkbox.addEventListener('change', () => {
            if (checkbox.checked) selected.add(index);
            else selected.delete(index);
            group.disabled = !selected.size;
          });
          const label = document.createElement('label');
          label.append(checkbox, [candidate[4] || '番号なし', candidate[2], integerFormat.format(Number(candidate[9])) + '円'].join(' ／ '));
          choices.append(label);
        }
        choices.append(group);
        details.append(choices);
      }
      row.cells[2].append(details);
      body.append(row);
    }
  }
  ledgerReceiptsPrint.disabled = !days.size;
  if (days.size) ledgerReceiptsResults.replaceChildren(table);
  else ledgerReceiptsResults.replaceChildren(previewText('p', '該当する入金済み明細がありません。'));
}
ledgerReceiptsMonth.addEventListener('input', renderLedgerReceipts);

function clearLedgerReceiptsPrint() {
  if (document.body.classList.contains('ledger-receipts-print-mode')) masterPaper.textContent = '';
  document.body.classList.remove('ledger-receipts-print-mode');
  ledgerReceiptsPaper.replaceChildren();
}

ledgerReceiptsPrint.addEventListener('click', () => {
  const receipts = visibleLedgerReceipts().slice().sort((a, b) => a.date.localeCompare(b.date));
  if (busyNow || !receipts.length) return;
  const table = closingTable(['入金日', 'コード', '未入金集計', '帳簿', '外貨', 'レート', 'Invoice']);
  table.tBodies[0].remove();
  for (const receipt of receipts) {
    const body = table.createTBody();
    const date = receipt.date.replaceAll('-', '/').replaceAll('/0', '/');
    for (const month of receipt.salesMonths) {
      body.append(makeRow('td', [date, receipt.code, month.month, month.amount, month.usd ?? '', month.rate ?? '', '']));
    }
    const invoices = receipt.invoices.replaceAll('、', ',');
    const total = makeRow('td', ['', `【${receipt.code || receipt.customer}合計】`, '', receipt.amount,
      receipt.usd ?? '', '', invoices ? `【${invoices}】` : '']);
    total.className = 'ledger-receipt-day-total';
    body.append(total);
  }
  const month = ledgerReceiptsMonth.value || '全期間';
  const customer = ledgerCustomer.value.trim();
  const heading = previewText('h1', '入金済みの確認');
  const filters = previewText('p', [month, customer].filter(Boolean).join(' ／ '));
  const content = document.createElement('div');
  content.append(heading, filters, table);
  ledgerReceiptsPaper.replaceChildren(content);
  const height = content.getBoundingClientRect().height;
  // A4 portrait less 8 mm on both sides leaves 281 mm vertically.
  const scale = Math.min(1, 1048 / height);
  ledgerReceiptsPaper.style.setProperty('--ledger-receipts-print-scale', String(scale));
  ledgerReceiptsPaper.style.setProperty('--ledger-receipts-print-height', height * scale + 'px');
  masterPaper.textContent = '@media print { @page { size: A4 portrait; margin: 8mm; } }';
  document.body.classList.add('ledger-receipts-print-mode');
  host.postMessage({ action: 'ledger-receipts-print' });
});
window.addEventListener('afterprint', clearLedgerReceiptsPrint);

function refreshLedgerEditControls() {
  const selected = ledgerEditIndex !== null && ledgerData?.editable?.[ledgerEditIndex];
  ledgerEditMode.setAttribute('aria-pressed', String(ledgerEditing));
  ledgerEditOpen.hidden = !ledgerEditing;
  ledgerSplitOpen.hidden = !ledgerEditing;
  ledgerEditOpen.disabled = busyNow || !selected;
  ledgerSplitOpen.disabled = busyNow || !selected || !ledgerData?.splittable?.[ledgerEditIndex];
}

function ledgerEditorPart(values = {}) {
  const part = document.querySelector('#ledger-editor-row').content.firstElementChild.cloneNode(true);
  for (const input of part.querySelectorAll('input')) input.value = values[input.name] ?? '';
  const [customer, code] = ledgerData.rows[ledgerEditIndex];
  const customerInput = part.querySelector('[name=customer]');
  customerInput.value = customer;
  customerInput.required = code === 'QG';
  customerInput.parentElement.hidden = !customerInput.required;
  part.querySelector('.ledger-editor-remove').hidden = !ledgerSplit;
  part.querySelector('.ledger-editor-remove').onclick = () => {
    part.remove();
    updateLedgerEditorTotal();
  };
  ledgerEditorParts.append(part);
}

function openLedgerEditor(split) {
  const row = ledgerData.rows[ledgerEditIndex];
  ledgerSplit = split;
  document.querySelector('#ledger-editor-title').textContent = split ? '明細を分割' : '明細を編集';
  document.querySelector('#ledger-editor-target').textContent = [row[0], row[1], row[2]].filter(Boolean).join(' ／ ');
  ledgerEditorParts.replaceChildren();
  const values = { invoice: row[4], shipment: row[5], book: row[3], dollars: row[6], freight: row[7], notes: row[11] };
  ledgerEditorOriginal.hidden = !split;
  if (split) {
    const fields = [['インボイス番号', row[4]], ['出荷日', row[5]],
      ['帳簿額（円）', formatOrderAmount(row[3])], ['外貨（USD）', row[6]], ['運賃（円）', row[7]], ['備考', row[11]]];
    ledgerEditorOriginal.querySelector('dl').replaceChildren(...fields.map(([label, value]) => {
      const field = document.createElement('div');
      field.append(previewText('dt', label), previewText('dd', value || '—'));
      return field;
    }));
    ledgerEditorPart({ ...values, invoice: row[4] === 'インボイス不明' ? '' : row[4], book: '', dollars: '', freight: '' });
  }
  ledgerEditorPart(values);
  if (!split) ledgerEditorParts.querySelector('[name=book]').readOnly = !ledgerData.editableBook[ledgerEditIndex];
  ledgerEditorAdd.hidden = !split;
  ledgerEditorError.textContent = '';
  ledgerEditor.showModal();
  updateLedgerEditorTotal();
}

function readLedgerEditorParts() {
  return [...ledgerEditorParts.children].map(part =>
    Object.fromEntries([...part.querySelectorAll('input')].map(input => [input.name, input.value])));
}

function ledgerEditCents(value) {
  const match = /^([+-]?)([0-9]+)(?:\.([0-9]*))?$/.exec(value);
  const fraction = match?.[3]?.replace(/0+$/, '') ?? '';
  if (!match || fraction.length > 2) return null;
  return BigInt(match[1] + match[2] + fraction.padEnd(2, '0'));
}

function formatLedgerEditCents(cents) {
  const text = (cents < 0n ? -cents : cents).toString().padStart(3, '0');
  return (cents < 0n ? '-' : '') + text.slice(0, -2) + '.' + text.slice(-2);
}

function updateLedgerEditorTotal() {
  const split = ledgerSplit;
  if (!split) {
    ledgerEditorTotal.textContent = '';
    ledgerEditorSave.disabled = busyNow;
    return;
  }
  const fields = [...ledgerEditorParts.children];
  const original = ledgerData.rows[ledgerEditIndex];
  const configs = [
    ['book', original[3], '帳簿額', '円'],
    ['dollars', original[6], '外貨', ' USD'],
    ['freight', original[7], '運賃', '円']
  ];
  const summaries = [];
  let amountsValid = true;
  for (const [name, value, label, unit] of configs) {
    const inputs = fields.map(part => part.querySelector(`[name=${name}]`));
    const originalAmount = ledgerEditCents(value);
    const residual = inputs[1];
    residual.readOnly = value !== '';
    if (residual.readOnly) {
      const entered = inputs.filter(input => input !== residual)
        .map(input => ledgerEditCents(input.value || '0'));
      residual.value = originalAmount !== null && entered.every(amount => amount !== null)
        ? formatLedgerEditCents(originalAmount - entered.reduce((total, amount) => total + amount, 0n)) : '';
    }

    const amounts = inputs.map(input => ledgerEditCents(input.value || (name === 'book' ? '' : '0')));
    const sum = amounts.reduce((total, amount) => total + (amount ?? 0n), 0n);
    amountsValid &&= amounts.every(amount => amount !== null);
    if (value !== '') amountsValid &&= originalAmount !== null && sum === originalAmount;
    if (name !== 'book' && originalAmount !== null) amountsValid &&= amounts.every(amount =>
      amount === 0n || amount !== null && originalAmount !== 0n && (amount < 0n) === (originalAmount < 0n));
    if (name === 'book') amountsValid &&= amounts.every(amount =>
      amount !== null && amount !== 0n && (amount < 0n) === (originalAmount < 0n));
    if (value !== '' || inputs.some(input => input.value !== '')) {
      const format = amount => name === 'dollars' ? formatLedgerEditCents(amount)
        : formatOrderAmount(formatLedgerEditCents(amount));
      summaries.push(`${label}の合計 ${format(sum)}${unit}`);
    }
  }
  const unknown = fields.filter(part => {
    const invoice = part.querySelector('[name=invoice]').value.trim();
    return !invoice || invoice === 'インボイス不明';
  }).length;
  ledgerEditorTotal.textContent = summaries.join(' ／ ') + (!amountsValid
    ? '。元の金額の範囲で配分してください。'
    : unknown > 1 || unknown === fields.length ? '。インボイス不明は1行にまとめてください。' : '');
  ledgerEditorSave.disabled = busyNow || !amountsValid || unknown > 1 || unknown === fields.length;
  for (const [index, part] of fields.entries()) {
    part.querySelector('legend').textContent = '明細' + (index + 1) + (index === 1 ? '（残額を自動計算）' : '');
    part.querySelector('.ledger-editor-remove').hidden = index < 2;
    part.querySelector('.ledger-editor-remove').disabled = busyNow;
  }
}

ledgerEditMode.addEventListener('click', () => {
  ledgerEditing = !ledgerEditing;
  ledgerEditIndex = null;
  renderLedgerDetails();
});
ledgerEditOpen.addEventListener('click', () => openLedgerEditor(false));
ledgerSplitOpen.addEventListener('click', () => openLedgerEditor(true));
ledgerEditorAdd.addEventListener('click', () => {
  ledgerEditorPart({ notes: ledgerData.rows[ledgerEditIndex][11] });
  updateLedgerEditorTotal();
  ledgerEditorParts.lastElementChild.querySelector('input').focus();
});
ledgerEditorForm.addEventListener('input', () => {
  ledgerEditorError.textContent = '';
  updateLedgerEditorTotal();
});
document.querySelector('#ledger-editor-cancel').addEventListener('click', () => ledgerEditor.close());
ledgerEditor.addEventListener('cancel', event => { if (busyNow) event.preventDefault(); });
ledgerEditorForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow || ledgerEditorSave.disabled) return;
  const parts = readLedgerEditorParts();
  ledgerEditPending = true;
  ledgerEditorError.textContent = '';
  setBusy(true);
  host.postMessage({ action: ledgerSplit ? 'ledger-split' : 'ledger-edit',
    index: ledgerEditIndex, version: ledgerData.version, parts });
});

function filterLedgerCustomer() {
  if (!ledgerData) return;
  selectedLedger.clear();
  ledgerEditIndex = null;
  renderLedgerDetails();
}
ledgerCustomer.addEventListener('input', filterLedgerCustomer);
ledgerReport.addEventListener('submit', event => {
  event.preventDefault();
  const month = ledgerReport.elements.month.value + '-01';
  if (event.submitter?.value === 'excel') {
    setBusy(true);
    status.textContent = '';
    host.postMessage({ action: 'ledger-excel', month });
    return;
  }
  settling = false;
  search({ action: 'ledger-report', month });
  ledgerTools.hidden = false;
  ledgerCustomer.parentElement.hidden = true;
});

ledgerImportOpen.addEventListener('click', () => {
  ledgerImportError.textContent = '';
  ledgerImport.showModal();
});
document.querySelector('#ledger-import-close').addEventListener('click', () => ledgerImport.close());
ledgerImport.addEventListener('cancel', event => {
  if (busyNow) event.preventDefault();
});
document.querySelector('#ledger-preview').addEventListener('click', () => {
  ledgerImportError.textContent = '';
  setBusy(true);
  host.postMessage({ action: 'ledger-preview', text: ledgerText.value });
});
document.querySelector('#ledger-import-cancel').addEventListener('click', () => selectLedgerTab('list'));
ledgerSave.addEventListener('click', () => {
  setBusy(true);
  host.postMessage({ action: 'ledger-save' });
});
ledgerText.addEventListener('input', () => {
  ledgerPreviewReady = false;
  setBusy(false);
});

function fitDetailPrintWidth() {
  if (document.body.matches('.monthly-report, .master-print-mode, .envelope-print-mode') || !head.rows.length) return;
  document.body.classList.remove('detail-print-paginated');
  const table = head.closest('table');
  table.classList.add('measure-detail-print');
  const width = Math.ceil(table.getBoundingClientRect().width);
  const headerHeight = head.getBoundingClientRect().height;
  const rows = [...body.rows].filter(row => !row.classList.contains('table-message'));
  const heights = rows.map(row => row.getBoundingClientRect().height);
  table.classList.remove('measure-detail-print');
  if (width <= 0 || !rows.length) return;

  // A4 landscape with 10 mm margins. Reserve space on the first page for the summary.
  const availableWidth = Math.floor((297 - 20) * 96 / 25.4);
  const pageHeight = Math.floor((210 - 20) * 96 / 25.4);
  const scale = Math.min(1, availableWidth / width);
  const pages = document.querySelector('#detail-print-pages');
  pages.style.setProperty('--detail-print-width', width + 'px');
  pages.style.setProperty('--detail-print-scale', String(scale));
  const fragment = document.createDocumentFragment();
  let remaining = 0;
  let pageBody;
  for (const [index, row] of rows.entries()) {
    const height = Math.ceil(heights[index] * scale);
    if (!pageBody || height > remaining) {
      const first = !pageBody;
      const page = document.createElement('section');
      page.className = 'detail-print-page';
      const pageTable = document.createElement('table');
      pageTable.className = 'detail-print-table';
      pageTable.append(head.cloneNode(true));
      pageBody = pageTable.createTBody();
      page.append(pageTable);
      fragment.append(page);
      remaining = pageHeight - Math.ceil(headerHeight * scale) - (first ? 90 : 12);
    }
    pageBody.append(row.cloneNode(true));
    remaining -= height;
  }
  pages.replaceChildren(fragment);
  document.body.classList.add('detail-print-paginated');
}

window.addEventListener('beforeprint', fitDetailPrintWidth);

for (const button of document.querySelectorAll('[data-action]')) {
  button.addEventListener('click', () => {
    setBusy(true);
    status.textContent = '';
    const action = button.dataset.action;
    if (['pdf', 'print'].includes(action)) {
      if (ordinaryRows?.master) prepareMasterPrint(ordinaryRows);
      else fitDetailPrintWidth();
    }
    if (action === 'print' && currentView === 'ledger' && currentTab === 'forecast') {
      host.postMessage({ action: 'ledger-forecast-print' });
      return;
    }
    const indexes = ledgerData ? displayedLedgerRows :
      ordinaryRows ? [...body.querySelectorAll('tr[data-index]')].map(row => Number(row.dataset.index)) : null;
    host.postMessage(action === 'csv' && indexes ? { action, indexes } : { action });
  });
}

archiveReconnect.addEventListener('click', () => {
  if (busyNow) return;
  status.textContent = 'AS400に接続しています…';
  setBusy(true);
  host.postMessage({ action: 'archive-reconnect' });
});

const environmentDialog = document.querySelector('#environment-transfer');
const environmentStatus = document.querySelector('#environment-status');
let environmentPending = false;
document.querySelector('#environment-open').addEventListener('click', () => environmentDialog.showModal());
document.querySelector('#environment-close').addEventListener('click', () => environmentDialog.close());
environmentDialog.addEventListener('cancel', event => { if (environmentPending) event.preventDefault(); });
for (const action of ['environment-export', 'environment-import', 'archive-reconnect']) {
  const id = action === 'archive-reconnect' ? 'environment-connect' : action;
  document.getElementById(id).addEventListener('click', () => {
    let envelopeLayout = null;
    try { envelopeLayout = JSON.parse(localStorage.getItem(envelopeSettingsKey)); } catch { /* No readable print settings. */ }
    environmentStatus.textContent = '';
    environmentPending = true;
    setBusy(true);
    host.postMessage({ action, business: document.querySelector('#environment-business').checked, envelopeLayout });
  });
}

host.addEventListener('message', ({ data }) => {
  if (environmentPending && (typeof data.environmentTransfer === 'string' || data.error || data.archiveConnection)) {
    environmentPending = false;
    if (data.environmentImported) {
      envelopeClosingDays = null;
      queuedDestinations.clear();
      queuedFaxDestinations.clear();
      clearTaxSalesReport();
      clearGoldPurchases();
      clearOrderDelivery();
      clearEnvelopeBatchResults();
      partySuggestions.customer = undefined;
      partySuggestions.supplier = undefined;
      if (data.envelopeLayout) {
        try { localStorage.setItem(envelopeSettingsKey, JSON.stringify(data.envelopeLayout)); }
        catch { environmentStatus.textContent = '封筒印刷設定を保存できませんでした。'; }
      }
    }
    const message = data.environmentTransfer ?? data.error ?? (data.offline ? 'AS400に接続できませんでした。' : 'AS400への接続を確認しました。');
    environmentStatus.textContent = [message, environmentStatus.textContent, data.message].filter(Boolean).join(' ');
    setBusy(false);
    if (!data.archiveConnection) return;
  }
  if (data.archiveConnection) {
    if (data.offline && !offlineArchiveMode) onlinePurchaseDateField = purchaseDateField.value;
    if (!data.offline && offlineArchiveMode) purchaseDateField.value = onlinePurchaseDateField;
    offlineArchiveMode = data.offline;
    document.body.classList.toggle('using-offline-archive', offlineArchiveMode);
    offlineArchiveNotice.hidden = !offlineArchiveMode;
    offlineArchiveNotice.textContent = data.available
      ? '※3カ月分のバックアップから取得しています。最新情報ではないことに留意してください。'
      : '※AS400に接続できません。保存済みのバックアップがありません。';
    archiveReconnect.hidden = !offlineArchiveMode;
    for (const option of purchaseDateField.options) option.disabled = offlineArchiveMode && option.value !== 'HTNOKI';
    if (offlineArchiveMode) purchaseDateField.value = 'HTNOKI';
    status.textContent = data.message ?? '';
    setBusy(false);
    return;
  }
  if (ledgerEditPending) {
    ledgerEditPending = false;
    if (data.error) {
      ledgerEditorError.textContent = data.error;
      setBusy(false);
      return;
    }
    ledgerEditor.close();
    ledgerEditIndex = null;
  }
  if (suggestionRequestPending) {
    const party = suggestionRequestPending;
    suggestionRequestPending = '';
    if (data[party + 'Suggestions']) partySuggestions[party] = data[party + 'Suggestions'];
    if (data.error) status.textContent = (party === 'supplier' ? '仕入先' : '得意先') + '候補を読み込めませんでした。' + data.error;
    setBusy(false);
    const focused = document.activeElement;
    if (suggestionInputs.includes(focused)) showSuggestions(focused);
    return;
  }
  if (billingReferencesPending && (data.billingReferenceCount !== undefined || data.error)) {
    billingReferencesPending = false;
    billingReferenceStatus.textContent = data.error ?? `AS400の得意先情報を更新しました（${data.billingReferenceCount}件）。`;
    setBusy(false);
    if (!data.error) envelopeClosingDays = null;
    if (!data.error && currentView === 'billing' && !document.querySelector('#billing-settings').hidden) {
      setBusy(true);
      host.postMessage({ action: 'customer-profiles' });
    }
    return;
  }
  if (typeof handleLedgerVoucherResponse === 'function' && handleLedgerVoucherResponse(data)) return;
  if (typeof handleLedgerForecastResponse === 'function' && handleLedgerForecastResponse(data)) return;
  if (typeof handleInvoiceMailResponse === 'function' && handleInvoiceMailResponse(data)) return;
  if (typeof handleOrderDeliveryResponse === 'function' && handleOrderDeliveryResponse(data)) return;
  if (typeof handleGoldPurchaseResponse === 'function' && handleGoldPurchaseResponse(data)) return;
  if (typeof handleTaxSalesResponse === 'function' && handleTaxSalesResponse(data)) return;
  if (typeof handleKanaPrintResponse === 'function' && handleKanaPrintResponse(data)) return;
  if (typeof handleInvoiceDispatchResponse === 'function' && handleInvoiceDispatchResponse(data)) return;
  if (typeof handleFaxResponse === 'function' && handleFaxResponse(data)) return;
  if (typeof handleEnvelopeBatchResponse === 'function' && handleEnvelopeBatchResponse(data)) return;
  if (typeof handleEnvelopePrintResponse === 'function' && handleEnvelopePrintResponse(data)) return;
  if (billingPages.some(entry => entry.page === addressBookEditor) && data.error) {
    addressBookEditorError.textContent = data.error;
    setBusy(false);
    return;
  }
  if (billingPages.some(entry => entry.page === customerProfilesDialog) && data.addressBookPreview?.destinationSaved) {
    closeBillingPage(addressBookEditor);
    profileInvoiceDestinations = data.profileInvoiceDestinations;
    renderProfileInvoiceDestinations();
    refreshInvoiceSitePostal();
    renderCustomerProfiles();
    customerProfileStatus.textContent = data.addressBookPreview.message;
    setBusy(false);
    return;
  }
  if (billingPages.some(entry => entry.page === addressBookPreviewDialog) && customerBackupPending) {
    customerBackupPending = false;
    addressBookPreviewStatus.textContent = data.error ?? data.message ?? 'バックアップの保存をキャンセルしました。';
    setBusy(false);
    document.querySelector('#customer-backup').focus();
    return;
  }
  if (billingPages.some(entry => entry.page === addressBookPreviewDialog) && (data.addressBookPreview || data.excelMigrationPreview || data.addressBookPreviewCancelled || data.error)) {
    if (data.addressBookPreview?.destinationSaved && billingPages.some(entry => entry.page === addressBookEditor)) closeBillingPage(addressBookEditor);
    if (excelPostalPending && data.error) {
      excelPostalPending = false;
      addressBookPreviewStatus.textContent = data.error;
      setBusy(false);
      return;
    }
    excelPostalPending = false;
    excelPostalSelected.clear();
    addressBookPreview = data.addressBookPreview ?? null;
    excelMigrationPreview = data.excelMigrationPreview ?? null;
    excelPostalAdd.hidden = !data.excelMigrationPostalCount;
    excelMigrationSave.hidden = !data.excelMigrationCanSave;
    renderAddressBookPreview();
    const totals = excelMigrationPreview ? Object.entries(excelMigrationGroups).map(([key, label]) =>
      `${label} ${excelMigrationPreview[key].length}件`).join(' ／ ') : addressBookPreview
      ? `取引先 ${addressBookPreview.companies.length}件 ／ 送付先 ${addressBookPreview.destinationCount}件 ／ 未分類 ${addressBookPreview.unclassified.length}件 ／ 社名変更履歴 ${addressBookPreview.historyCount}件`
      : '';
    const changes = addressBookPreview?.isPreview
      ? `追加予定　取引先 ${addressBookPreview.newCompanies}件 ／ 送付先 ${addressBookPreview.newDestinations}件 ／ 履歴 ${addressBookPreview.newHistory}件 ／ 要確認 ${addressBookPreview.reviewCount}件`
      : '';
    addressBookPreviewStatus.textContent = data.error ?? (data.addressBookPreviewCancelled ? '移行JSONを選択してください。' :
      [data.excelMigrationMessage || addressBookPreview?.message, totals, changes,
        data.excelMigrationPostalCount ? `郵送先の追加候補 ${data.excelMigrationPostalCount}件。追加する宛先を選択してください。` : '',
        data.excelMigrationCanSave ? `保存対象 ${data.excelMigrationChanged}件。既存の入力値は保持します。` : ''].filter(Boolean).join('\n'));
    setBusy(false);
    if (addressBookPreview || excelMigrationPreview) addressBookPreviewQuery.focus();
    return;
  }
  if (billingPages.some(entry => entry.page === customerProfilesDialog) && (data.customerProfiles || data.error)) {
    receiveCustomerProfiles(data);
    setBusy(false);
    return;
  }
  const masterDialog = [masterColumns, masterPrintLayout].find(panel => panel.open);
  if (masterDialog && data.error) {
    masterSettingsStatus(masterDialog, data.error);
    setBusy(false);
    return;
  }
  if (ledgerImport.open && data.error) {
    ledgerImportError.textContent = data.error;
    setBusy(false);
    return;
  }
  if (data.preview) resetResults();
  const tableError = tableRequestPending && data.error;
  tableRequestPending = false;
  status.textContent = tableError ? '' : data.error ?? data.message ?? '';
  if (tableError) {
    showTableMessage(data.error, true);
    renderFilterChips();
  }
  if (data.archiveInfo) {
    existingArchive = Boolean(data.snapshot);
    archiveForm.hidden = !existingArchive;
    archiveEstimate.textContent = '次の取得期間（' + archiveDateLabels[archiveKind] + '） ' + data.start + ' ～ ' + data.end;
    if (data.snapshot) {
      const { Start, End, SavedAt, Count, Bytes } = data.snapshot;
      archiveSnapshot.textContent = '保存済み ' + Start + ' ～ ' + End + ' ／ 取得 ' +
        new Date(SavedAt).toLocaleString('ja-JP') + ' ／ ' + integerFormat.format(Count) + '件 ／ ' + archiveSize(Bytes);
      archiveForm.elements.start.value = Start;
      archiveForm.elements.end.value = End;
      updatePeriodMinimum(archiveForm);
    } else archiveSnapshot.textContent = '保存済みの控えはありません。';
    resetResults();
    status.textContent = data.message ?? '';
    showTableMessage(existingArchive ? '保存済みの明細を検索できます。' : 'AS400に接続できるときに控えを保存してください。');
  }
  if (data.archiveEstimate) {
    const { Start, End, Count, Bytes } = data.archiveEstimate;
    archiveEstimate.textContent = Start + ' ～ ' + End + ' ／ ' + integerFormat.format(Count) +
      '件 ／ 概算 ' + archiveSize(Bytes);
  }
  if (data.masterColumns) {
    masterSettingsStatus(masterColumns, '');
    renderMasterColumns(data);
    setBusy(false);
    masterColumnsForm.elements.filter.focus();
    return;
  }
  if (data.invoiceCustomers) displayInvoiceCustomer(data);
  if (data.rows) {
    if (stableDetailSearchActions.has(displayedQuery?.action))
      detailSearchHeaders.set(currentView + ':' + displayedQuery.action, data.headers);
    hasRows = data.rows.length > 0 && !data.preview;
    const headers = makeRow('th', data.headers);
    if (!data.ledger && !data.report) {
      ordinaryRows = data;
      addSortHeaders(headers, data.headers, () => sortOrdinaryTable(data.headers));
    }
    if (data.sales) headers.cells[8].classList.add('amount');
    if (data.invoice) {
      const column = document.createElement('th');
      column.className = 'invoice-select';
      column.textContent = '登録選択';
      const amount = previewText('th', '商品代金 USD');
      amount.className = 'invoice-select';
      headers.append(amount);
      headers.prepend(column);
      invoiceForm.hidden = data.rows.length === 0;
      const code = data.customerCode;
      invoiceForm.elements.customerName.value = ['QA', 'QB', 'QG'].includes(code) ? '' : data.invoiceCustomerName ?? data.balances?.[0] ?? '';
    }
    const orderAmountColumn = data.headers.indexOf(data.amountLabel);
    if (orderAmountColumn >= 0) headers.cells[orderAmountColumn].classList.add('amount');
    const payableFormats = currentView === 'payables' ? [
      ['仕入数量', payableQuantityFormat], ['仕入単価', twoDecimalFormat], ['仕入金額', integerFormat]
    ].map(([label, format]) => [data.headers.indexOf(label), format]).filter(([index]) => index >= 0) : [];
    for (const [index] of payableFormats) headers.cells[index].classList.add('amount');
    if (data.report) for (const cell of [...headers.cells].slice(1)) cell.classList.add('amount');
    setDetailHeaders(headers);
    const fragment = document.createDocumentFragment();
    for (const [index, values] of (data.ledger || data.master ? [] : data.rows).entries()) {
      const row = makeRow('td', values);
      row.dataset.index = index;
      if (orderAmountColumn >= 0) {
        const cell = row.cells[orderAmountColumn];
        cell.classList.add('amount');
        cell.textContent = formatOrderAmount(values[orderAmountColumn]);
      }
      if (data.sales) formatSalesRow(row, values);
      if (data.invoice) addInvoiceSelection(row, values, index);
      if (payableFormats.length > 0) {
        formatNumberCells(row, values, payableFormats);
        for (const [column] of payableFormats) row.cells[column].classList.add('amount');
      }
      if (data.report) {
        for (let column = 1; column < values.length; column++) {
          row.cells[column].classList.add('amount');
          row.cells[column].textContent = integerFormat.format(Number(values[column]));
        }
      }
      fragment.append(row);
    }
    body.replaceChildren(fragment);
    if (data.master) {
      const printSettings = data.supplierMaster && supplierTab === 'print';
      const excluded = new Set((data.printExcluded ?? []).map(code => code.toUpperCase()));
      data.printRows = printSettings ? [] : data.rows.filter(row => !excluded.has(row[0].toUpperCase()));
      if (data.columnsSaved) resetMasterColumns(false);
      if (data.printLayoutSaved) masterPrintLayout.close();
      labelMasterPdf(!printSettings);
      if (data.supplierMaster && data.message && !data.columnsSaved) supplierCodeEdit.hidden = true;
      if (printSettings) {
        printExclusions = new Set(data.rows.filter(row => excluded.has(row[0].toUpperCase())).map(row => row[0]));
        data.printExcluded = [...printExclusions];
        const exclusionHeader = document.createElement('th');
        exclusionHeader.scope = 'col';
        exclusionHeader.textContent = '印刷対象外';
        headers.append(exclusionHeader);
        supplierPrintSettings.hidden = false;
        updateSupplierPrintCount();
      } else {
        loadSavedMasterPrintLayout(data);
        document.querySelector('#master-print-detail-label').textContent =
          data.supplierMaster ? '生産列の幅（mm）' : '締日列の幅（mm）';
        masterPrintLayoutToggle.hidden = false;
        prepareMasterPrint(data);
      }
      renderMasterRows();
      setBusy(false);
      if (data.columnsSaved) masterColumnsToggle.focus();
      else if (data.printLayoutSaved) masterPrintLayoutToggle.focus();
      else if (data.supplierMaster && data.message && !data.printLayoutSaved) masterQuery.focus();
      return;
    }
    if (ordinaryRows) sortOrdinaryTable(data.headers);
    if (!data.ledger && !data.report && data.rows.length === 0)
      showTableMessage(currentView === 'suppliers' && supplierTab === 'audit'
        ? '未登録の生産コードはありません。' : '該当する明細がありません。');
    if (data.balances) {
      const list = balances.querySelector('dl');
      list.replaceChildren();
      for (const [index, label] of balanceLabels.entries()) {
        const item = document.createElement('div');
        const term = document.createElement('dt');
        const value = document.createElement('dd');
        term.textContent = label;
        value.textContent = data.balances[index];
        item.append(term, value);
        list.append(item);
      }
      balances.hidden = false;
    }
    const shownCount = data.rows.length.toLocaleString('ja-JP');
    const count = data.truncated
      ? data.matchedCount === undefined ? '先頭' + shownCount + '件を表示。条件を絞ると残りを確認できます。'
        : shownCount + '件表示（該当 ' + data.matchedCount.toLocaleString('ja-JP') + '件）'
      : shownCount + '件';
    const period = displayedQuery?.start && currentView !== 'purchaseOrders' ? displayedQuery.start + ' ～ ' + displayedQuery.end : '';
    const total = data.amountLabel ? data.amountLabel + ' 合計 ' + formatOrderAmount(data.total) + '円' : '';
    summary.textContent = [period, count, total].filter(Boolean).join(' ／ ');
    renderFilterChips();
    if (data.report) {
      ledgerTools.hidden = false;
      ledgerCustomer.parentElement.hidden = true;
      pageTitle.textContent = data.cutoff + '時点';
      summary.textContent = '';
      document.body.classList.add('monthly-report');
      const longestAmount = data.rows.reduce((max, row) => Math.max(max,
        ...row.slice(1).map(value => integerFormat.format(Number(value)).length)), 0);
      const reportWidth = Math.max(1180, Math.ceil((longestAmount * 6.4 + 8) * 14 / 0.83));
      document.body.style.setProperty('--report-width', reportWidth + 'px');
      document.body.style.setProperty('--report-zoom',
        String(Math.min(1, 1050 / reportWidth, 640 / (15 * (data.rows.length + 1)))));
    }
    if (data.ledger) {
      ledgerData = data;
      partySuggestions.ledger = data.preview ? [] : ledgerCustomerOptions(data);
      selectedLedger.clear();
      ledgerTools.hidden = data.preview;
      cards.hidden = false;
      document.querySelector('#ledger-total').textContent = data.total + '円';
      document.querySelector('#ledger-open-count').textContent = integerFormat.format(data.rows.filter(row => Number(row[13]) !== 0).length) + '件';
      document.querySelector('#ledger-paid-count').textContent = integerFormat.format(data.rows.filter(row =>
        /^\d{4}-\d{2}-\d{2}$/.test(row[8]) && Number(row[10]) === 0).length) + '件';
      if (data.preview) settling = false;
      renderLedgerDetails();
      receiptResult.hidden = !data.receiptMonths;
      receiptResult.textContent = data.receiptMonths
        ? 'AS400転記用（売上月別）：' + data.receiptMonths.map(([month, yen]) => month + ' ' + yen + '円').join(' ／ ')
        : '';
      ledgerPreviewReady = data.preview;
      ledgerImportReview.hidden = !data.preview;
      if (data.preview) ledgerImport.close();
      if (data.message === '保存しました') ledgerText.value = '';
    }
  }
  setBusy(false);
  if (data.preview) ledgerSave.focus();
});

const addressBookPreviewOpen = document.querySelector('#address-book-preview-open');
const addressBookPreviewDialog = document.querySelector('#address-book-preview');
const addressBookPreviewStatus = document.querySelector('#address-book-preview-status');
const addressBookPreviewQuery = document.querySelector('#address-book-preview-query');
const addressBookPreviewResults = document.querySelector('#address-book-preview-results');
const addressBookAdd = document.querySelector('#address-book-preview-add');
const excelMigrationSave = document.querySelector('#excel-migration-save');
const excelPostalAdd = document.querySelector('#excel-migration-postal');
const excelPostalSelected = new Set();
let excelPostalPending = false;

function refreshExcelPostalButton() {
  excelPostalAdd.disabled = busyNow || excelPostalSelected.size === 0;
  excelPostalAdd.textContent = excelPostalSelected.size
    ? `郵送先として追加（${excelPostalSelected.size}件）` : '郵送先として追加';
}
const addressBookSaved = document.querySelector('#address-book-preview-saved');
const addressBookStates = { New: '新規', Unchanged: '変更なし', Review: '要確認' };
let customerBackupPending = false;
let addressBookPreview = null;
let excelMigrationPreview = null;
const excelMigrationGroups = {
  customers: '表', invoice_mail: '請求書メール', billing_reference: '請求一覧', invoice_issue_reference: '請求書発行一覧'
};
const excelMigrationLabels = {
  as400_code: '得意先コード', name: '社名', kana: '社名カナ', updated_date: '更新日',
  legacy_payment_note: 'Excelの入金日メモ', excel_payment_day: 'Excelの入金予定日', excel_closing_day: 'Excelの締め日',
  payment_terms: '支払い条件', account_contact: '担当', excel_billing_method: 'Excelの請求方法',
  billing_notes: '特記事項', reconciliation_document: '照合資料', corporate_number: '法人番号',
  postal_code: '郵便番号', address1: '住所1', address2: '住所2', company_name: '宛名1', department_name: '宛名2',
  honorific: '敬称', phone: '電話', fax: 'FAX', notes: '備考・特記事項', mail_target: '送付対象',
  to: 'To', cc: 'CC', subject: '件名', body: '本文', last_sent_date: '最終送付日',
  formal_name: '正式客先名', addressee: '宛名', billing_category: '請求区分', delivery_method: '送付方法（照合用）'
};

function previewText(tag, value) {
  const element = document.createElement(tag);
  element.textContent = value;
  return element;
}

const addressBookEditor = document.querySelector('#address-book-editor');
const addressBookEditorForm = document.querySelector('#address-book-editor-form');
const addressBookEditorError = document.querySelector('#address-book-editor-error');
let editedDestination = null;
let destinationCustomer = null;

document.querySelector('#customer-destination-add').addEventListener('click', () => {
  const profile = activeCustomerProfile;
  if (busyNow || (!profile?.Id && !profile?.Code)) return;
  destinationCustomer = { id: profile.Id ?? '', code: profile.Code ?? '' };
  addressBookEditorForm.reset();
  addressBookEditorForm.elements.CompanyName.value = customerProfileForm.elements.namedItem('name').value ||
    customerReferences[profile.Code]?.FullName || customerReferences[profile.Code]?.Name || '';
  document.querySelector('#address-book-editor-number').textContent = '請求書の郵送先を登録';
  addressBookEditorError.textContent = '';
  openBillingPage(addressBookEditor);
});

function editAddressBookDestination(item, number) {
  if (busyNow) return;
  editedDestination = item;
  for (const control of addressBookEditorForm.querySelectorAll('input, textarea')) control.value = item[control.name] ?? '';
  document.querySelector('#address-book-editor-number').textContent = number || '未分類の送付先';
  addressBookEditorError.textContent = '';
  openBillingPage(addressBookEditor);
}

addressBookEditorForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow || (!editedDestination && !destinationCustomer)) return;
  addressBookEditorError.textContent = '';
  setBusy(true);
  host.postMessage({ action: destinationCustomer ? 'address-book-register' : 'address-book-edit',
    customer: destinationCustomer, original: editedDestination,
    fields: Object.fromEntries(new FormData(addressBookEditorForm)) });
});
document.querySelector('#address-book-editor-cancel').addEventListener('click', () => closeBillingPage(addressBookEditor));
addressBookEditor.addEventListener('cancel', event => {
  if (busyNow) event.preventDefault();
});
addressBookEditor.addEventListener('close', () => { editedDestination = null; destinationCustomer = null; });

function renderPreviewDestination({ item, number, state }, editable = !addressBookPreview.isPreview) {
  const article = document.createElement('article');
  article.append(previewText('strong', [number, item.Label].filter(Boolean).join(' ／ ') || '未分類の送付先'));
  const uses = [item.Use & 1 ? '請求書送付先' : '', item.Use & 2 ? '出荷先' : ''].filter(Boolean);
  article.append(previewText('p', [...uses, addressBookStates[state]].filter(Boolean).join(' ／ ')));
  const name = [item.CompanyName, item.DepartmentName, item.ContactName].filter(Boolean);
  if (name.length && item.Honorific) name[name.length - 1] += ' ' + item.Honorific;
  const lines = [item.PostalCode, item.Address1, item.Address2, ...name,
    item.Notes ? '備考　' + item.Notes : ''].filter(Boolean);
  article.append(previewText('p', lines.join('\n')));
  if (editable && item.DestinationUuid) {
    const button = previewText('button', 'この送付先を編集');
    button.type = 'button';
    button.addEventListener('click', () => editAddressBookDestination(item, number));
    article.append(button);
    if (item.Use & 1) {
      const print = previewText('button', '封筒プレビュー');
      print.type = 'button';
      print.addEventListener('click', () => { if (!busyNow) openEnvelopePreview(item, number); });
      article.append(print);
    }
  }
  return article;
}

function renderAddressBookPreview() {
  addressBookPreviewResults.replaceChildren();
  addressBookPreviewQuery.disabled = !addressBookPreview && !excelMigrationPreview;
  addressBookAdd.hidden = !addressBookPreview?.canAdd;
  addressBookSaved.hidden = addressBookPreview !== null && !addressBookPreview.isPreview;
  if (excelMigrationPreview) {
    renderExcelMigrationPreview();
    return;
  }
  if (!addressBookPreview) return;
  const term = normalizeCustomerTerm(addressBookPreviewQuery.value);
  const matches = values => values.some(value => typeof value === 'string' && normalizeCustomerTerm(value).includes(term));
  const matchesDestination = ({ item, number }) => matches([number, item.Label, item.PostalCode,
    item.Address1, item.Address2, item.CompanyName, item.DepartmentName, item.ContactName]);
  const entries = [];
  for (const { customer, matchLabel, state, existingName, existingCode, as400Name, destinations, history } of addressBookPreview.companies) {
    const { DisplayCode: code, Name: name } = customer;
    if (term && !matches([code, customer.As400Code, name, existingName, as400Name]) && !destinations.some(matchesDestination)) continue;
    const details = document.createElement('details');
    details.append(previewText('summary', [code, name, `送付先 ${destinations.length}件`, addressBookStates[state]].filter(Boolean).join(' ／ ')));
    if (matchLabel) details.append(previewText('p', [matchLabel, existingCode, existingName].filter(Boolean).join(' ／ ')));
    if (as400Name) details.append(previewText('p', 'AS400の登録名　' + as400Name));
    for (const destination of destinations) details.append(renderPreviewDestination(destination));
    for (const entry of history) {
      details.append(previewText('p', `社名変更　${entry.ChangedAt}　${entry.OldName} → ${entry.NewName}`));
    }
    entries.push(details);
  }
  const unclassified = addressBookPreview.unclassified.filter(item => !term || matchesDestination(item));
  if (unclassified.length) {
    const details = document.createElement('details');
    details.append(previewText('summary', `未分類 ／ ${unclassified.length}件`), ...unclassified.map(destination => renderPreviewDestination(destination)));
    entries.push(details);
  }
  addressBookPreviewResults.append(...(entries.length ? entries : [previewText('p', '該当する住所録データがありません。')]));
}

function renderExcelMigrationPreview() {
  const term = normalizeCustomerTerm(addressBookPreviewQuery.value);
  const fragment = document.createDocumentFragment();
  for (const [key, label] of Object.entries(excelMigrationGroups)) {
    const group = excelMigrationPreview[key].filter(({ fields }) => !term ||
      [fields.as400_code, fields.name, fields.formal_name, fields.address1, fields.address2, fields.company_name, fields.addressee]
        .some(value => value && normalizeCustomerTerm(value).includes(term)));
    fragment.append(previewText('h3', `${label} ／ ${group.length}件`));
    for (const { fields, review, local, addressMatches, as400, postalIndex, postalStatus, postalCanAdd } of group) {
      const details = document.createElement('details');
      details.append(previewText('summary', [fields.as400_code, fields.name || fields.formal_name,
        `${fields.source_row}行目`, review, postalCanAdd ? postalStatus : ''].filter(Boolean).join(' ／ ')));
      const article = document.createElement('article');
      if (as400) article.append(previewText('p', [`AS400　${as400.FullName || as400.Name}`,
        as400.ClosingDay && `締め日 ${as400.ClosingDay}`,
        [as400.PaymentCategory, as400.PaymentDay].filter(Boolean).join(' ')].filter(Boolean).join(' ／ ')));
      for (const match of local.filter(Boolean)) article.append(previewText('p', '得意先情報の候補　' + match));
      for (const match of addressMatches) article.append(previewText('p', '送付先住所録の候補　' + match));
      for (const [field, fieldLabel] of Object.entries(excelMigrationLabels)) {
        if (fields[field]) article.append(previewText('p', fieldLabel + '　' + fields[field]));
      }
      if (postalStatus) article.append(previewText('p', '郵送先　' + postalStatus));
      details.append(article);
      if (postalCanAdd) {
        const entry = document.createElement('div');
        entry.className = 'excel-postal-candidate';
        const checkbox = document.createElement('input');
        checkbox.type = 'checkbox';
        checkbox.checked = excelPostalSelected.has(postalIndex);
        checkbox.setAttribute('aria-label', [fields.name, fields.address1, '郵送先として追加'].filter(Boolean).join(' ／ '));
        checkbox.addEventListener('change', () => {
          if (checkbox.checked) excelPostalSelected.add(postalIndex);
          else excelPostalSelected.delete(postalIndex);
          refreshExcelPostalButton();
        });
        entry.append(checkbox, details);
        fragment.append(entry);
      } else {
        fragment.append(details);
      }
    }
  }
  addressBookPreviewResults.append(fragment);
}

function requestAddressBook(action, message) {
  addressBookPreviewQuery.value = '';
  addressBookPreviewStatus.textContent = message;
  setBusy(true);
  host.postMessage({ action });
}

addressBookPreviewOpen.addEventListener('click', () => {
  openBillingPage(addressBookPreviewDialog);
  requestAddressBook('address-book-saved', '送付先を読み込み中…');
});
document.querySelector('#address-book-preview-file').addEventListener('click', () =>
  requestAddressBook('address-book-preview', '移行JSONを選択してください。'));
document.querySelector('#excel-migration-preview-file').addEventListener('click', () =>
  requestAddressBook('excel-migration-preview', 'Excel移行JSONを選択してください。'));
excelPostalAdd.addEventListener('click', () => {
  if (busyNow || !excelPostalSelected.size) return;
  excelPostalPending = true;
  addressBookPreviewStatus.textContent = '郵送先を登録中…';
  setBusy(true);
  host.postMessage({ action: 'excel-migration-add-postal', indexes: [...excelPostalSelected] });
});
excelMigrationSave.addEventListener('click', () => requestAddressBook('excel-migration-save', '得意先情報を保存中…'));
document.querySelector('#customer-backup').addEventListener('click', () => {
  customerBackupPending = true;
  addressBookPreviewStatus.textContent = 'バックアップの保存先を選択してください。';
  setBusy(true);
  host.postMessage({ action: 'customer-backup' });
});
addressBookSaved.addEventListener('click', () => requestAddressBook('address-book-saved', '送付先を読み込み中…'));
addressBookAdd.addEventListener('click', () => requestAddressBook('address-book-add-new', '新規データを保存中…'));
document.querySelector('#address-book-preview-close').addEventListener('click', () => closeBillingPage(addressBookPreviewDialog));
addressBookPreviewDialog.addEventListener('cancel', event => {
  if (busyNow) event.preventDefault();
});
addressBookPreviewDialog.addEventListener('close', () => {
  addressBookPreview = null;
  excelMigrationPreview = null;
  excelMigrationSave.hidden = true;
  excelPostalAdd.hidden = true;
  excelPostalSelected.clear();
  addressBookPreviewQuery.value = '';
  renderAddressBookPreview();
});
addressBookPreviewQuery.addEventListener('input', renderAddressBookPreview);

const customerProfilesOpen = document.querySelector('#customer-profiles-open');
const customerMasterRefresh = document.querySelector('#customer-master-refresh');
const customerProfilesDialog = document.querySelector('#customer-profiles');
const customerProfileForm = document.querySelector('#customer-profile-form');
const customerProfileList = document.querySelector('#customer-profile-list');
const customerProfileQuery = document.querySelector('#customer-profile-query');
const customerProfileResults = document.querySelector('#customer-profile-results');
const customerProfileStatus = document.querySelector('#customer-profile-status');
const customerProfileCode = customerProfileForm.elements.code;
const sharedCustomerCodes = new Set(['QA', 'QB', 'QG']);
let customerProfiles = [];
let customerReferences = {};
let activeCustomerProfile = null;

const customerClosingSource = document.querySelector('#customer-closing-source');
const customerClosingFilter = document.querySelector('#customer-closing-filter');
const customerDeliveryFilter = document.querySelector('#customer-delivery-filter');
const customerProfileCount = document.querySelector('#customer-profile-count');

function closingDayLabel(value) {
  const raw = (value ?? '').trim().normalize('NFKC');
  if (!raw || raw === '0') return '';
  if (/^(31日?|月末(日)?)$/.test(raw)) return '月末';
  const day = /^(0?[1-9]|[12][0-9]|30)日?$/.exec(raw);
  return day ? Number(day[1]) + '日' : value;
}

// KDK code table (2009-01-22), pages 3–4.
const paymentMonths = new Map([
  ['V', '翌月'], ['W', '翌々月'], ['X', '翌々々月'], ['Y', '4カ月後'], ['Z', '5カ月後']
]);

function paymentLabel(reference) {
  const category = reference?.PaymentCategory?.trim() ?? '';
  const month = paymentMonths.get(category) ?? category;
  const day = closingDayLabel(reference?.PaymentDay);
  return month + (month && day === '月末' ? '末' : day);
}

function updateCustomerFilter(select, values) {
  const previous = select.value;
  select.replaceChildren(new Option('すべて', ''), new Option('未設定', '__unset__'),
    ...[...new Set(values.filter(Boolean))].sort(new Intl.Collator('ja-JP', { numeric: true }).compare)
      .map(value => new Option(value, value)));
  if ([...select.options].some(option => option.value === previous)) select.value = previous;
}

function customerProfileEntries() {
  const registeredCodes = new Set(customerProfiles.map(profile => profile.Code.toUpperCase()));
  const addressNames = new Map(profileInvoiceDestinations.filter(item => item.code).map(item => [item.code, item.name]));
  const codes = new Set([...Object.keys(customerReferences), ...addressNames.keys()]);
  return [...customerProfiles, ...[...codes]
    .filter(code => !sharedCustomerCodes.has(code) && !registeredCodes.has(code.toUpperCase()))
    .map(Code => ({ Code, Fields: {} }))].map(profile => {
    const { Code: code, Fields: fields } = profile;
    const reference = customerReferences[code];
    return { profile, code, fields, reference, name: fields.name || reference?.FullName || reference?.Name || addressNames.get(code),
      asClosing: closingDayLabel(reference?.ClosingDay), actualClosing: closingDayLabel(fields.closingDay),
      delivery: fields.billingMethod?.trim() ?? '' };
  });
}

function renderCustomerProfiles() {
  const entries = customerProfileEntries();
  const closingKey = customerClosingSource.value === 'as400' ? 'asClosing' : 'actualClosing';
  updateCustomerFilter(customerClosingFilter, entries.map(entry => entry[closingKey]));
  updateCustomerFilter(customerDeliveryFilter, entries.map(entry => entry.delivery));
  const query = normalizeCustomerTerm(customerProfileQuery.value);
  const matches = (filter, value) => !filter || (filter === '__unset__' ? !value : filter === value);
  const rows = entries.flatMap(entry => {
    const { profile, code, fields, reference, name, asClosing, actualClosing, delivery } = entry;
    if (document.querySelector('#customer-destination-only').checked &&
        !profileDestinations(profile, code).length) return [];
    if (!matches(customerClosingFilter.value, entry[closingKey]) || !matches(customerDeliveryFilter.value, delivery) ||
      ![code, name, fields.kana, fields.shortName, reference?.Name, reference?.FullName].some(value =>
        normalizeCustomerTerm(value || '').includes(query))) return [];
    const row = makeRow('td', [code || 'コードなし', name || '—', asClosing || '—', actualClosing || '—',
      paymentLabel(reference) || '—', fields.paymentDay || '—', fields.paymentTerms || '—', fields.billingCategory || '—', delivery || '—']);
    const button = previewText('button', [code, name].filter(Boolean).join(' / '));
    button.type = 'button';
    button.dataset.profileKey = profile.Id ?? code;
    if (!customerProfileForm.hidden && activeCustomerProfile &&
        button.dataset.profileKey === (activeCustomerProfile.Id ?? activeCustomerProfile.Code))
      button.setAttribute('aria-current', 'true');
    button.addEventListener('click', () => { if (!busyNow) editCustomerProfile(profile); });
    row.cells[1].replaceChildren(button);
    enableRowClick(row, button);
    return [row];
  });
  customerProfileCount.textContent = `${rows.length}件`;
  const empty = makeRow('td', ['該当する得意先情報がありません。']);
  empty.cells[0].colSpan = 9;
  customerProfileResults.querySelector('tbody').replaceChildren(...(rows.length ? rows : [empty]));
}

for (const filter of [customerClosingSource, customerClosingFilter, customerDeliveryFilter]) {
  filter.addEventListener('change', () => {
    if (filter === customerClosingSource) customerClosingFilter.value = '';
    renderCustomerProfiles();
  });
}

function showCustomerProfileList(message = '') {
  document.querySelector('#customer-profile-list-status').append(customerProfileStatus);
  customerProfileForm.hidden = true;
  customerProfileList.hidden = false;
  customerProfilesDialog.classList.remove('has-profile-detail');
  customerProfileStatus.textContent = message;
  renderCustomerProfiles();
}

function renderCustomerReference() {
  const reference = Object.hasOwn(customerReferences, customerProfileCode.value)
    ? customerReferences[customerProfileCode.value] : null;
  const details = document.querySelector('#customer-as-reference');
  details.replaceChildren();
  details.hidden = !reference;
  const note = document.querySelector('#customer-as-payment-note');
  note.replaceChildren();
  note.hidden = true;
  if (!reference) return;

  const category = reference.PaymentCategory?.trim() ?? '';
  const closing = closingDayLabel(reference.ClosingDay);
  const paymentDay = closingDayLabel(reference.PaymentDay);
  const validDay = /^(月末|[1-9]日|[12][0-9]日|30日)$/;
  const hasPaymentTerms = paymentMonths.has(category) && validDay.test(closing) && validDay.test(paymentDay);
  for (const [label, value] of [['社名', reference.Name], ['得意先フルネーム', reference.FullName], ['締め日', reference.ClosingDay],
    ['入金予定区分', hasPaymentTerms ? category + '*' : reference.PaymentCategory], ['入金予定日', reference.PaymentDay]]) {
    const key = document.createElement('dt');
    const item = document.createElement('dd');
    key.textContent = label;
    item.textContent = value || '—';
    details.append(key, item);
  }
  if (!hasPaymentTerms) return;

  const terms = `${closing}締／${paymentLabel(reference)}入金予定`;
  const copy = previewText('button', '支払条件に転記');
  copy.type = 'button';
  copy.addEventListener('click', () => {
    if (busyNow) return;
    const field = customerProfileForm.elements.paymentTerms;
    field.value = terms;
    field.focus();
  });
  note.append(previewText('span', '*コード表参照　' + terms), copy);
  note.hidden = false;
}

let profileInvoiceDestinations = [];

function profileDestinations(profile, code = profile?.Code ?? '') {
  return profileInvoiceDestinations
    .filter(company => company.profileId ? company.profileId === profile?.Id : code && company.code?.toUpperCase() === code.toUpperCase())
    .flatMap(company => company.destinations);
}

function renderProfileInvoiceDestinations() {
  const destinations = profileDestinations(activeCustomerProfile, customerProfileCode.value);
  document.querySelector('#customer-destination-add').hidden =
    !activeCustomerProfile?.Id && !activeCustomerProfile?.Code;
  document.querySelector('#customer-profile-destination-count').textContent = `（${destinations.length}件）`;
  const panel = document.querySelector('#customer-profile-invoice-destinations > div');
  panel.replaceChildren(...(destinations.length
    ? destinations.map(destination => {
      const detail = document.createElement('details');
      detail.append(previewText('summary', [destination.number, destination.item.Label ||
        destination.item.DepartmentName || destination.item.CompanyName || destination.item.Address1].filter(Boolean).join(' ／ ')),
        renderPreviewDestination(destination, true));
      return detail;
    })
    : [previewText('p', '取り込み済みの請求書送付先はありません。')]));
}

const faxDestinationList = document.querySelector('#customer-profile-fax-list');

function updateFaxDestinationCount() {
  document.querySelector('#customer-profile-fax-count').textContent = `（${faxDestinationList.children.length}件）`;
}

function addFaxDestinationEditor(destination, open = false) {
  const details = document.createElement('details');
  details.open = open;
  const heading = previewText('summary', destination.Label || '新しいFAX送付先');
  const fields = document.createElement('div');
  fields.className = 'fax-destination-fields';
  for (const [key, title, maximum] of [['Label', '表示名', 80], ['Recipient', '宛名', 140],
    ['Department', '部署・担当', 140], ['Honorific', '敬称', 10], ['Number', 'FAX番号', 40]]) {
    const label = previewText('label', title);
    const input = document.createElement('input');
    input.type = key === 'Number' ? 'tel' : 'text';
    input.dataset.faxField = key;
    input.maxLength = maximum;
    input.value = destination[key] ?? '';
    if (key === 'Label') input.addEventListener('input', () => {
      heading.textContent = input.value.trim() || '新しいFAX送付先';
    });
    label.append(input);
    fields.append(label);
  }
  const remove = previewText('button', 'この送付先を削除');
  remove.type = 'button';
  remove.classList.add('danger-action');
  remove.addEventListener('click', () => {
    if (busyNow) return;
    details.remove();
    updateFaxDestinationCount();
    document.querySelector('#customer-fax-destination-add').focus();
  });
  details.append(heading, fields, remove);
  faxDestinationList.append(details);
  updateFaxDestinationCount();
  if (open) fields.querySelector('input').focus();
}

document.querySelector('#customer-fax-destination-add').addEventListener('click', () => {
  if (busyNow) return;
  const profile = customerProfileForm.elements;
  addFaxDestinationEditor({
    Recipient: profile.namedItem('name').value.trim() || customerReferences[customerProfileCode.value]?.FullName ||
      customerReferences[customerProfileCode.value]?.Name || '',
    Number: faxDestinationList.children.length ? '' : profile.fax.value,
    Honorific: '御中'
  }, true);
});

function editCustomerProfile(profile) {
  activeCustomerProfile = profile;
  customerProfileForm.reset();
  const code = profile?.Code ?? '';
  const usedCodes = new Set(customerProfiles.map(item => item.Code));
  const choices = code ? [code] : ['', ...Object.keys(customerReferences)
    .filter(item => !sharedCustomerCodes.has(item) && !usedCodes.has(item))];
  customerProfileCode.replaceChildren(...choices.map(item =>
    new Option(item ? [item, customerReferences[item]?.FullName || customerReferences[item]?.Name].filter(Boolean).join(' / ') : 'コードなし', item)));
  customerProfileCode.disabled = Boolean(code);
  for (const field of customerProfileForm.querySelectorAll('input, select:not([name=code]), textarea')) {
    field.value = profile?.Fields[field.name] ?? '';
    field.maxLength = 2000;
  }
  const mailSection = document.querySelector('#customer-profile-invoice-mail');
  const templates = profile?.InvoiceMail ?? [];
  mailSection.hidden = !templates.length;
  mailSection.querySelector('div').replaceChildren(...templates.map(mail => {
    const details = previewText('details', '');
    details.append(previewText('summary', [mail.Target, mail.Addressee, mail.To].filter(Boolean).join(' ／ ') || '請求書メール'));
    for (const [label, value] of [['正式客先名', mail.FormalName], ['To', mail.To], ['CC', mail.Cc],
      ['件名', mail.Subject], ['本文', mail.Body], ['特記事項', mail.Notes], ['最終送付日', mail.LastSent]]) {
      if (value) details.append(previewText('p', label + '　' + value));
    }
    return details;
  }));
  faxDestinationList.replaceChildren();
  for (const destination of profile?.FaxDestinations ?? []) addFaxDestinationEditor(destination);
  updateFaxDestinationCount();
  customerProfileList.hidden = true;
  customerProfileForm.hidden = false;
  customerProfilesDialog.classList.add('has-profile-detail');
  document.querySelector('#customer-profile-detail-status').append(customerProfileStatus);
  customerProfileStatus.textContent = '';
  renderCustomerReference();
  renderProfileInvoiceDestinations();
  renderInvoiceSites(profile);
  const companyName = profile?.Fields?.name || customerReferences[code]?.FullName || customerReferences[code]?.Name;
  const heading = document.querySelector('#customer-profile-active-name');
  heading.textContent = [code, companyName].filter(Boolean).join(' ／ ') || '新しい得意先';
  renderCustomerProfiles();
  document.querySelector('main.workspace').scrollTop = 0;
  heading.focus({ preventScroll: true });
  if (!profile) customerProfileForm.elements.namedItem('name').focus();
}

function receiveCustomerProfiles(data) {
  if (data.error) {
    if (customerProfileForm.hidden) customerProfileList.hidden = false;
    customerProfileStatus.textContent = data.error;
    return;
  }
  customerProfiles = data.customerProfiles;
  if (data.profileInvoiceDestinations) profileInvoiceDestinations = data.profileInvoiceDestinations;
  customerReferences = data.customerReferences;
  showCustomerProfileList(data.customerProfileSaved ? '得意先情報を保存しました。' : '');
  if (closingProfileCode && !data.customerProfileSaved) {
    customerProfileQuery.value = closingProfileCode;
    renderCustomerProfiles();
    const found = [...customerProfileResults.querySelectorAll('button')].find(button =>
      button.textContent.startsWith(closingProfileCode + ' / '));
    if (found) {
      const match = customerProfiles.find(profile => profile.Code === closingProfileCode);
      editCustomerProfile(match ?? { Code: closingProfileCode, Fields: {} });
    }
  } else customerProfileQuery.focus();
}

let closingProfileCode = '';
function openCustomerProfiles(forFax = false, registrationCode = '') {
  closingProfileCode = registrationCode;
  document.querySelector('#customer-fax-instructions').hidden = !forFax;
  document.querySelector('#customer-profiles-close').hidden = !forFax && !registrationCode;
  document.querySelector('#customer-destination-filter').hidden = forFax;
  document.querySelector('#customer-destination-register').hidden = forFax;
  document.querySelector('#customer-destination-only').checked = !forFax && !registrationCode;
  customerProfileQuery.value = '';
  customerClosingFilter.value = '';
  customerDeliveryFilter.value = '';
  customerProfileForm.hidden = true;
  customerProfileList.hidden = true;
  customerProfilesDialog.classList.remove('has-profile-detail');
  document.querySelector('#customer-profile-list-status').append(customerProfileStatus);
  customerProfileStatus.textContent = '読み込み中…';
  openBillingPage(customerProfilesDialog);
  setBusy(true);
  host.postMessage({ action: 'customer-profiles' });
}
customerProfilesOpen.addEventListener('click', () => openCustomerProfiles());
customerMasterRefresh.addEventListener('click', () => search({ action: 'customer-master' }));
customerProfileQuery.addEventListener('input', renderCustomerProfiles);
const destinationOnly = document.querySelector('#customer-destination-only');
destinationOnly.addEventListener('change', renderCustomerProfiles);
document.querySelector('#customer-destination-register').addEventListener('click', () => {
  destinationOnly.checked = false;
  customerClosingFilter.value = '';
  customerDeliveryFilter.value = '';
  renderCustomerProfiles();
  customerProfileStatus.textContent = '得意先を検索し、詳細の「郵送先を追加」から登録できます。';
  customerProfileQuery.focus();
});
customerProfileCode.addEventListener('change', () => {
  renderCustomerReference();
  renderProfileInvoiceDestinations();
});
document.querySelector('#customer-profile-new').addEventListener('click', () => editCustomerProfile(null));
for (const button of customerProfileForm.querySelectorAll('[data-profile-section]')) {
  button.addEventListener('click', () => {
    if (busyNow) return;
    const heading = document.getElementById(button.dataset.profileSection + '-title');
    const workspace = document.querySelector('main.workspace');
    const bar = customerProfileForm.querySelector('.customer-profile-editor-bar');
    heading.focus({ preventScroll: true });
    workspace.scrollTop += heading.getBoundingClientRect().top - bar.getBoundingClientRect().bottom - 12;
  });
}
document.querySelector('#customer-profile-back').addEventListener('click', () => {
  const previous = activeCustomerProfile;
  showCustomerProfileList();
  const key = previous?.Id ?? previous?.Code;
  const row = [...customerProfileResults.querySelectorAll('button')].find(button => button.dataset.profileKey === key);
  (row ?? customerProfileQuery).focus();
});
document.querySelector('#customer-profiles-close').addEventListener('click', () => {
  closeBillingPage(customerProfilesDialog);
  if (closingProfileCode && !envelopeBatchDialog.hidden) searchClosingCandidates();
  closingProfileCode = '';
});
customerProfilesDialog.addEventListener('cancel', event => {
  if (busyNow) event.preventDefault();
});
customerProfileForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow) return;
  const invoiceSites = readInvoiceSites();
  const fields = Object.fromEntries(new FormData(customerProfileForm));
  delete fields.code;
  customerProfileStatus.textContent = '保存中…';
  setBusy(true);
  const faxDestinations = [...faxDestinationList.children].map(editor => Object.fromEntries(
    [...editor.querySelectorAll('[data-fax-field]')].map(input => [input.dataset.faxField, input.value.trim()])));
  host.postMessage({ action: 'customer-profile-save', id: activeCustomerProfile?.Id || '',
    code: customerProfileCode.value, fields,
    originalFaxDestinations: activeCustomerProfile?.FaxDestinations ?? [], faxDestinations,
    originalInvoiceSites: activeCustomerProfile?.InvoiceSites ?? [], invoiceSites,
    invoiceDeliveryMethods: readInvoiceMethodsFrom(document.querySelector('#customer-invoice-methods')) });
});

status.textContent = 'AS400への接続を確認しています…';
setBusy(true);
host.postMessage({ action: 'startup-archive-refresh' });
