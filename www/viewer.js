const orderForm = document.querySelector('#orders');
const receivableForm = document.querySelector('#receivables');
const view = document.querySelector('#view');
const startDate = receivableForm.elements.start;
const endDate = receivableForm.elements.end;
const balances = document.querySelector('#balances');
const balanceLabels = ['得意先名', '前月末売掛残', '前回請求', '前々回請求', '前々々回以前'];
const invoiceForm = document.querySelector('#invoice-form');
const invoicePreview = document.querySelector('#invoice-preview');
let selectedSales = [];
const controls = document.querySelectorAll('button');
const status = document.querySelector('#status');
const summary = document.querySelector('#summary');
const head = document.querySelector('#detail-table thead');
const body = document.querySelector('#detail-table tbody');
const ledgerImport = document.querySelector('#ledger-import');
const ledgerText = document.querySelector('#ledger-text');
const ledgerSave = document.querySelector('#ledger-save');
const ledgerTools = document.querySelector('#ledger-tools');
const ledgerReport = document.querySelector('#ledger-report');
const settlement = document.querySelector('#settlement');
const settlementMode = document.querySelector('#settlement-mode');
const settlementTotal = document.querySelector('#settlement-total');
const receiptResult = document.querySelector('#receipt-result');
const pageTitle = document.querySelector('h1');
const ledgerSortColumn = document.querySelector('#ledger-order');
const ledgerSortDirection = document.querySelector('#ledger-direction');
let displayedLedgerRows = [];
const ledgerOrder = new Intl.Collator('ja-JP', { numeric: true });
let ledgerData = null;
let settling = false;
const selectedLedger = new Set();
let ledgerPreviewReady = false;
const host = window.chrome.webview;
let hasRows = false;
let searchLabel = '';

function setBusy(busy) {
  view.disabled = busy;
  ledgerText.disabled = busy;
  for (const input of document.querySelectorAll('.invoice-select input, #invoice-form input')) input.disabled = busy;
  for (const button of controls) {
    button.disabled = busy || (Boolean(button.dataset.action) && !hasRows) ||
      (button === ledgerSave && !ledgerPreviewReady);
  }
  invoiceForm.querySelector('button').disabled = busy || selectedSales.length === 0;
  ledgerSortColumn.disabled = ledgerSortDirection.disabled = busy || !ledgerData;
  for (const input of settlement.querySelectorAll('input, select')) input.disabled = busy;
  for (const input of body.querySelectorAll('.payment-select input')) input.disabled = busy;
  settlement.querySelector('button').disabled = busy || selectedLedger.size === 0;
  settlementMode.disabled = busy || !ledgerData?.version;
  for (const button of document.querySelectorAll('[data-action]')) {
    if (settling) button.disabled = true;
  }
}

function makeRow(tag, values) {
  const row = document.createElement('tr');
  for (const value of values) {
    const cell = document.createElement(tag);
    cell.textContent = value;
    row.append(cell);
  }
  return row;
}

function resetResults() {
  hasRows = false;
  ledgerData = null;
  displayedLedgerRows = [];
  selectedLedger.clear();
  settlement.hidden = true;
  ledgerTools.hidden = true;
  receiptResult.hidden = true;
  document.body.classList.remove('monthly-report');
  pageTitle.textContent = 'AS400 データ閲覧';
  selectedSales = [];
  invoiceForm.hidden = true;
  invoicePreview.textContent = '';
  head.replaceChildren();
  body.replaceChildren();
  balances.hidden = true;
  ledgerPreviewReady = false;
  summary.textContent = '';
}

function dateText(date) {
  return [date.getFullYear(), date.getMonth() + 1, date.getDate()]
    .map(value => String(value).padStart(2, '0')).join('-');
}

function shiftYear(date, years) {
  const year = date.getFullYear() + years;
  const month = date.getMonth();
  const lastDay = new Date(year, month + 1, 0).getDate();
  return new Date(year, month, Math.min(date.getDate(), lastDay));
}

const today = new Date();
settlement.elements.date.value = dateText(today);
ledgerReport.elements.month.value = dateText(new Date(today.getFullYear(), today.getMonth() - 1, 1)).slice(0, 7);
startDate.value = dateText(shiftYear(today, -1));
endDate.value = dateText(today);
startDate.addEventListener('change', () => {
  if (startDate.value) endDate.value = dateText(shiftYear(new Date(startDate.value + 'T00:00:00'), 1));
});

view.addEventListener('change', () => {
  const sales = view.value === 'receivables';
  const ledger = view.value === 'ledger';
  settling = false;
  orderForm.hidden = sales || ledger;
  ledgerImport.hidden = !ledger;
  receivableForm.hidden = !sales;
  resetResults();
  if (ledger) {
    search({ action: 'ledger-load' }, '');
    return;
  }
  status.textContent = sales ? '売上日の期間を指定してください。' : 'QNか客先コードを入力してください。';
  setBusy(false);
});

function search(message, label) {
  resetResults();
  searchLabel = label;
  status.textContent = '検索中…';
  setBusy(true);
  host.postMessage(message);
}

orderForm.addEventListener('submit', event => {
  event.preventDefault();
  const qn = orderForm.elements.qn.value.trim();
  const customer = orderForm.elements.customer.value.trim();
  const label = [qn && 'QN ' + qn, customer && '客先コード ' + customer].filter(Boolean).join(' ／ ');
  search({ action: 'search', qn, customer }, label);
});

receivableForm.addEventListener('submit', event => {
  event.preventDefault();
  const customer = receivableForm.elements.customer.value.trim();
  const start = startDate.value;
  const end = endDate.value;
  const qn = receivableForm.elements.qn.value.trim();
  search({ action: 'receivables', customer, start, end, qn },
    (customer ? '得意先コード ' + customer : '全得意先') + (qn ? ' ／ QN ' + qn : '') + ' ／ ' + start + ' ～ ' + end);
});

function updateInvoicePreview() {
  selectedSales = [];
  const months = new Map();
  for (const checkbox of body.querySelectorAll('.invoice-select input[type="checkbox"]:checked')) {
    const cell = checkbox.closest('td');
    const dollars = cell.querySelector('input[type="number"]').value;
    selectedSales.push({ index: Number(checkbox.value), dollars });
    const month = cell.dataset.month;
    const totals = months.get(month) ?? { book: 0, dollars: 0 };
    totals.book += Number(cell.dataset.book);
    totals.dollars += Number(dollars);
    months.set(month, totals);
  }
  const freight = Number(invoiceForm.elements.freight.value);
  const lines = [...months].sort(([a], [b]) => a.localeCompare(b));
  if (lines.length) lines[0][1].dollars += freight;
  invoicePreview.textContent = lines.map(([month, totals]) =>
    month + '：' + totals.book.toLocaleString('ja-JP') + '円 ／ ' + totals.dollars.toFixed(2) + ' USD'
  ).join('　');
  setBusy(false);
}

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
  cell.append(checkbox, dollars);
  row.prepend(cell);
}

invoiceForm.elements.freight.addEventListener('input', updateInvoicePreview);
invoiceForm.addEventListener('submit', event => {
  event.preventDefault();
  if (!selectedSales.length || selectedSales.some(line => line.dollars === '')) {
    status.textContent = '選択した明細ごとにPDFの商品代金（USD）を入力してください。';
    return;
  }
  const fields = Object.fromEntries(new FormData(invoiceForm));
  setBusy(true);
  host.postMessage({ action: 'invoice-register', ...fields, lines: selectedSales });
});

function refreshSettlementTotal() {
  const selected = [...selectedLedger].map(index => ledgerData.rows[index]);
  const yen = selected.reduce((total, row) => total + Number(row[10]), 0);
  const dollars = selected.reduce((total, row) => total + Number(row[6]), 0);
  settlementTotal.textContent = selected.length + '行 ／ 帳簿残 ' + integerFormat.format(yen) + '円' +
    (selected.length > 0 && selected.every(row => row[6] !== '') ? ' ／ ' + twoDecimalFormat.format(dollars) + ' USD' : '');
  setBusy(false);
}

function renderLedgerDetails() {
  const headers = makeRow('th', ledgerData.headers);
  alignLedgerAmounts(headers);
  if (settling) headers.prepend(makeRow('th', ['選択']).cells[0]);
  head.replaceChildren(headers);
  const query = settlement.elements.customer.value.trim().normalize('NFKC').toLocaleLowerCase('ja-JP');
  const indices = ledgerData.rows.map((_, index) => index).filter(index => {
    if (!settling) return true;
    const row = ledgerData.rows[index];
    return [row[0], row[1]].some(value => value.normalize('NFKC').toLocaleLowerCase('ja-JP').includes(query));
  });
  const byDate = ledgerSortColumn.value === 'date';
  const main = byDate ? 2 : 4;
  const secondary = byDate ? 4 : 2;
  const direction = ledgerSortDirection.value === 'desc' ? -1 : 1;
  indices.sort((a, b) => direction * (ledgerOrder.compare(ledgerData.rows[a][main], ledgerData.rows[b][main]) ||
    ledgerOrder.compare(ledgerData.rows[a][secondary], ledgerData.rows[b][secondary])));
  displayedLedgerRows = indices;

  const fragment = document.createDocumentFragment();
  for (const index of indices) {
    const values = ledgerData.rows[index];
    const row = makeRow('td', values);
    formatNumberCells(row, values, ledgerAmountFormats);
    alignLedgerAmounts(row);
    if (settling) {
      const cell = document.createElement('td');
      cell.className = 'payment-select';
      const checkbox = document.createElement('input');
      checkbox.type = 'checkbox';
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
    }
    fragment.append(row);
  }
  body.replaceChildren(fragment);
  settlement.hidden = !settling;
  settlementMode.setAttribute('aria-pressed', String(settling));
  settlementMode.textContent = settling ? '入金消込モードを終了' : '入金消込モード';
  if (settling) {
    summary.textContent = indices.length.toLocaleString('ja-JP') + '行を表示';
    refreshSettlementTotal();
  } else {
    summary.textContent = ledgerData.rows.length.toLocaleString('ja-JP') + '件 ／ 未入金合計 ' + ledgerData.total + '円';
  }
}

settlementMode.addEventListener('click', () => {
  settling = !settling;
  selectedLedger.clear();
  renderLedgerDetails();
  setBusy(false);
});
settlement.elements.customer.addEventListener('input', () => {
  selectedLedger.clear();
  renderLedgerDetails();
});
for (const control of [ledgerSortColumn, ledgerSortDirection]) {
  control.addEventListener('change', renderLedgerDetails);
}
settlement.addEventListener('submit', event => {
  event.preventDefault();
  if (!selectedLedger.size) return;
  if (!window.confirm('選択した ' + selectedLedger.size + ' 行の帳簿残を全額消し込みますか？')) return;
  setBusy(true);
  host.postMessage({ action: 'ledger-settle', date: settlement.elements.date.value,
    version: ledgerData.version, indexes: [...selectedLedger] });
});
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
  search({ action: 'ledger-report', month }, '');
});

document.querySelector('#ledger-preview').addEventListener('click', () => {
  settling = false;
  search({ action: 'ledger-preview', text: ledgerText.value }, '');
});
document.querySelector('#ledger-load').addEventListener('click', () => {
  search({ action: 'ledger-load' }, '');
});
ledgerSave.addEventListener('click', () => {
  setBusy(true);
  host.postMessage({ action: 'ledger-save' });
});
ledgerText.addEventListener('input', () => {
  ledgerPreviewReady = false;
  setBusy(false);
});

for (const button of document.querySelectorAll('[data-action]')) {
  button.addEventListener('click', () => {
    setBusy(true);
    status.textContent = '';
    const action = button.dataset.action;
    host.postMessage(action === 'csv' && ledgerData ? { action, indexes: displayedLedgerRows } : { action });
  });
}

host.addEventListener('message', ({ data }) => {
  status.textContent = data.error ?? data.message ?? '';
  if (data.invoiceSaved) {
    invoiceForm.elements.number.value = '';
    invoiceForm.elements.shipment.value = '';
    invoiceForm.elements.freight.value = '';
    invoiceForm.elements.freightYen.value = '';
    for (const input of body.querySelectorAll('.invoice-select input[type="checkbox"]')) input.checked = false;
    updateInvoicePreview();
  }
  if (data.rows) {
    hasRows = data.rows.length > 0 && !data.preview;
    const headers = makeRow('th', data.headers);
    if (data.invoice) {
      headers.cells[8].classList.add('amount');
      const column = document.createElement('th');
      column.className = 'invoice-select';
      column.textContent = '登録選択／商品代金 USD';
      headers.prepend(column);
      invoiceForm.hidden = data.rows.length === 0;
      const code = receivableForm.elements.customer.value.trim();
      invoiceForm.elements.customerName.value = ['QA', 'QB', 'QG'].includes(code) ? '' : data.balances?.[0] ?? '';
    }
    if (data.report) for (const cell of [...headers.cells].slice(1)) cell.classList.add('amount');
    head.replaceChildren(headers);
    const fragment = document.createDocumentFragment();
    for (const [index, values] of (data.ledger ? [] : data.rows).entries()) {
      const row = makeRow('td', values);
      if (data.invoice) {
        formatSalesRow(row, values);
        addInvoiceSelection(row, values, index);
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
    const count = data.truncated
      ? '先頭' + data.rows.length.toLocaleString('ja-JP') + '件を表示。条件を絞ると残りを確認できます。'
      : data.rows.length.toLocaleString('ja-JP') + '件';
    summary.textContent = searchLabel + ' ／ ' + count;
    if (data.report) {
      ledgerTools.hidden = false;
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
      selectedLedger.clear();
      ledgerTools.hidden = data.preview;
      if (data.preview) settling = false;
      renderLedgerDetails();
      receiptResult.hidden = !data.receiptMonths;
      receiptResult.textContent = data.receiptMonths
        ? 'AS400転記用（売上月別）：' + data.receiptMonths.map(([month, yen]) => month + ' ' + yen + '円').join(' ／ ')
        : '';
      ledgerPreviewReady = data.preview;
      if (data.message === '保存しました') ledgerText.value = '';
    }
  }
  setBusy(false);
});
