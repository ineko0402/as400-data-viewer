const faxDialog = document.querySelector('#fax-dialog');
const faxForm = document.querySelector('#fax-form');
const faxPaper = document.querySelector('#fax-paper');
const faxStatus = document.querySelector('#fax-status');
const faxSave = document.querySelector('#fax-save');
const faxPreviewButton = document.querySelector('#fax-preview');
const faxFile = document.querySelector('#fax-file');
let faxPageCount = 0;
let faxConfirmed = false;
let faxPending = false;
let faxSharedPages = '';
let faxDestinations = [];
const faxDestinationChoice = document.querySelector('#fax-destination-choice');
const faxDestinationSelect = faxForm.elements.destination;

function selectedFaxPages() {
  const parts = faxForm.elements.pages.value.normalize('NFKC').split(',');
  const pages = new Set();
  for (const part of parts) {
    const match = /^\s*(\d+)\s*(?:-\s*(\d+)\s*)?$/.exec(part);
    if (!match) return null;
    const first = Number(match[1]);
    const last = Number(match[2] ?? match[1]);
    if (first < 1 || last < first || last > faxPageCount) return null;
    for (let page = first; page <= last; page++) {
      if (pages.has(page)) return null;
      pages.add(page);
    }
  }
  return [...pages];
}

function faxControls() {
  faxPreviewButton.disabled = faxPending || faxPageCount === 0 ||
    (faxDestinationSelect.required && !faxDestinationSelect.value);
  faxSave.disabled = faxPending || !faxConfirmed;
}

function updateFaxCover() {
  const { recipient, fax, date, sender, subject, message } = faxForm.elements;
  const pages = selectedFaxPages();
  const addressee = recipient.value.trim();
  const selected = faxDestinations[Number(faxDestinationSelect.value) - 1];
  const hasHonorific = selected && addressee === faxDestinationName(selected) || /(御中|様|殿|各位)$/.test(addressee);
  const recipientText = hasHonorific ? addressee : addressee + '　御中';
  const details = [
    ['宛先', addressee ? recipientText : ''], ['FAX番号', fax.value], ['送信日', date.value],
    ['送信元', sender.value], ['件名', subject.value], ['送付枚数', pages ? `${pages.length + 1}枚（送付状を含む）` : '']
  ];
  const list = document.createElement('dl');
  for (const [label, value] of details) list.append(previewText('dt', label), previewText('dd', value));
  faxPaper.replaceChildren(previewText('h1', 'FAX送付状'), list, previewText('p', message.value));
  document.querySelector('#fax-cover-summary').textContent = details.filter(([, value]) => value)
    .map(([label, value]) => label + '　' + value).concat(message.value).join('\n');
  return pages;
}

function requestFax(action, fields = {}) {
  faxPending = true;
  faxStatus.textContent = '';
  faxStatus.removeAttribute('data-error');
  setBusy(true);
  host.postMessage({ action, ...fields });
}

function handleFaxResponse(data) {
  if (!faxPending || (!data.fax && !data.error)) return false;
  faxPending = false;
  document.body.classList.remove('fax-print-mode');
  setBusy(false);
  if (data.file) {
    faxConfirmed = false;
    faxPageCount = data.pageCount;
    faxFile.textContent = `${data.file} ／ ${data.pageCount}ページ`;
    faxForm.elements.pages.value = faxSharedPages || (data.pageCount === 1 ? '1' : `1-${data.pageCount}`);
    updateFaxCover();
  }
  faxSharedPages = '';
  if (data.previewed) faxConfirmed = true;
  if (data.error) {
    faxStatus.setAttribute('data-error', '');
    faxStatus.textContent = data.error;
  } else {
    faxStatus.textContent = data.saved ? 'FAX用PDFを保存しました。複合機やPC-FAXから送信してください。' :
      data.previewed ? `PDFビューアーで${data.pages}ページの内容を確認してから保存してください。` : '';
  }
  faxControls();
  return true;
}

function faxDestinationName(destination) {
  return [destination.Recipient, destination.Department, destination.Honorific || '御中'].filter(Boolean).join('　');
}

function fillFaxDestination() {
  const selection = faxDestinations[Number(faxDestinationSelect.value) - 1];
  faxForm.elements.recipient.value = selection ? faxDestinationName(selection) : '';
  faxForm.elements.fax.value = selection?.Number ?? '';
  faxConfirmed = false;
  updateFaxCover();
  faxControls();
}

faxDestinationSelect.addEventListener('change', fillFaxDestination);

function openFaxPreparation(queuedDestination = null) {
  if (busyNow) return;
  faxForm.reset();
  faxPageCount = 0;
  faxConfirmed = false;
  faxStatus.textContent = '';
  faxStatus.removeAttribute('data-error');
  faxFile.textContent = '原稿未選択';
  const profile = customerProfileForm.elements;
  faxDestinations = queuedDestination ? [queuedDestination] : activeCustomerProfile?.FaxDestinations ?? [];
  faxDestinationChoice.hidden = faxDestinations.length === 0;
  faxDestinationSelect.required = faxDestinations.length > 0;
  faxDestinationSelect.replaceChildren(new Option('送付先を選択', ''),
    ...faxDestinations.map((destination, index) =>
      new Option(`${destination.Label} ／ ${destination.Number}`, String(index + 1))),
    new Option('今回のみ手入力', 'manual'));
  if (faxDestinations.length) {
    faxDestinationSelect.value = faxDestinations.length === 1 ? '1' : '';
    fillFaxDestination();
  } else {
    faxForm.elements.recipient.value = profile.recipient.value.trim() || profile.namedItem('name').value.trim() ||
      customerReferences[customerProfileCode.value]?.FullName || customerReferences[customerProfileCode.value]?.Name || '';
    faxForm.elements.fax.value = profile.fax.value;
  }
  const today = new Date();
  faxForm.elements.date.value = [today.getFullYear(), today.getMonth() + 1, today.getDate()]
    .map((part, index) => String(part).padStart(index === 0 ? 4 : 2, '0')).join('-');
  openBillingPage(faxDialog);
  updateFaxCover();
  faxControls();
}
function openFaxFromInvoiceDispatch(destination, pages, sender) {
  openFaxPreparation(destination);
  faxForm.elements.sender.value = sender;
  faxSharedPages = pages;
  requestFax('fax-use-scan');
}

document.querySelector('#customer-fax-open').addEventListener('click', () => openFaxPreparation());
faxForm.addEventListener('input', () => {
  faxConfirmed = false;
  updateFaxCover();
  faxControls();
});

document.querySelector('#fax-pick').addEventListener('click', () => requestFax('fax-pick'));
faxForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow) return;
  const pages = updateFaxCover();
  const number = faxForm.elements.fax.value.normalize('NFKC').trim();
  if ((faxDestinationSelect.required && !faxDestinationSelect.value) || !pages || !/^\+?[0-9() -]+$/.test(number) || number.replace(/\D/g, '').length < 6 ||
      !faxForm.elements.recipient.value.trim() || !faxForm.elements.sender.value.trim()) {
    faxStatus.setAttribute('data-error', '');
    faxStatus.textContent = '宛先、FAX番号、送信元、原稿のページ指定を確認してください。ページは重複せずに指定します。';
    return;
  }
  faxConfirmed = false;
  document.body.classList.add('fax-print-mode');
  requestFax('fax-preview', { pages: pages.join(',') });
});
faxSave.addEventListener('click', () => { if (!busyNow && faxConfirmed) requestFax('fax-save'); });
document.querySelector('#fax-close').addEventListener('click', () => closeBillingPage(faxDialog));
faxDialog.addEventListener('cancel', event => { if (faxPending) event.preventDefault(); });
faxDialog.addEventListener('close', () => {
  faxConfirmed = false;
  faxPageCount = 0;
  faxPaper.replaceChildren();
  document.body.classList.remove('fax-print-mode');
  host.postMessage({ action: 'fax-clear' });
});
