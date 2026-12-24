const invoiceMailDialog = document.querySelector('#invoice-mail-dialog');
const invoiceMailCustomer = document.querySelector('#invoice-mail-customer');
const invoiceMailText = document.querySelector('#invoice-mail-text');
const invoiceMailStatus = document.querySelector('#invoice-mail-status');
const invoiceMailCopy = document.querySelector('#invoice-mail-copy');
const invoiceMailCurrency = document.querySelector('#invoice-mail-currency');
let invoiceMailPending = false;

function requestInvoiceMail(action, fields) {
  invoiceMailPending = true;
  setBusy(true);
  invoiceMailCustomer.disabled = true;
  invoiceMailCurrency.disabled = true;
  host.postMessage({ action, ...fields });
}

function previewInvoiceMail() {
  invoiceMailText.value = '';
  invoiceMailCopy.disabled = true;
  if (!invoiceMailCustomer.value) {
    invoiceMailStatus.textContent = '得意先を選んでください。';
    return;
  }
  invoiceMailStatus.textContent = '作成中…';
  requestInvoiceMail('invoice-mail-preview', { index: Number(invoiceMailCustomer.value), version: ledgerData.version, currency: invoiceMailCurrency.value });
}

document.querySelector('#invoice-mail-open').addEventListener('click', () => {
  if (busyNow || !ledgerData?.version) return;
  const customers = new Map();
  for (const index of displayedLedgerRows) {
    const [name, code] = ledgerData.rows[index];
    const key = JSON.stringify([code, ['', 'QA', 'QB', 'QG'].includes(code) ? name : '']);
    if (!customers.has(key)) customers.set(key, new Option([code, name].filter(Boolean).join(' ／ '), String(index)));
  }
  const choices = [...customers.values()].sort((first, second) => first.text.localeCompare(second.text, 'ja'));
  invoiceMailCustomer.replaceChildren(new Option('得意先を選択', ''), ...choices);
  if (choices.length === 1) invoiceMailCustomer.value = choices[0].value;
  invoiceMailDialog.showModal();
  previewInvoiceMail();
});

invoiceMailCustomer.addEventListener('change', previewInvoiceMail);
invoiceMailCurrency.addEventListener('change', previewInvoiceMail);
invoiceMailCopy.addEventListener('click', () => {
  if (busyNow || !invoiceMailText.value) return;
  requestInvoiceMail('invoice-mail-copy', { text: invoiceMailText.value });
});
document.querySelector('#invoice-mail-close').addEventListener('click', () => invoiceMailDialog.close());
invoiceMailDialog.addEventListener('cancel', event => { if (invoiceMailPending) event.preventDefault(); });

function handleInvoiceMailResponse(data) {
  if (!invoiceMailPending || (typeof data.invoiceMail !== 'string' && !data.invoiceMailCopied && !data.error)) return false;
  invoiceMailPending = false;
  setBusy(false);
  invoiceMailCustomer.disabled = false;
  invoiceMailCurrency.disabled = false;
  if (typeof data.invoiceMail === 'string') invoiceMailText.value = data.invoiceMail;
  invoiceMailCopy.disabled = !invoiceMailText.value;
  invoiceMailStatus.textContent = data.error ?? (data.invoiceMailCopied ? 'コピーしました。' : data.invoiceMailStatus ?? '');
  return true;
}
