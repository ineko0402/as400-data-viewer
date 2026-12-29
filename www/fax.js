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
const faxCropKey = 'invoice-fax-crop';
const faxCropEdges = ['top', 'right', 'bottom', 'left'];
const faxCropStatus = document.querySelector('#fax-crop-status');

function readFaxCrop() {
  return Object.fromEntries(faxCropEdges.map(key => [key, faxForm.elements[key].valueAsNumber]));
}

function validFaxCrop(crop) {
  return crop && faxCropEdges.every(key => Number.isInteger(crop[key]) && crop[key] >= 0 && crop[key] <= 99) &&
    crop.top + crop.bottom < 100 && crop.left + crop.right < 100;
}

document.querySelector('#fax-save-crop').addEventListener('click', () => {
  if (busyNow) return;
  const crop = readFaxCrop();
  if (!validFaxCrop(crop)) {
    faxCropStatus.textContent = '各辺は0〜99の整数で、上下・左右の合計はそれぞれ100%未満にしてください。';
    return;
  }
  try {
    localStorage.setItem(faxCropKey, JSON.stringify(crop));
    faxCropStatus.textContent = '切り取り範囲を保存しました。';
  } catch {
    faxCropStatus.textContent = '切り取り範囲を保存できませんでした。';
  }
});

const faxSenderKey = 'invoice-fax-sender';
const faxSenderStatus = document.querySelector('#fax-sender-status');
let faxStandardMessage = '';

function savedFaxSender() {
  try { return localStorage.getItem(faxSenderKey) || ''; }
  catch { return ''; }
}

function applyFaxStandardMessage() {
  const month = faxForm.elements.invoiceMonth.value.split('-')[1];
  const previous = faxStandardMessage;
  faxStandardMessage = `いつもお世話になっております。\n${month ? Number(month) + '月分の' : ''}請求書をFAXにて送付いたします。\n原本は追って郵送いたします。お手数ですが、内容をご確認いただけますと幸いです。`;
  if (!faxForm.elements.message.value || faxForm.elements.message.value === previous)
    faxForm.elements.message.value = faxStandardMessage;
}

document.querySelector('#fax-save-sender').addEventListener('click', () => {
  if (busyNow) return;
  try {
    localStorage.setItem(faxSenderKey, faxForm.elements.sender.value.trim());
    faxSenderStatus.textContent = '発信元の設定を保存しました。';
  } catch {
    faxSenderStatus.textContent = '発信元を保存できませんでした。';
  }
});
let faxDestinations = [];
const faxDestinationChoice = document.querySelector('#fax-destination-choice');
const faxDestinationSelect = faxForm.elements.destination;

function selectedFaxPage() {
  const value = faxForm.elements.pages.value.normalize('NFKC').trim();
  const page = Number(value);
  return /^\d+$/.test(value) && page >= 1 && page <= faxPageCount ? page : null;
}

function faxControls() {
  faxPreviewButton.disabled = faxPending || faxPageCount === 0 ||
    (faxDestinationSelect.required && !faxDestinationSelect.value);
  faxSave.disabled = faxPending || !faxConfirmed;
}

function updateFaxCover() {
  const { recipient, fax, date, sender, subject, message } = faxForm.elements;
  const page = selectedFaxPage();
  const addressee = recipient.value.trim();
  const selected = faxDestinations[Number(faxDestinationSelect.value) - 1];
  const hasHonorific = selected && addressee === faxDestinationName(selected) || /(御中|様|殿|各位)$/.test(addressee);
  const recipientText = hasHonorific ? addressee : addressee + '　御中';
  const cover = document.createElement('article');
  cover.className = 'fax-cover-layout';
  const heading = document.createElement('header');
  const meta = document.createElement('div');
  meta.className = 'fax-cover-meta';
  meta.append(previewText('p', date.value.replaceAll('-', '/')),
    previewText('p', page ? '全1枚（送付状・請求書）' : ''));
  heading.append(previewText('h1', '連絡書'), meta);

  const parties = document.createElement('div');
  parties.className = 'fax-cover-parties';
  const target = document.createElement('div');
  target.append(previewText('p', addressee ? recipientText : ''),
    previewText('p', fax.value ? '宛先FAX：' + fax.value : ''));
  const senderBlock = document.createElement('div');
  senderBlock.className = 'fax-cover-sender';
  senderBlock.append(previewText('strong', '発信元'), previewText('p', sender.value));
  parties.append(target, senderBlock);

  const subjectLine = previewText('p', '件名：' + subject.value);
  subjectLine.className = 'fax-cover-subject';
  const closing = previewText('p', '以上');
  closing.className = 'fax-cover-closing';
  cover.append(heading, parties, subjectLine, previewText('p', message.value), closing);
  faxPaper.replaceChildren(cover);
  document.querySelector('#fax-cover-summary').replaceChildren(cover.cloneNode(true));
  return page;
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
  document.body.classList.remove('fax-print-mode', 'fax-print-half');
  setBusy(false);
  if (data.file) {
    faxConfirmed = false;
    faxPageCount = data.pageCount;
    faxFile.textContent = `${data.file} ／ ${data.pageCount}ページ`;
    const sharedPage = faxSharedPages.normalize('NFKC').trim();
    const note = document.querySelector('#fax-page-note');
    note.hidden = data.pageCount <= 1 || /^\d+$/.test(sharedPage);
    note.textContent = (sharedPage ? '送付準備で指定した範囲は ' + sharedPage + ' です。' : '') +
      'FAXに載せる1ページの番号を入力してください。';
    faxForm.elements.pages.value = /^\d+$/.test(sharedPage) ? sharedPage : data.pageCount === 1 ? '1' : '';
    updateFaxCover();
  }
  faxSharedPages = '';
  if (data.previewed) faxConfirmed = true;
  if (data.error) {
    faxStatus.setAttribute('data-error', '');
    faxStatus.textContent = data.error;
  } else {
    faxStatus.textContent = data.saved ? 'FAX用PDFを保存しました。複合機やPC-FAXから送信してください。' :
      data.previewed ? 'PDFビューアーで送付状と請求書が1枚に収まっていることを確認してください。' : '';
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
  faxCropStatus.textContent = '';
  try {
    const crop = JSON.parse(localStorage.getItem(faxCropKey));
    if (validFaxCrop(crop)) for (const key of faxCropEdges) faxForm.elements[key].value = crop[key];
  } catch { /* Keep the default values when the saved settings cannot be read. */ }
  faxForm.elements.sender.value = savedFaxSender();
  faxSenderStatus.textContent = '';
  applyFaxStandardMessage();
  faxPageCount = 0;
  faxConfirmed = false;
  faxStatus.textContent = '';
  faxStatus.removeAttribute('data-error');
  faxFile.textContent = '原稿未選択';
  document.querySelector('#fax-page-note').hidden = true;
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
function openFaxFromInvoiceDispatch(destination, pages, sender, invoiceMonth) {
  openFaxPreparation(destination);
  if (!faxForm.elements.sender.value) faxForm.elements.sender.value = sender;
  faxForm.elements.invoiceMonth.value = invoiceMonth;
  applyFaxStandardMessage();
  faxSharedPages = pages;
  requestFax('fax-use-scan');
}

document.querySelector('#customer-fax-open').addEventListener('click', () => openFaxPreparation());
faxForm.addEventListener('input', event => {
  if (faxCropEdges.includes(event.target.name)) faxCropStatus.textContent = '';
  if (event.target === faxForm.elements.invoiceMonth) applyFaxStandardMessage();
  faxConfirmed = false;
  updateFaxCover();
  faxControls();
});

document.querySelector('#fax-pick').addEventListener('click', () => requestFax('fax-pick'));
faxForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow) return;
  const page = updateFaxCover();
  const crop = readFaxCrop();
  const number = faxForm.elements.fax.value.normalize('NFKC').trim();
  if ((faxDestinationSelect.required && !faxDestinationSelect.value) || !page || !/^\+?[0-9() -]+$/.test(number) || number.replace(/\D/g, '').length < 6 ||
      !faxForm.elements.recipient.value.trim() || !faxForm.elements.sender.value.trim()) {
    faxStatus.setAttribute('data-error', '');
    faxStatus.textContent = '宛先、FAX番号、送信元、原稿のページ指定を確認してください。原稿は1ページを指定します。';
    return;
  }
  if (!validFaxCrop(crop)) {
    faxStatus.setAttribute('data-error', '');
    faxStatus.textContent = '上下、左右それぞれの切り取りの合計を100%未満にしてください。';
    return;
  }
  faxConfirmed = false;
  document.body.classList.add('fax-print-mode');
  const layout = faxForm.elements.layout.value;
  document.body.classList.toggle('fax-print-half', layout === 'half');
  requestFax('fax-preview', { pages: String(page), layout, ...crop });
});
faxSave.addEventListener('click', () => { if (!busyNow && faxConfirmed) requestFax('fax-save'); });
document.querySelector('#fax-close').addEventListener('click', () => closeBillingPage(faxDialog));
faxDialog.addEventListener('cancel', event => { if (faxPending) event.preventDefault(); });
faxDialog.addEventListener('close', () => {
  faxConfirmed = false;
  faxPageCount = 0;
  faxPaper.replaceChildren();
  document.body.classList.remove('fax-print-mode', 'fax-print-half');
  host.postMessage({ action: 'fax-clear' });
});
