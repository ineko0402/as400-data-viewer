const envelopeBatchDialog = document.querySelector('#envelope-batch');
const envelopeBatchForm = document.querySelector('#envelope-batch-form');
const envelopeBatchStatus = document.querySelector('#envelope-batch-status');
const envelopeBatchResults = document.querySelector('#envelope-batch-results');
const envelopeBatchPreview = document.querySelector('#envelope-batch-preview');
let envelopeBatchPending = false;
let envelopeClosingDays = null;
let envelopeSelections = [];

function updateEnvelopeBatchPeriod() {
  const { month, closing, start, end } = envelopeBatchForm.elements;
  if (!month.value || !closing.value) return;
  const [year, currentMonth] = month.value.split('-').map(Number);
  const day = Number(closing.value);
  const close = (monthNumber) => new Date(year, monthNumber - 1,
    Math.min(day, new Date(year, monthNumber, 0).getDate()));
  const first = close(currentMonth - 1);
  first.setDate(first.getDate() + 1);
  const iso = date => [date.getFullYear(), date.getMonth() + 1, date.getDate()]
    .map((part, index) => String(part).padStart(index === 0 ? 4 : 2, '0')).join('-');
  start.value = iso(first);
  end.value = iso(close(currentMonth));
}

function clearEnvelopeBatchResults() {
  envelopeSelections = [];
  envelopeBatchResults.replaceChildren();
  envelopeBatchStatus.textContent = '';
  envelopeBatchPreview.disabled = true;
}

function updateEnvelopeClosingDays() {
  const { source, closing } = envelopeBatchForm.elements;
  const choices = envelopeClosingDays?.[source.value] ?? [];
  const prior = closing.value;
  closing.replaceChildren(new Option('締め日を選択', ''), ...choices.map(day =>
    new Option(day === '31' ? '月末' : day + '日', day)));
  if (choices.includes(prior)) closing.value = prior;
  updateEnvelopeBatchPeriod();
}

function selectedBatchDestinations() {
  return [...new Map(envelopeSelections.filter(({ checkbox }) => checkbox.checked)
    .map(({ destination }) => [destination.item.DestinationUuid, destination])).values()];
}

function refreshEnvelopeBatchSelection() {
  const count = selectedBatchDestinations().length;
  envelopeBatchPreview.disabled = !count || busyNow;
  envelopeBatchPreview.textContent = count ? `選んだ送付先 ${count}通をプレビュー` : '選んだ送付先をプレビュー';
}

function renderEnvelopeCandidates(groups) {
  clearEnvelopeBatchResults();
  const fragment = document.createDocumentFragment();
  for (const { customer, destinations, orders } of groups) {
    const section = document.createElement('section');
    const title = [customer.Code, customer.Name, customer.BillingCategory,
      customer.Delivery || '送付方法未設定'].filter(Boolean).join(' ／ ');
    section.append(previewText('h3', title));
    if (destinations.length) {
      const choices = document.createElement('fieldset');
      choices.append(previewText('legend', '今回の送付先'));
      for (const destination of destinations) {
        const { item, number, company } = destination;
        const checkbox = document.createElement('input');
        checkbox.type = 'checkbox';
        checkbox.addEventListener('change', refreshEnvelopeBatchSelection);
        const label = document.createElement('label');
        label.append(checkbox, previewText('span', [number, company, item.Label, item.Address1].filter(Boolean).join(' ／ ')));
        choices.append(label);
        envelopeSelections.push({ checkbox, destination });
      }
      section.append(choices);
    } else section.append(previewText('p', '請求書送付先が登録されていません。'));
    const details = document.createElement('details');
    details.append(previewText('summary', `注文・QNを確認（${orders.length}件）`));
    const table = document.createElement('table');
    const header = table.createTHead().insertRow();
    for (const label of ['注文番号', 'QN', '売上日', '明細数', '売上金額']) {
      const cell = previewText('th', label);
      cell.scope = 'col';
      header.append(cell);
    }
    const body = table.createTBody();
    for (const order of orders) {
      const row = makeRow('td', [order.order || '—', order.qns || '—',
        order.start === order.end ? order.start : order.start + ' ～ ' + order.end,
        String(order.count), integerFormat.format(order.amount)]);
      body.append(row);
    }
    details.append(table);
    section.append(details);
    fragment.append(section);
  }
  envelopeBatchResults.append(fragment);
  envelopeBatchStatus.textContent = groups.length
    ? `得意先 ${groups.length}件。得意先ごとに郵送する送付先を選んでください。`
    : '該当する売上はありません。';
}

function requestEnvelopeBatch(action, fields = {}) {
  envelopeBatchPending = true;
  setBusy(true);
  envelopeBatchStatus.textContent = '読み込み中…';
  host.postMessage({ action, ...fields });
}

function handleEnvelopeBatchResponse(data) {
  if (!envelopeBatchPending || (!data.envelopeClosingDays && !data.envelopeCandidates && !data.error)) return false;
  envelopeBatchPending = false;
  setBusy(false);
  if (data.error) envelopeBatchStatus.textContent = data.error;
  else if (data.envelopeClosingDays) {
    envelopeClosingDays = data.envelopeClosingDays;
    updateEnvelopeClosingDays();
    envelopeBatchStatus.textContent = envelopeClosingDays.as400.length
      ? '締め日と売上期間を指定してください。'
      : '締め日を取得できませんでした。得意先マスターでAS400から更新してください。';
  } else renderEnvelopeCandidates(data.envelopeCandidates);
  refreshEnvelopeBatchSelection();
  return true;
}

document.querySelector('#envelope-batch-open').addEventListener('click', () => {
  clearEnvelopeBatchResults();
  const today = new Date();
  envelopeBatchForm.elements.month.value = today.getFullYear() + '-' + String(today.getMonth() + 1).padStart(2, '0');
  envelopeBatchDialog.showModal();
  requestEnvelopeBatch('envelope-closing-days');
});
envelopeBatchForm.elements.source.addEventListener('change', updateEnvelopeClosingDays);
for (const name of ['closing', 'month']) envelopeBatchForm.elements[name].addEventListener('change', updateEnvelopeBatchPeriod);
envelopeBatchForm.addEventListener('change', clearEnvelopeBatchResults);
envelopeBatchForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow) return;
  clearEnvelopeBatchResults();
  requestEnvelopeBatch('envelope-candidates', Object.fromEntries(new FormData(envelopeBatchForm)));
});
envelopeBatchPreview.addEventListener('click', () => {
  const destinations = selectedBatchDestinations();
  if (!busyNow && destinations.length) openEnvelopeBatchPreview(destinations);
});
document.querySelector('#envelope-batch-close').addEventListener('click', () => envelopeBatchDialog.close());
envelopeBatchDialog.addEventListener('cancel', event => { if (envelopeBatchPending) event.preventDefault(); });
