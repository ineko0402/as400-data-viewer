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

function ledgerVoucherRequest() {
  return {
    date: settlement.elements.date.value,
    version: ledgerData?.version,
    indexes: [...selectedLedger],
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
