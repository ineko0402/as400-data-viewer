const orderDeliveryForm = document.querySelector('#order-delivery-form');
const orderDeliveryStatus = document.querySelector('#order-delivery-status');
const orderDeliveryResults = document.querySelector('#order-delivery-results');
let orderDeliveryPending = false;
let orderDeliveryUsesDefault = true;
let orderDeliveryData = null;
const orderDeliveryColumnKey = 'order-delivery-visible-columns';
const quantityFormat = new Intl.NumberFormat('ja-JP', { maximumFractionDigits: 20 });
const orderDeliveryColumns = [
  ['Customer', '客先コード'], ['Name', '客先名'], ['Qn', 'QN'], ['DueDates', '客先納期'],
  ['OrderNumbers', '注文書番号'], ['Specifications', '仕様番号'], ['Quantity', '受注残数'],
  ['OrderedDates', '受注日'], ['Categories', '受注区分'], ['Statuses', '状態'], ['OrderedQuantity', '受注数量']
];
let savedColumns = null;
try { savedColumns = JSON.parse(localStorage.getItem(orderDeliveryColumnKey)); } catch { /* Use defaults. */ }
const orderDeliveryChoices = new Map(orderDeliveryColumns.map(([key, text], index) => {
  const label = document.createElement('label');
  const choice = document.createElement('input');
  choice.type = 'checkbox';
  choice.checked = Array.isArray(savedColumns) ? savedColumns.includes(key) : index < 7;
  label.append(choice, text);
  document.querySelector('#order-delivery-columns > div').append(label);
  choice.addEventListener('change', () => {
    const visible = [...orderDeliveryChoices].filter(([, item]) => item.checked).map(([field]) => field);
    try { localStorage.setItem(orderDeliveryColumnKey, JSON.stringify(visible)); } catch { /* Still applies to this view. */ }
    if (orderDeliveryData) renderOrderDelivery(orderDeliveryData);
  });
  return [key, choice];
}));

function clearOrderDelivery() {
  orderDeliveryData = null;
  orderDeliveryStatus.textContent = '';
  orderDeliveryResults.replaceChildren();
}

function resetOrderDeliveryPeriod() {
  orderDeliveryUsesDefault = true;
  const now = new Date();
  const next = new Date(now.getFullYear(), now.getMonth(), now.getDate() + 1);
  while (next.getDay() === 0 || next.getDay() === 6) next.setDate(next.getDate() + 1);
  orderDeliveryForm.elements.start.value = dateText(new Date(now.getFullYear(), now.getMonth(), 1));
  orderDeliveryForm.elements.end.value = dateText(next);
  updatePeriodMinimum(orderDeliveryForm);
  clearOrderDelivery();
}

function handleOrderDeliveryResponse(data) {
  if (!orderDeliveryPending || (!data.orderDelivery && !data.error)) return false;
  orderDeliveryPending = false;
  setBusy(false);
  refreshTaxSalesControls();
  if (data.error) {
    orderDeliveryStatus.textContent = data.error;
    return true;
  }
  orderDeliveryData = data;
  renderOrderDelivery(data);
  return true;
}

function renderOrderDelivery(data) {
  const columns = orderDeliveryColumns.filter(([key]) => orderDeliveryChoices.get(key).checked);
  if (!columns.length) {
    orderDeliveryResults.replaceChildren(previewText('p', '表示項目を1つ以上選んでください。'));
    return;
  }
  const table = closingTable(columns.map(([, label]) => label));
  const body = table.tBodies[0];
  for (const row of data.orderDelivery) {
    body.append(makeRow('td', columns.map(([key]) => {
      const value = row[key];
      return Array.isArray(value) ? value.filter(Boolean).join(' ／ ') :
        typeof value === 'number' ? quantityFormat.format(value) : value ?? '';
    })));
  }
  if (!body.rows.length) {
    const row = makeRow('td', ['該当する受注残がありません。']);
    row.cells[0].colSpan = columns.length;
    body.append(row);
  }
  orderDeliveryResults.replaceChildren(table);
  orderDeliveryStatus.textContent = `${data.start}${data.byOrderDate ? '' : ' ～ ' + data.end} ／ ${data.orderDelivery.length}件`;
}

resetOrderDeliveryPeriod();
const orderDateField = orderDeliveryForm.elements.orderDate;
orderDateField.value = dateText(today);
orderDeliveryForm.elements.basis.addEventListener('change', event => {
  const exact = event.target.value === 'ordered';
  orderDateField.disabled = !exact;
  orderDateField.parentElement.hidden = !exact;
  for (const field of [orderDeliveryForm.elements.start, orderDeliveryForm.elements.end]) {
    field.disabled = exact;
    field.parentElement.hidden = exact;
  }
  document.querySelector('#order-delivery-reset').hidden = exact;
});
document.querySelector('#order-delivery-reset').addEventListener('click', resetOrderDeliveryPeriod);
orderDeliveryForm.addEventListener('input', () => {
  orderDeliveryUsesDefault = false;
  updatePeriodMinimum(orderDeliveryForm);
  clearOrderDelivery();
});
orderDeliveryForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow) return;
  if (orderDeliveryUsesDefault) resetOrderDeliveryPeriod();
  else clearOrderDelivery();
  const { start, end, orderDate } = Object.fromEntries(new FormData(orderDeliveryForm));
  orderDeliveryPending = true;
  setBusy(true);
  orderDeliveryStatus.textContent = '検索中…';
  host.postMessage({ action: 'order-delivery-report', start, end, orderDate });
});
