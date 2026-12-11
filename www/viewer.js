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
const ledgerGroups = document.querySelector('#ledger-groups');
const ledgerSave = document.querySelector('#ledger-save');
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
  selectedSales = [];
  invoiceForm.hidden = true;
  invoicePreview.textContent = '';
  head.replaceChildren();
  body.replaceChildren();
  balances.hidden = true;
  ledgerGroups.hidden = true;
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
startDate.value = dateText(shiftYear(today, -1));
endDate.value = dateText(today);
startDate.addEventListener('change', () => {
  if (startDate.value) endDate.value = dateText(shiftYear(new Date(startDate.value + 'T00:00:00'), 1));
});

view.addEventListener('change', () => {
  const sales = view.value === 'receivables';
  const ledger = view.value === 'ledger';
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

document.querySelector('#ledger-preview').addEventListener('click', () => {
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
    host.postMessage({ action: button.dataset.action });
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
    if (data.ledger) alignLedgerAmounts(headers);
    head.replaceChildren(headers);
    const fragment = document.createDocumentFragment();
    for (const [index, values] of data.rows.entries()) {
      const row = makeRow('td', values);
      if (data.invoice) {
        formatSalesRow(row, values);
        addInvoiceSelection(row, values, index);
      }
      if (data.ledger) {
        formatNumberCells(row, values, ledgerAmountFormats);
        alignLedgerAmounts(row);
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
    if (data.ledger) {
      ledgerPreviewReady = data.preview;
      const groupRows = document.createDocumentFragment();
      for (const group of data.groups) groupRows.append(makeRow('td', group));
      ledgerGroups.querySelector('tbody').replaceChildren(groupRows);
      ledgerGroups.hidden = data.rows.length === 0;
      summary.textContent = count + ' ／ 未入金合計 ' + data.total + '円';
      if (data.message === '保存しました') ledgerText.value = '';
    }
  }
  setBusy(false);
});
