const ledgerVoucherPanel = document.querySelector('#ledger-voucher-panel');
const ledgerVoucherResult = document.querySelector('#ledger-voucher-result');
const ledgerVoucherStatus = document.querySelector('#ledger-voucher-status');
const ledgerVoucherPreview = document.querySelector('#ledger-voucher-preview');
const ledgerSettlementSave = document.querySelector('#ledger-settlement-save');
const ledgerSettleToast = document.querySelector('#ledger-settle-toast');
const voucherFields = ['mode', 'depositUsd', 'usdFee', 'rate', 'deposit', 'jpyFee', 'handlingFee'];
let ledgerVoucherPending = '';
let confirmedVoucher = '';
let ledgerToastTimer;
const ledgerAllocations = document.querySelector('#ledger-allocations');
const ledgerAllocationPanel = document.querySelector('#ledger-allocation-panel');

function refreshLedgerAllocations() {
  const selected = [...selectedLedger].filter(index => Number(ledgerData.rows[index][10]) > 0);
  const key = JSON.stringify([ledgerData?.version, selected]);
  ledgerAllocationPanel.hidden = selected.length === 0;
  if (ledgerAllocations.dataset.key === key) return;
  const previous = ledgerAllocations.dataset.version === ledgerData?.version
    ? new Map([...ledgerAllocations.children].map(field => [field.dataset.index, field])) : new Map();
  ledgerAllocations.dataset.key = key;
  ledgerAllocations.dataset.version = ledgerData?.version ?? '';
  const fields = selected.map(index => {
    if (previous.has(String(index))) return previous.get(String(index));
    const row = ledgerData.rows[index];
    const field = document.createElement('fieldset');
    field.dataset.index = index;
    field.append(previewText('legend', [row[4], row[2], integerFormat.format(Number(row[10])) + ' 円'].join(' ／ ')));
    const mode = document.createElement('select');
    mode.append(new Option('全額消込', ''), new Option('一部入金', 'partial'), new Option('売り下げ待ち', 'pending'));
    function amount(label, step, min, max) {
      const input = document.createElement('input');
      Object.assign(input, { type: 'number', step, min, max, required: true, disabled: true });
      input.setAttribute('form', 'settlement');
      const wrapper = previewText('label', label);
      wrapper.hidden = true;
      wrapper.append(input);
      field.append(wrapper);
      return input;
    }
    field.append(mode);
    const yen = amount('残す円額', '1', '1', String(Number(row[10]) - 1));
    const usd = row[6] === '' ? null : amount('残す外貨額（USD）', '0.01', '0', row[6]);
    const reason = previewText('label', '控除理由');
    const original = previewText('label', '元インボイス番号');
    for (const label of [reason, original]) {
      const input = document.createElement('input');
      input.setAttribute('form', 'settlement');
      input.required = true;
      input.disabled = true;
      label.hidden = true;
      label.append(input);
      field.append(label);
    }
    reason.lastChild.name = 'deductionReason';
    original.lastChild.name = 'deductionInvoice';
    field.addEventListener('input', () => {
      for (const input of [yen, usd].filter(Boolean)) {
        input.disabled = !mode.value;
        input.parentElement.hidden = !mode.value;
      }
      for (const label of [reason, original]) {
        label.hidden = mode.value !== 'pending';
        label.lastChild.disabled = label.hidden;
      }
      invalidateLedgerVoucher();
    });
    return field;
  });
  ledgerAllocations.replaceChildren(...fields);
}

function ledgerAllocationRequest() {
  return [...ledgerAllocations.children].flatMap(field => {
    const mode = field.querySelector('select').value;
    if (!mode) return [];
    const [yen, usd] = field.querySelectorAll('input[type=number]');
    return [{ index: Number(field.dataset.index), yen: yen.valueAsNumber, usd: usd?.valueAsNumber ?? null,
      pending: mode === 'pending', reason: field.querySelector('[name=deductionReason]').value,
      originalInvoice: field.querySelector('[name=deductionInvoice]').value }];
  });
}

function ledgerVoucherRequest() {
  return {
    date: settlement.elements.date.value,
    version: ledgerData?.version,
    indexes: [...selectedLedger],
    allocations: ledgerAllocationRequest(),
    voucher: Object.fromEntries(voucherFields.map(key => [key, settlement.elements[key].value]))
  };
}

function refreshLedgerVoucherControls() {
  const method = settlement.elements.mode.value;
  settlement.elements.mode.disabled = busyNow;
  const hasSelection = selectedLedger.size > 0;
  for (const container of ledgerVoucherPanel.querySelectorAll('[data-modes]')) {
    const visible = container.dataset.modes.split(' ').includes(method);
    container.hidden = !visible;
    const field = container.querySelector('input') ?? container;
    field.disabled = busyNow || !visible;
  }
  ledgerVoucherPreview.hidden = !method;
  ledgerVoucherPreview.disabled = busyNow || !hasSelection;
  ledgerSettlementSave.disabled = busyNow || !hasSelection ||
    Boolean(method && confirmedVoucher !== JSON.stringify(ledgerVoucherRequest()));
}

function invalidateLedgerVoucher() {
  refreshLedgerAllocations();
  confirmedVoucher = '';
  ledgerVoucherResult.replaceChildren();
  ledgerVoucherStatus.textContent = '';
  refreshLedgerVoucherControls();
}

function ledgerVoucherTable(voucher) {
  const table = closingTable(['借方', '金額（円）', '貸方', '金額（円）']);
  const debit = [[voucher.Mode === 'usd' ? '外貨預金' : '普通預金', voucher.Deposit]];
  const credit = [['売掛金', voucher.Book]];
  if (voucher.Discount) debit.push(['売上値引', voucher.Discount]);
  if (voucher.ExchangeLoss) debit.push(['為替損', voucher.ExchangeLoss]);
  if (voucher.ExchangeGain) credit.push(['為替益', voucher.ExchangeGain]);
  for (let i = 0; i < Math.max(debit.length, credit.length); i++) {
    const [left, leftAmount] = debit[i] ?? ['', null];
    const [right, rightAmount] = credit[i] ?? ['', null];
    table.tBodies[0].append(makeRow('td', [left, leftAmount == null ? '' : integerFormat.format(leftAmount),
      right, rightAmount == null ? '' : integerFormat.format(rightAmount)]));
  }
  const total = integerFormat.format(voucher.Book + voucher.ExchangeGain);
  table.tBodies[0].append(makeRow('td', ['借方合計', total, '貸方合計', total]));
  return table;
}

function handleLedgerVoucherResponse(data) {
  if (!ledgerVoucherPending) return false;
  if (data.error) {
    ledgerVoucherPending = '';
    ledgerVoucherStatus.textContent = data.error;
    setBusy(false);
    return true;
  }
  if (ledgerVoucherPending === 'preview' && data.voucherPreview) {
    ledgerVoucherPending = '';
    confirmedVoucher = JSON.stringify(ledgerVoucherRequest());
    if (data.ledgerVoucherPreview) ledgerVoucherResult.replaceChildren(ledgerVoucherTable(data.ledgerVoucherPreview));
    ledgerVoucherStatus.textContent = '';
    setBusy(false);
    return true;
  }
  if (ledgerVoucherPending === 'save' && data.ledger) {
    ledgerVoucherPending = '';
    for (const key of ['depositUsd', 'usdFee', 'deposit', 'jpyFee', 'handlingFee']) settlement.elements[key].value = '';
    try { settlement.elements.rate.value = localStorage.getItem(internalRateKey) ?? '155'; } catch { /* Keep the current rate. */ }
    ledgerSettleToast.textContent = data.message || '入金済みに保存しました。';
    data.message = '';
    ledgerSettleToast.hidden = false;
    clearTimeout(ledgerToastTimer);
    ledgerToastTimer = setTimeout(() => { ledgerSettleToast.hidden = true; }, 4200);
  }
  return false;
}

const internalRateKey = 'ledger-internal-usd-rate';
try { settlement.elements.rate.value = localStorage.getItem(internalRateKey) ?? '155'; }
catch { /* The default rate can still be edited. */ }
document.querySelector('#ledger-rate-save').addEventListener('click', () => {
  const field = settlement.elements.rate;
  if (!field.reportValidity() || !(field.valueAsNumber > 0)) {
    ledgerVoucherStatus.textContent = '社内レートに0より大きい値を入力してください。';
    return;
  }
  try {
    localStorage.setItem(internalRateKey, field.value);
    ledgerVoucherStatus.textContent = '社内レートを登録しました。';
  } catch { ledgerVoucherStatus.textContent = '社内レートを保存できませんでした。'; }
});

for (const field of [...settlement.elements].filter(field => field.matches('select, input')))
  field.addEventListener('input', invalidateLedgerVoucher);

ledgerVoucherPreview.addEventListener('click', () => {
  if (busyNow || !selectedLedger.size || !settlement.reportValidity()) return;
  const request = ledgerVoucherRequest();
  ledgerVoucherPending = 'preview';
  setBusy(true);
  host.postMessage({ action: 'ledger-settle-preview', ...request });
});
settlement.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow || !selectedLedger.size || ledgerSettlementSave.disabled) return;
  const request = ledgerVoucherRequest();
  ledgerVoucherPending = 'save';
  setBusy(true);
  host.postMessage({ action: 'ledger-settle', ...request });
});
refreshLedgerVoucherControls();

const ledgerDeductionDialog = document.querySelector('#ledger-deduction-dialog');
const ledgerDeductionForm = document.querySelector('#ledger-deduction-form');
const ledgerDeductionDifference = document.querySelector('#ledger-deduction-difference');
let ledgerDeduction;

function openLedgerDeduction(deduction, match) {
  ledgerDeduction = { deduction, match, version: ledgerData.version };
  const { yen, credit } = ledgerDeductionForm.elements;
  yen.disabled = match;
  credit.disabled = !match;
  yen.parentElement.hidden = match;
  credit.parentElement.hidden = !match;
  yen.value = deduction.yen;
  const row = ledgerData.rows[deduction.index];
  document.querySelector('#ledger-deduction-description').textContent =
    [row[0], deduction.invoice, integerFormat.format(deduction.yen) + ' 円'].join(' ／ ');
  credit.replaceChildren(new Option('売り下げ明細を選択', ''));
  if (match) {
    ledgerData.rows.forEach((item, index) => {
      const sameCustomer = item[1] === row[1] &&
        (!['', 'QA', 'QB', 'QG'].includes(row[1]) || item[0] === row[0]);
      if (sameCustomer && !item[8] && Number(item[3]) < 0 && Number(item[9]) === 0)
        credit.add(new Option([item[2], item[4], integerFormat.format(Number(item[3])) + ' 円'].join(' ／ '), String(index)));
    });
  }
  updateLedgerDeductionDifference();
  ledgerDeductionDialog.showModal();
}

function updateLedgerDeductionDifference() {
  const value = ledgerDeductionForm.elements.credit.value;
  const difference = value === '' ? 0 : ledgerDeduction.deduction.yen + Number(ledgerData.rows[Number(value)][3]);
  ledgerDeductionDifference.textContent = difference ? '差額 ' + integerFormat.format(difference) + ' 円' : '';
  document.querySelector('#ledger-deduction-save').disabled = difference !== 0;
}

ledgerDeductionForm.elements.credit.addEventListener('change', updateLedgerDeductionDifference);
document.querySelector('#ledger-deduction-close').addEventListener('click', () => ledgerDeductionDialog.close());
ledgerDeductionForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow || ledgerDeduction.version !== ledgerData.version) return;
  const { deduction, match, version } = ledgerDeduction;
  const fields = ledgerDeductionForm.elements;
  ledgerDeductionDialog.close();
  setBusy(true);
  host.postMessage({ action: match ? 'ledger-deduction-match' : 'ledger-deduction-edit', index: deduction.index,
    version, ...(match ? { credit: Number(fields.credit.value) } : { yen: fields.yen.valueAsNumber }) });
});
