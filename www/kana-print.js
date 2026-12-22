const kanaPrintPage = document.querySelector('#kana-print');
const kanaPrintQuery = document.querySelector('#kana-print-query');
const kanaPrintSelection = document.querySelector('#kana-print-selection');
const kanaPrintForm = document.querySelector('#kana-print-layout form');
const kanaPrintPreview = document.querySelector('#kana-print-preview');
const kanaPrintStatus = document.querySelector('#kana-print-status');
const kanaPrintExecute = document.querySelector('#kana-print-execute');
const kanaPrintDefaults = { fontSize: 7, groups: 8, rowHeight: 3.1, codeWidth: 6, nameWidth: 20, detailWidth: 6 };
const kanaPrintLayoutKey = 'customer-kana-print-layout-v1';
const kanaPrintCollator = new Intl.Collator('ja-JP', { numeric: true });
let kanaPrintEntries = [];
let kanaPrintSelected = new Set();
let kanaPrintPending = false;

function kanaPrintReading(value) {
  return (value ?? '').trim().normalize('NFKC').replace(/[ァ-ヶ]/g,
    letter => String.fromCharCode(letter.charCodeAt(0) - 0x60));
}

function kanaPrintVisibleEntries() {
  const query = kanaPrintReading(kanaPrintQuery.value).toLowerCase();
  return kanaPrintEntries.filter(entry =>
    [entry.code, entry.name, entry.reading].some(value => kanaPrintReading(value).toLowerCase().includes(query)));
}

function renderKanaPrintSelection() {
  const visible = kanaPrintVisibleEntries();
  kanaPrintSelection.replaceChildren(...visible.map(entry => {
    const label = document.createElement('label');
    const checkbox = document.createElement('input');
    checkbox.type = 'checkbox';
    checkbox.checked = kanaPrintSelected.has(entry);
    checkbox.addEventListener('change', () => {
      if (checkbox.checked) kanaPrintSelected.add(entry);
      else kanaPrintSelected.delete(entry);
      updateKanaPrintSelection();
    });
    label.append(checkbox, [entry.code || 'コードなし', entry.name, entry.closing || '締日未設定',
      entry.reading || 'ふりがな未登録'].join(' ／ '));
    return label;
  }));
  if (!visible.length) kanaPrintSelection.append(previewText('p', '該当する得意先がありません。'));
  document.querySelector('#kana-print-count').textContent =
    `表示 ${visible.length}件 ／ 印刷対象 ${kanaPrintSelected.size}件`;
}

function updateKanaPrintSelection() {
  document.querySelector('#kana-print-count').textContent =
    `表示 ${kanaPrintVisibleEntries().length}件 ／ 印刷対象 ${kanaPrintSelected.size}件`;
  if (!kanaPrintPreview.hidden) renderKanaPrintPreview();
}

function kanaPrintLayout() {
  const layout = Object.fromEntries([...kanaPrintForm.elements]
    .filter(field => field.type === 'number').map(field => [field.name, field.valueAsNumber]));
  const width = masterPrintGroupWidth(layout) * layout.groups + (layout.groups - 1) * 1.6;
  const message = width > 281.00001 ? '組数と列幅の合計がA4横の印刷幅（281 mm）を超えています。' : '';
  kanaPrintForm.elements.nameWidth.setCustomValidity(message);
  if (!kanaPrintForm.checkValidity()) {
    kanaPrintStatus.textContent = message || '印刷レイアウトの値を確認してください。';
    return null;
  }
  return layout;
}

function kanaPrintData() {
  return {
    printTitle: '得意先名一覧（五十音順）',
    headers: ['コード', '社名', '締日'],
    useFullName: true,
    printRows: kanaPrintEntries.filter(entry => kanaPrintSelected.has(entry))
      .map(entry => [entry.code, entry.name, entry.closing])
  };
}

function renderKanaPrintPreview() {
  kanaPrintPreview.hidden = false;
  kanaPrintPreview.replaceChildren();
  kanaPrintExecute.disabled = true;
  const layout = kanaPrintLayout();
  if (!layout) return;
  if (!kanaPrintSelected.size) {
    kanaPrintStatus.textContent = '印刷対象を選択してください。';
    return;
  }
  renderMasterPrint(kanaPrintPreview, kanaPrintData(), layout);
  kanaPrintExecute.disabled = false;
  const clipping = layout.rowHeight * 72 / 25.4 < layout.fontSize + 1;
  kanaPrintStatus.textContent = `A4横 ${kanaPrintPreview.children.length}ページ ／ ${kanaPrintSelected.size}件` +
    (clipping ? ' ／ 行の高さが小さいため、文字が切れる場合があります。' : '');
}

document.querySelector('#kana-print-open').addEventListener('click', () => {
  if (busyNow || !kanaPrintPage.hidden) return;
  kanaPrintEntries = customerProfileEntries().filter(entry => entry.name).map(entry => ({
    code: entry.code,
    name: entry.profile.Fields.shortName?.trim() || entry.name,
    reading: kanaPrintReading(entry.profile.Fields.kana),
    closing: entry.actualClosing || entry.asClosing
  })).sort((first, second) =>
    Number(!first.reading) - Number(!second.reading) ||
    kanaPrintCollator.compare(first.reading, second.reading) ||
    kanaPrintCollator.compare(first.name, second.name) || kanaPrintCollator.compare(first.code, second.code));
  kanaPrintSelected = new Set(kanaPrintEntries);
  kanaPrintQuery.value = '';
  let saved = null;
  try { saved = JSON.parse(localStorage.getItem(kanaPrintLayoutKey)); } catch { /* Use the default layout. */ }
  for (const [name, value] of Object.entries(kanaPrintDefaults))
    kanaPrintForm.elements[name].value = saved?.[name] ?? value;
  kanaPrintForm.elements.nameWidth.setCustomValidity('');
  kanaPrintPreview.hidden = true;
  kanaPrintPreview.replaceChildren();
  kanaPrintStatus.textContent = '';
  kanaPrintExecute.disabled = true;
  renderKanaPrintSelection();
  openBillingPage(kanaPrintPage);
});

kanaPrintQuery.addEventListener('input', renderKanaPrintSelection);
for (const [id, selected] of [['kana-print-select', true], ['kana-print-deselect', false]]) {
  document.getElementById(id).addEventListener('click', () => {
    for (const entry of kanaPrintVisibleEntries()) {
      if (selected) kanaPrintSelected.add(entry);
      else kanaPrintSelected.delete(entry);
    }
    renderKanaPrintSelection();
    updateKanaPrintSelection();
  });
}
kanaPrintForm.addEventListener('input', () => {
  kanaPrintForm.elements.nameWidth.setCustomValidity('');
  if (!kanaPrintPreview.hidden) renderKanaPrintPreview();
});
kanaPrintForm.addEventListener('submit', event => {
  event.preventDefault();
  const layout = kanaPrintLayout();
  if (!layout) return;
  try {
    localStorage.setItem(kanaPrintLayoutKey, JSON.stringify(layout));
    kanaPrintStatus.textContent = '印刷レイアウトを保存しました。';
  } catch {
    kanaPrintStatus.textContent = 'このPCに印刷レイアウトを保存できませんでした。';
  }
});
document.querySelector('#kana-print-show').addEventListener('click', () => {
  renderKanaPrintPreview();
  if (!kanaPrintExecute.disabled) kanaPrintPreview.scrollIntoView({ block: 'nearest' });
});
kanaPrintExecute.addEventListener('click', () => {
  if (busyNow || !kanaPrintSelected.size) return;
  const layout = kanaPrintLayout();
  if (!layout) return;
  prepareMasterPrint(kanaPrintData(), layout);
  masterPrint.classList.add('kana-print-output');
  kanaPrintPending = true;
  setBusy(true);
  host.postMessage({ action: 'kana-print' });
});

function handleKanaPrintResponse(data) {
  if (!kanaPrintPending || (!data.kanaPrint && !data.error)) return false;
  kanaPrintPending = false;
  setBusy(false);
  kanaPrintExecute.disabled = !kanaPrintSelected.size;
  if (data.error) kanaPrintStatus.textContent = data.error;
  return true;
}

document.querySelector('#kana-print-close').addEventListener('click', () => closeBillingPage(kanaPrintPage));
kanaPrintPage.addEventListener('close', () => {
  masterPrint.classList.remove('kana-print-output');
  document.body.classList.remove('master-print-mode');
  masterPrint.replaceChildren();
  masterPaper.textContent = '';
});
