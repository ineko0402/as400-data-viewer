const invoiceMailDialog = document.querySelector('#invoice-mail-dialog');
const invoiceMailSearch = document.querySelector('#invoice-mail-search');
const invoiceMailCustomer = document.querySelector('#invoice-mail-customer');
const invoiceMailText = document.querySelector('#invoice-mail-text');
const invoiceMailStatus = document.querySelector('#invoice-mail-status');
const invoiceMailCopy = document.querySelector('#invoice-mail-copy');
const invoiceMailCurrency = document.querySelector('#invoice-mail-currency');
const invoiceMailSelection = document.querySelector('#invoice-mail-selection');
const invoiceMailChoices = document.querySelector('#invoice-mail-choices');
let invoiceMailCustomers = [];
let invoiceMailPending = false;

function requestInvoiceMail(action, fields) {
  invoiceMailPending = true;
  setBusy(true);
  invoiceMailSearch.disabled = true;
  invoiceMailCustomer.disabled = true;
  invoiceMailCurrency.disabled = true;
  invoiceMailSelection.disabled = true;
  invoiceMailCopy.disabled = true;
  host.postMessage({ action, ...fields });
}

function previewInvoiceMail(resetSelection = false) {
  invoiceMailText.value = '';
  invoiceMailCopy.disabled = true;
  if (resetSelection) {
    invoiceMailChoices.replaceChildren();
    invoiceMailSelection.hidden = true;
  }
  if (!invoiceMailCustomer.value) {
    invoiceMailStatus.textContent = '得意先を選んでください。';
    return;
  }
  invoiceMailStatus.textContent = '作成中…';
  const request = { index: Number(invoiceMailCustomer.value), version: ledgerData.version, currency: invoiceMailCurrency.value };
  if (!resetSelection) {
    request.selected = [...invoiceMailChoices.querySelectorAll('input:checked')].map(input => Number(input.value));
  }
  requestInvoiceMail('invoice-mail-preview', request);
}

function filterInvoiceMailCustomers() {
  const previous = invoiceMailCustomer.value;
  const term = normalizeCustomerTerm(invoiceMailSearch.value);
  const choices = invoiceMailCustomers.filter(customer => customer.search.includes(term));
  invoiceMailCustomer.replaceChildren(new Option(choices.length ? '得意先を選択' : '該当する得意先がありません', ''),
    ...choices.map(customer => new Option(customer.label, String(customer.index))));
  if (choices.some(customer => String(customer.index) === previous)) invoiceMailCustomer.value = previous;
  if (invoiceMailCustomer.value !== previous) previewInvoiceMail(true);
}

document.querySelector('#invoice-mail-open').addEventListener('click', () => {
  if (busyNow || !ledgerData?.version) return;
  const customers = new Map();
  for (const [index, [name, code]] of ledgerData.rows.entries()) {
    const key = JSON.stringify([code, ['', 'QA', 'QB', 'QG'].includes(code) ? name : '']);
    const label = [code, name].filter(Boolean).join(' ／ ');
    if (!customers.has(key)) customers.set(key, { index, label, search: normalizeCustomerTerm(label) });
  }
  invoiceMailCustomers = [...customers.values()].sort((first, second) => first.label.localeCompare(second.label, 'ja'));
  invoiceMailCustomer.replaceChildren();
  invoiceMailSearch.value = ledgerCustomer.value;
  filterInvoiceMailCustomers();
  if (invoiceMailCustomer.options.length === 2) invoiceMailCustomer.selectedIndex = 1;
  invoiceMailDialog.showModal();
  previewInvoiceMail(true);
  invoiceMailSearch.focus();
});

invoiceMailSearch.addEventListener('input', filterInvoiceMailCustomers);
invoiceMailCustomer.addEventListener('change', () => previewInvoiceMail(true));
invoiceMailCurrency.addEventListener('change', () => previewInvoiceMail());
invoiceMailChoices.addEventListener('change', () => previewInvoiceMail());
for (const [id, checked] of [['invoice-mail-all', true], ['invoice-mail-none', false]]) {
  document.querySelector('#' + id).addEventListener('click', () => {
    for (const input of invoiceMailChoices.querySelectorAll('input')) input.checked = checked;
    previewInvoiceMail();
  });
}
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
  invoiceMailSearch.disabled = false;
  invoiceMailCustomer.disabled = false;
  invoiceMailCurrency.disabled = false;
  invoiceMailSelection.disabled = false;
  if (data.invoiceMailChoices) {
    const existing = new Map([...invoiceMailChoices.querySelectorAll('input')].map(input => [input.value, input]));
    for (const choice of data.invoiceMailChoices) {
      const input = existing.get(String(choice.index));
      if (input) {
        input.nextSibling.textContent = ' ' + choice.text;
      } else {
        const label = document.createElement('label');
        const checkbox = document.createElement('input');
        Object.assign(checkbox, { type: 'checkbox', value: String(choice.index), checked: true });
        label.append(checkbox, ' ' + choice.text);
        invoiceMailChoices.append(label);
      }
    }
    invoiceMailSelection.hidden = data.invoiceMailChoices.length === 0;
    document.querySelector('#invoice-mail-count').textContent =
      `${invoiceMailChoices.querySelectorAll('input:checked').length} / ${data.invoiceMailChoices.length} 件`;
  }
  if (typeof data.invoiceMail === 'string') invoiceMailText.value = data.invoiceMail;
  invoiceMailCopy.disabled = !invoiceMailText.value;
  invoiceMailStatus.textContent = data.error ?? (data.invoiceMailCopied ? 'コピーしました。' : data.invoiceMailStatus ?? '');
  return true;
}
