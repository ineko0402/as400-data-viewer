const envelopeDialog = document.querySelector('#envelope-preview');
const envelopeForm = document.querySelector('#envelope-settings');
const envelopeStatus = document.querySelector('#envelope-status');
const envelopeSheet = document.querySelector('#envelope-sheet');
const envelopePaper = document.querySelector('#envelope-paper');
const envelopePrint = document.querySelector('#envelope-print');
const envelopeSettingsKey = 'invoice-envelope-layout-v1';
// Paper dimensions and the recipient's usable area are shared by the preview and print.
const envelopePaperDefinition = { width: 120, height: 235, top: 40, bottom: 150, side: 5, left: 15, contentWidth: 90 };
const envelopePageStyle = document.createElement('style');
envelopePageStyle.textContent = `@media print { @page envelope { size: ${envelopePaperDefinition.width}mm ${envelopePaperDefinition.height}mm; margin: 0; } }`;
document.head.append(envelopePageStyle);
for (const [key, value] of Object.entries(envelopePaperDefinition)) {
  envelopeSheet.style.setProperty('--paper-' + key, value + 'mm');
}
let envelopeDestinations = [];
const envelopePage = document.querySelector('#envelope-page');
const envelopePageLabel = document.querySelector('#envelope-page-label');
let envelopePrintPending = false;
let envelopePrintReady = false;

function layoutEnvelope(sheet, item) {
  const { postalTop, addressTop, nameTop, markTop, addressFont, nameFont, dx, dy, invoice } = envelopeForm.elements;
  const postal = sheet.querySelector('.envelope-postal');
  const address = sheet.querySelector('.envelope-address');
  const name = sheet.querySelector('.envelope-name');
  const mark = sheet.querySelector('.envelope-invoice');
  const addressLines = [item.Address1, item.Address2].filter(Boolean);
  const names = [item.CompanyName, item.DepartmentName, item.ContactName].filter(Boolean);
  const honorific = item.Honorific?.trim();
  if (names.length && honorific && !/(御中|様)$/.test(names[names.length - 1].trimEnd())) {
    names[names.length - 1] += '　' + honorific;
  }
  postal.textContent = (item.PostalCode ?? '').trim().replace(/^〒\s*/, '');
  address.textContent = addressLines.join('\n');
  name.textContent = names.join('\n');
  mark.hidden = !invoice.checked;

  let issue = '';
  if (!envelopeForm.checkValidity()) issue = '印刷レイアウトの数値を入力範囲内にしてください。';
  else if (!item.Address1?.trim() || !names.length) issue = '住所1と宛名を送付先住所録で確認してください。';
  else {
    const scale = 96 / 25.4;
    sheet.style.setProperty('--dx', dx.valueAsNumber + 'mm');
    sheet.style.setProperty('--dy', dy.valueAsNumber + 'mm');
    sheet.style.setProperty('--address-font', addressFont.valueAsNumber + 'pt');
    sheet.style.setProperty('--name-font', nameFont.valueAsNumber + 'pt');
    postal.style.top = postalTop.valueAsNumber + 'mm';
    address.style.top = Math.max(addressTop.valueAsNumber,
      postalTop.valueAsNumber + (postal.textContent ? postal.offsetHeight / scale + 2 : 0)) + 'mm';
    name.style.top = Math.max(nameTop.valueAsNumber, parseFloat(address.style.top) + address.offsetHeight / scale + 4) + 'mm';
    mark.style.top = Math.max(markTop.valueAsNumber, parseFloat(name.style.top) + name.offsetHeight / scale + 3) + 'mm';
    const page = sheet.getBoundingClientRect();
    const blocks = [postal, address, name, mark].filter(block => !block.hidden && block.textContent);
    if (blocks.some(block => {
      const rect = block.getBoundingClientRect();
      return rect.top < page.top + envelopePaperDefinition.top * scale || rect.bottom > page.top + envelopePaperDefinition.bottom * scale ||
        rect.left < page.left + envelopePaperDefinition.side * scale || rect.right > page.right - envelopePaperDefinition.side * scale ||
        block.scrollWidth > block.clientWidth + 1;
    })) issue = '宛名や住所が印刷範囲に収まりません。文字サイズや位置を調整してください。';
  }
  return issue;
}

function renderEnvelope() {
  const selected = Number(envelopePage.value);
  const issues = [];
  envelopePaper.replaceChildren();
  for (const [index, { item, number }] of envelopeDestinations.entries()) {
    const sheet = index === selected ? envelopeSheet : envelopeSheet.cloneNode(true);
    if (sheet !== envelopeSheet) {
      sheet.removeAttribute('id');
      sheet.classList.add('envelope-measure');
      envelopeSheet.after(sheet);
    }
    const issue = layoutEnvelope(sheet, item);
    if (issue) issues.push([number || item.CompanyName, issue].filter(Boolean).join(' ／ '));
    else {
      const paper = sheet.cloneNode(true);
      paper.removeAttribute('id');
      paper.classList.remove('envelope-measure');
      envelopePaper.append(paper);
    }
    if (sheet !== envelopeSheet) sheet.remove();
  }
  const { item, number } = envelopeDestinations[selected];
  document.querySelector('#envelope-destination').textContent = [number, item.Label].filter(Boolean).join(' ／ ');
  const issue = issues.join('\n');
  envelopeStatus.toggleAttribute('data-error', Boolean(issue));
  envelopeStatus.textContent = issue;
  envelopePrintReady = !issue;
  envelopePrint.disabled = !envelopePrintReady || busyNow;
  if (!envelopePrintReady) envelopePaper.replaceChildren();
}

function openEnvelopePreview(item, number) {
  openEnvelopeBatchPreview([{ item, number }]);
}

function openEnvelopeBatchPreview(destinations, fromQueue = false) {
  const step = document.querySelector('#envelope-batch-step-preview');
  step.hidden = !fromQueue;
  step.textContent = `③ プレビュー・印刷 ／ 印刷リスト：${destinations.length}通`;
  envelopeDestinations = destinations;
  envelopePageLabel.hidden = destinations.length === 1;
  envelopePage.replaceChildren(...destinations.map(({ number, item }, index) =>
    new Option(`${index + 1} / ${destinations.length}　${[number, item.Label || item.CompanyName].filter(Boolean).join(' ／ ')}`, String(index))));
  envelopeForm.reset();
  try {
    const settings = JSON.parse(localStorage.getItem(envelopeSettingsKey) ?? '{}');
    for (const field of envelopeForm.querySelectorAll('input')) {
      if (!Object.hasOwn(settings, field.name)) continue;
      if (field.type === 'checkbox') field.checked = Boolean(settings[field.name]);
      else field.value = settings[field.name];
    }
  } catch { envelopeForm.reset(); }
  openBillingPage(envelopeDialog);
  document.body.classList.add('envelope-print-mode');
  renderEnvelope();
  document.fonts.ready.then(() => { if (!envelopeDialog.hidden && !envelopePrintPending) renderEnvelope(); });
}

envelopeForm.addEventListener('submit', event => event.preventDefault());
envelopeForm.addEventListener('input', renderEnvelope);
envelopePage.addEventListener('change', renderEnvelope);
envelopeForm.addEventListener('reset', () => queueMicrotask(() => { if (!envelopeDialog.hidden) renderEnvelope(); }));
document.querySelector('#envelope-save-settings').addEventListener('click', () => {
  if (!envelopeForm.reportValidity()) return;
  const settings = Object.fromEntries([...envelopeForm.querySelectorAll('input')]
    .map(field => [field.name, field.type === 'checkbox' ? field.checked : field.valueAsNumber]));
  try {
    localStorage.setItem(envelopeSettingsKey, JSON.stringify(settings));
    renderEnvelope();
    if (envelopePrintReady) envelopeStatus.textContent = '印刷設定を保存しました。';
  } catch {
    envelopeStatus.textContent = '印刷設定を保存できませんでした。';
    envelopeStatus.setAttribute('data-error', '');
  }
});

envelopePrint.addEventListener('click', () => {
  if (busyNow) return;
  renderEnvelope();
  if (!envelopePrintReady) return;
  envelopePrintPending = true;
  setBusy(true);
  host.postMessage({ action: 'envelope-print' });
});

function handleEnvelopePrintResponse(data) {
  if (!envelopePrintPending || (!data.envelopePrint && !data.error)) return false;
  envelopePrintPending = false;
  setBusy(false);
  renderEnvelope();
  if (data.error) {
    envelopeStatus.textContent = data.error;
    envelopeStatus.setAttribute('data-error', '');
  }
  return true;
}

document.querySelector('#envelope-close').addEventListener('click', () => closeBillingPage(envelopeDialog));
envelopeDialog.addEventListener('cancel', event => { if (envelopePrintPending) event.preventDefault(); });
envelopeDialog.addEventListener('close', () => {
  document.body.classList.remove('envelope-print-mode');
  envelopePaper.replaceChildren();
  envelopeDestinations = [];
});
