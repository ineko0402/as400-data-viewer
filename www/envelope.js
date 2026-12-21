const envelopeDialog = document.querySelector('#envelope-preview');
const envelopeForm = document.querySelector('#envelope-settings');
const envelopeStatus = document.querySelector('#envelope-status');
const envelopeSheet = document.querySelector('#envelope-sheet');
const envelopePaper = document.querySelector('#envelope-paper');
const envelopePrint = document.querySelector('#envelope-print');
const envelopeSettingsKey = 'invoice-envelope-layout-v1';
let envelopeDestination = null;
let envelopePrintPending = false;
let envelopePrintReady = false;

function renderEnvelope() {
  const { postalTop, addressTop, nameTop, markTop, addressFont, nameFont, dx, dy, invoice } = envelopeForm.elements;
  const postal = envelopeSheet.querySelector('.envelope-postal');
  const address = envelopeSheet.querySelector('.envelope-address');
  const name = envelopeSheet.querySelector('.envelope-name');
  const mark = envelopeSheet.querySelector('.envelope-invoice');
  const item = envelopeDestination;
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

  envelopePrintReady = false;
  envelopePrint.disabled = true;
  envelopePaper.replaceChildren();
  let issue = '';
  if (!envelopeForm.checkValidity()) issue = '印刷レイアウトの数値を入力範囲内にしてください。';
  else if (!item.Address1?.trim() || !names.length) issue = '住所1と宛名を送付先住所録で確認してください。';
  else {
    const scale = 96 / 25.4;
    envelopeSheet.style.setProperty('--dx', dx.valueAsNumber + 'mm');
    envelopeSheet.style.setProperty('--dy', dy.valueAsNumber + 'mm');
    envelopeSheet.style.setProperty('--address-font', addressFont.valueAsNumber + 'pt');
    envelopeSheet.style.setProperty('--name-font', nameFont.valueAsNumber + 'pt');
    postal.style.top = postalTop.valueAsNumber + 'mm';
    address.style.top = Math.max(addressTop.valueAsNumber,
      postalTop.valueAsNumber + (postal.textContent ? postal.offsetHeight / scale + 2 : 0)) + 'mm';
    name.style.top = Math.max(nameTop.valueAsNumber, parseFloat(address.style.top) + address.offsetHeight / scale + 4) + 'mm';
    mark.style.top = Math.max(markTop.valueAsNumber, parseFloat(name.style.top) + name.offsetHeight / scale + 3) + 'mm';
    const page = envelopeSheet.getBoundingClientRect();
    const blocks = [postal, address, name, mark].filter(block => !block.hidden && block.textContent);
    if (blocks.some(block => {
      const rect = block.getBoundingClientRect();
      return rect.top < page.top + 40 * scale || rect.bottom > page.top + 150 * scale ||
        rect.left < page.left + 5 * scale || rect.right > page.right - 5 * scale ||
        block.scrollWidth > block.clientWidth + 1;
    })) issue = '宛名や住所が印刷範囲に収まりません。文字サイズや位置を調整してください。';
  }
  envelopeStatus.toggleAttribute('data-error', Boolean(issue));
  envelopeStatus.textContent = issue;
  envelopePrintReady = !issue;
  envelopePrint.disabled = !envelopePrintReady || busyNow;
  if (envelopePrintReady) {
    const paper = envelopeSheet.cloneNode(true);
    paper.removeAttribute('id');
    envelopePaper.append(paper);
  }
}

function openEnvelopePreview(item, number) {
  envelopeDestination = item;
  envelopeForm.reset();
  try {
    const settings = JSON.parse(localStorage.getItem(envelopeSettingsKey) ?? '{}');
    for (const field of envelopeForm.querySelectorAll('input')) {
      if (!Object.hasOwn(settings, field.name)) continue;
      if (field.type === 'checkbox') field.checked = Boolean(settings[field.name]);
      else field.value = settings[field.name];
    }
  } catch { envelopeForm.reset(); }
  document.querySelector('#envelope-destination').textContent = [number, item.Label].filter(Boolean).join(' ／ ');
  envelopeDialog.showModal();
  document.body.classList.add('envelope-print-mode');
  renderEnvelope();
  document.fonts.ready.then(() => { if (envelopeDialog.open && !envelopePrintPending) renderEnvelope(); });
}

envelopeForm.addEventListener('submit', event => event.preventDefault());
envelopeForm.addEventListener('input', renderEnvelope);
envelopeForm.addEventListener('reset', () => queueMicrotask(() => { if (envelopeDialog.open) renderEnvelope(); }));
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

document.querySelector('#envelope-close').addEventListener('click', () => envelopeDialog.close());
envelopeDialog.addEventListener('cancel', event => { if (envelopePrintPending) event.preventDefault(); });
envelopeDialog.addEventListener('close', () => {
  document.body.classList.remove('envelope-print-mode');
  envelopePaper.replaceChildren();
  envelopeDestination = null;
});
