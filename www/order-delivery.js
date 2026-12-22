const orderDeliveryForm = document.querySelector('#order-delivery-form');
const orderDeliveryStatus = document.querySelector('#order-delivery-status');
const orderDeliveryResults = document.querySelector('#order-delivery-results');
let orderDeliveryPending = false;
let orderDeliveryUsesDefault = true;

function clearOrderDelivery() {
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
  const table = closingTable(['客先コード', 'QN', '客先納期', '注文書番号', '仕様番号', '受注残数']);
  const body = table.tBodies[0];
  const quantityFormat = new Intl.NumberFormat('ja-JP', { maximumFractionDigits: 20 });
  for (const row of data.orderDelivery) {
    body.append(makeRow('td', [row.Customer, row.Qn, row.DueDates.join(' ／ '), row.OrderNumbers.join(' ／ '),
      row.Specifications.join(' ／ '), quantityFormat.format(row.Quantity)]));
  }
  if (!body.rows.length) {
    const row = makeRow('td', ['該当する受注残がありません。']);
    row.cells[0].colSpan = 6;
    body.append(row);
  }
  orderDeliveryResults.replaceChildren(table);
  orderDeliveryStatus.textContent = `${data.start} ～ ${data.end} ／ ${data.orderDelivery.length}件`;
  return true;
}

resetOrderDeliveryPeriod();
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
  const { start, end } = Object.fromEntries(new FormData(orderDeliveryForm));
  orderDeliveryPending = true;
  setBusy(true);
  orderDeliveryStatus.textContent = '検索中…';
  host.postMessage({ action: 'order-delivery-report', start, end });
});
