const ledgerForecastTools = document.querySelector('#ledger-forecast-tools');
const ledgerForecastSearch = document.querySelector('#ledger-forecast-search');
const ledgerForecastRegistered = document.querySelector('#ledger-forecast-registered');
const ledgerAgingForm = document.querySelector('#ledger-aging-form');
const ledgerRulesForm = document.querySelector('#ledger-rules-form');
const ledgerRuleRows = document.querySelector('#ledger-rule-rows');
const ledgerDateForm = document.querySelector('#ledger-date-form');
let paymentForecast;
let ledgerDateTarget;
let ledgerSettingsPending;

function submitLedgerSettings(form, action, fields) {
  if (busyNow) return;
  ledgerSettingsPending = { form, action };
  form.querySelector('[role=alert]').textContent = '';
  setBusy(true);
  for (const field of form.elements) field.disabled = true;
  host.postMessage({ action, ...fields });
}

const productForm = document.querySelector('#product-form');
function openProductEditor(index, pending) {
  const row = ledgerData.rows[index];
  const version = ledgerData.version;
  document.querySelector('#product-context').textContent =
    [row[0], row[4], row[2].slice(0, 7), '加算する運賃 ' + (pending.freight || '0') + ' USD'].join(' ／ ');
  const body = document.querySelector('#product-lines');
  body.replaceChildren();
  for (const line of pending.lines) {
    const detail = makeRow('td', [line.qn, line.order, line.date, integerFormat.format(Number(line.book))]);
    detail.cells[3].classList.add('amount');
    const input = document.createElement('input');
    Object.assign(input, { type: 'number', step: '0.01', required: true, value: line.dollars });
    input.setAttribute('aria-label', 'QN ' + line.qn + ' の商品代金 USD');
    detail.insertCell().append(input);
    body.append(detail);
  }
  productForm.onsubmit = event => {
    event.preventDefault();
    const lines = [...body.querySelectorAll('input')].map(input => ({ dollars: input.value }));
    submitLedgerSettings(productForm, 'invoice-product-save', { index, version, lines });
  };
  productForm.querySelector('[role=alert]').textContent = '';
  productForm.closest('dialog').showModal();
  [...body.querySelectorAll('input')].find(input => !input.value)?.focus();
}

for (const button of document.querySelectorAll('[data-ledger-dialog-close]'))
  button.onclick = () => { if (!busyNow) button.closest('dialog').close(); };
for (const form of [ledgerAgingForm, ledgerRulesForm, ledgerDateForm, productForm]) {
  form.closest('dialog').addEventListener('cancel', event => {
    if (ledgerSettingsPending) event.preventDefault();
  });
}

document.querySelector('#ledger-aging-open').onclick = () => {
  const aging = ledgerData?.aging ?? { Yellow: 5, Orange: 8 };
  ledgerAgingForm.elements.yellow.value = aging.Yellow;
  ledgerAgingForm.elements.orange.value = aging.Orange;
  ledgerAgingForm.querySelector('[role=alert]').textContent = '';
  ledgerAgingForm.closest('dialog').showModal();
};
ledgerAgingForm.onsubmit = event => {
  event.preventDefault();
  submitLedgerSettings(ledgerAgingForm, 'ledger-aging-save', { aging: {
    Yellow: ledgerAgingForm.elements.yellow.valueAsNumber, Orange: ledgerAgingForm.elements.orange.valueAsNumber
  } });
};

function addPaymentRule(rule = { Code: '', Days: 0, Months: 0, Day: 0, Notes: '' }) {
  const row = document.createElement('fieldset');
  for (const [key, title, min, max] of [
    ['Code', '得意先コード'], ['Days', '日数補正', -366, 366], ['Months', '月シフト', -120, 120],
    ['Day', '日シフト', 0, 31], ['Notes', '備考']
  ]) {
    const label = previewText('label', title);
    const input = document.createElement('input');
    Object.assign(input, { name: key, value: rule[key], required: key !== 'Notes' });
    if (min !== undefined) Object.assign(input, { type: 'number', min, max, step: 1 });
    if (key === 'Code') input.maxLength = 2;
    label.append(input);
    row.append(label);
  }
  row.append(closingButton('削除', () => row.remove()));
  ledgerRuleRows.append(row);
}

document.querySelector('#ledger-rules-open').onclick = () => {
  ledgerRuleRows.replaceChildren();
  paymentForecast.Rules.forEach(addPaymentRule);
  ledgerRulesForm.querySelector('[role=alert]').textContent = '';
  ledgerRulesForm.closest('dialog').showModal();
};
document.querySelector('#ledger-rule-add').onclick = () => addPaymentRule();
ledgerRulesForm.onsubmit = event => {
  event.preventDefault();
  const rules = [...ledgerRuleRows.children].map(row => Object.fromEntries(
    [...row.querySelectorAll('input')].map(input => [input.name, input.type === 'number' ? input.valueAsNumber : input.value])));
  submitLedgerSettings(ledgerRulesForm, 'ledger-rules-save', { rules });
};

function openLedgerDateEditor(target) {
  ledgerDateTarget = target;
  document.querySelector('#ledger-date-title').textContent = target.shipment ? '出荷日を修正' : '入金予定日を変更';
  document.querySelector('#ledger-date-description').textContent = target.description;
  document.querySelector('#ledger-date-clear').textContent = target.shipment ? '出荷日を空欄にする' : '自動計算に戻す';
  ledgerDateForm.elements.date.value = target.date || '';
  ledgerDateForm.querySelector('[role=alert]').textContent = '';
  ledgerDateForm.closest('dialog').showModal();
}

function saveLedgerDate(date) {
  const { index, version, shipment } = ledgerDateTarget;
  submitLedgerSettings(ledgerDateForm, shipment ? 'ledger-shipment-date' : 'ledger-forecast-date', { index, version, date });
}
ledgerDateForm.onsubmit = event => { event.preventDefault(); saveLedgerDate(ledgerDateForm.elements.date.value); };
document.querySelector('#ledger-date-clear').onclick = () => saveLedgerDate('');

function renderPaymentForecast() {
  const term = normalizeCustomerTerm(ledgerForecastSearch.value);
  const registered = new Set(paymentForecast.Rules.map(rule => normalizeCustomerTerm(rule.Code)));
  const groups = paymentForecast.groups.filter(group =>
    (!ledgerForecastRegistered.checked || registered.has(normalizeCustomerTerm(group.Code))) &&
    [group.Code, group.Customer].some(value => normalizeCustomerTerm(value).includes(term)));
  head.replaceChildren(makeRow('th', ['得意先コード', '得意先名', '入金予定月', '帳簿残（円）', '外貨残（USD）', '明細']));
  body.replaceChildren();
  const customerGroups = new Map();
  for (const group of groups) {
    const key = JSON.stringify([group.Code, group.Customer]);
    if (!customerGroups.has(key)) customerGroups.set(key, []);
    customerGroups.get(key).push(group);
  }
  for (const customer of customerGroups.values()) {
    for (const group of customer) {
      const row = makeRow('td', [group.Code, group.Customer, group.Month ?? '予定日未確定',
        integerFormat.format(group.yen), group.usd == null ? '—' :
          twoDecimalFormat.format(group.usd) + (group.usdIncomplete ? '（判明分）' : ''), '']);
      row.cells[3].classList.add('amount');
      row.cells[4].classList.add('amount');
      const details = document.createElement('details');
      details.append(previewText('summary', `${group.details.length}件`));
      const table = closingTable(['インボイス', '出荷日', '入金予定日', '帳簿残（円）', '外貨残（USD）', '操作']);
      for (const item of group.details) {
        const detail = makeRow('td', [item.Invoice || 'インボイス不明', item.ShipmentDate || '—',
          (item.date ?? '未確定') + (item.manual ? '（手入力）' : ''), integerFormat.format(item.yen),
          item.usd == null ? '—' : twoDecimalFormat.format(item.usd), '']);
        detail.cells[5].append(closingButton('予定日を変更', () => openLedgerDateEditor({
          index: item.index, version: paymentForecast.version, date: item.date,
          description: [item.Customer, item.Invoice, item.ShipmentDate].filter(Boolean).join(' ／ ')
        })));
        table.tBodies[0].append(detail);
      }
      details.append(table);
      row.cells[5].classList.add('forecast-count');
      row.cells[5].dataset.count = details.querySelector('summary').textContent;
      row.cells[5].append(details);
      body.append(row);
    }
    const known = customer.filter(group => group.usd != null);
    const subtotal = makeRow('td', ['', customer[0].Customer + ' 小計', '',
      integerFormat.format(customer.reduce((sum, group) => sum + group.yen, 0)),
      known.length ? twoDecimalFormat.format(known.reduce((sum, group) => sum + group.usd, 0)) +
        (customer.some(group => group.usdIncomplete) ? '（判明分）' : '') : '—', '']);
    subtotal.className = 'ledger-receipt-day-total';
    subtotal.cells[3].classList.add('amount');
    subtotal.cells[4].classList.add('amount');
    body.append(subtotal);
  }
  summary.textContent = '入金予定 ／ ' + customerGroups.size + '社 ／ ' + groups.length + '件';
  setBusy(busyNow);
  if (!groups.length) showTableMessage(term ? '該当する得意先がありません。' :
    ledgerForecastRegistered.checked ? 'ルール登録済みの得意先に入金予定の対象明細がありません。' :
      '入金予定の対象明細がありません。');
}
ledgerForecastSearch.addEventListener('input', renderPaymentForecast);
ledgerForecastRegistered.addEventListener('change', renderPaymentForecast);

function handleLedgerForecastResponse(data) {
  if (ledgerSettingsPending && (data.error || data.ledger || data.ledgerForecast)) {
    const { form } = ledgerSettingsPending;
    ledgerSettingsPending = undefined;
    for (const field of form.elements) field.disabled = false;
    if (data.error) {
      form.querySelector('[role=alert]').textContent = data.error;
      setBusy(false);
      return true;
    }
    form.closest('dialog').close();
  }
  if (!data.ledgerForecast) return false;
  tableRequestPending = false;
  paymentForecast = data;
  ledgerTools.hidden = false;
  ledgerForecastTools.hidden = false;
  ledgerCustomer.parentElement.hidden = true;
  ledgerReport.hidden = true;
  ledgerEditTools.hidden = true;
  document.querySelector('#invoice-mail-open').hidden = true;
  renderPaymentForecast();
  setBusy(false);
  return true;
}
