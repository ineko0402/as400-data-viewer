const taxSalesForm = document.querySelector('#tax-sales-form');
const taxSalesTabs = document.querySelector('#tax-sales-tabs');
const taxSalesStatus = document.querySelector('#tax-sales-status');
const taxSalesResults = document.querySelector('#tax-sales-results');
const taxSalesExport = document.querySelector('#tax-sales-export');
let taxSalesPending = false;
let taxSalesReport = null;
let taxSalesMonths = 3;

function refreshTaxSalesControls() {
  taxSalesExport.disabled = busyNow || !taxSalesReport;
}

function selectTaxSalesPeriod(months) {
  taxSalesMonths = months;
  document.querySelector('#tax-sales-quarter').setAttribute('aria-pressed', String(months === 3));
  document.querySelector('#tax-sales-year').setAttribute('aria-pressed', String(months === 12));
}

function setTaxSalesPeriod(months) {
  selectTaxSalesPeriod(months);
  const { start, end } = taxSalesForm.elements;
  if (start.value) {
    const [year, month, day] = start.value.split('-').map(Number);
    const targetMonth = month - 1 + months;
    const maxDay = new Date(year, targetMonth + 1, 0).getDate();
    end.value = dateText(new Date(year, targetMonth, day <= maxDay ? day - 1 : maxDay));
  }
  updatePeriodMinimum(taxSalesForm);
  clearTaxSalesReport();
}

function clearTaxSalesReport() {
  taxSalesReport = null;
  taxSalesResults.replaceChildren();
  taxSalesStatus.textContent = '';
  refreshTaxSalesControls();
}

function renderTaxSalesReport() {
  if (!taxSalesReport) return;
  const tab = taxSalesTabs.querySelector('[aria-selected=true]');
  const overseas = tab.dataset.region === 'Overseas';
  const headers = overseas
    ? ['RANK', '得意先コード', '得意先名', ...taxSalesReport.Months, '期間合計', 'グループ']
    : ['得意先コード', '得意先名', ...taxSalesReport.Months, '期間合計'];
  const table = closingTable(headers);
  table.classList.toggle("tax-sales-overseas", overseas);
  const body = table.tBodies[0];
  const rows = taxSalesReport[tab.dataset.region];
  for (const [index, row] of rows.entries()) {
    const entries = [row.Code, row.Name, ...row.Months.map(amount => integerFormat.format(amount)), integerFormat.format(row.Total)];
    if (overseas) {
      entries.unshift(String(index + 1));
      entries.push(row.Group);
    }
    body.append(makeRow('td', entries));
  }
  if (!rows.length) {
    const row = makeRow('td', ['該当する売上がありません。']);
    row.cells[0].colSpan = headers.length;
    body.append(row);
  }
  taxSalesResults.replaceChildren(table);
  taxSalesStatus.textContent = `${taxSalesReport.Start} ～ ${taxSalesReport.End} ／ ${rows.length}件`;
}

function handleTaxSalesResponse(data) {
  if (!taxSalesPending || (!data.taxSales && !data.taxSalesExport && !data.error)) return false;
  taxSalesPending = false;
  setBusy(false);
  if (data.taxSales) {
    taxSalesReport = data.taxSales;
    renderTaxSalesReport();
  } else taxSalesStatus.textContent = data.taxSalesExport ?? data.error;
  refreshTaxSalesControls();
  return true;
}

for (const tab of taxSalesTabs.querySelectorAll('[role=tab]')) {
  tab.addEventListener('click', () => {
    for (const item of taxSalesTabs.querySelectorAll('[role=tab]')) {
      item.setAttribute('aria-selected', String(item === tab));
      item.tabIndex = item === tab ? 0 : -1;
    }
    taxSalesResults.setAttribute('aria-labelledby', tab.id);
    renderTaxSalesReport();
  });
}
bindTabKeys(taxSalesTabs);

taxSalesForm.elements.start.value = dateText(new Date(today.getFullYear(), today.getMonth() - 3, 1));
setTaxSalesPeriod(3);
taxSalesForm.elements.start.addEventListener('input', () => {
  if (taxSalesMonths) setTaxSalesPeriod(taxSalesMonths);
  else {
    updatePeriodMinimum(taxSalesForm);
    clearTaxSalesReport();
  }
});
taxSalesForm.elements.end.addEventListener('input', () => {
  selectTaxSalesPeriod(0);
  clearTaxSalesReport();
});
taxSalesForm.elements.overseasLimit.addEventListener('change', clearTaxSalesReport);
document.querySelector('#tax-sales-quarter').addEventListener('click', () => setTaxSalesPeriod(3));
document.querySelector('#tax-sales-year').addEventListener('click', () => setTaxSalesPeriod(12));
taxSalesForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow) return;
  clearTaxSalesReport();
  const { start, end, overseasLimit } = taxSalesForm.elements;
  taxSalesPending = true;
  setBusy(true);
  taxSalesStatus.textContent = '集計中…';
  host.postMessage({ action: 'tax-sales', start: start.value, end: end.value, overseasLimit: Number(overseasLimit.value) });
});
taxSalesExport.addEventListener('click', () => {
  if (busyNow || !taxSalesReport) return;
  taxSalesPending = true;
  setBusy(true);
  host.postMessage({ action: 'tax-sales-export' });
});
