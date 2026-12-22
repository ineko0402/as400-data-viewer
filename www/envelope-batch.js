const envelopeBatchDialog = document.querySelector('#envelope-batch');
const envelopeBatchForm = document.querySelector('#envelope-batch-form');
const envelopeBatchStatus = document.querySelector('#envelope-batch-status');
const envelopeBatchResults = document.querySelector('#envelope-batch-results');
const envelopeBatchPreview = document.querySelector('#envelope-batch-preview');
let envelopeBatchPending = false;
let envelopeClosingDays = null;
const envelopeBatchAdd = document.querySelector('#envelope-batch-add');
const envelopeBatchReview = document.querySelector('#envelope-batch-review');
const envelopeCandidateFilter = document.querySelector('#envelope-candidate-filter');
const envelopeHideOverseas = document.querySelector('#envelope-hide-overseas');
const envelopeQueuePanel = document.querySelector('#envelope-batch-queue');
const envelopeCandidatePanel = document.querySelector('#envelope-candidate-panel');
const selectedDestinations = new Map();
const queuedDestinations = new Map();
let envelopeCandidates = [];
let hasEnvelopeSearch = false;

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
  selectedDestinations.clear();
  envelopeCandidates = [];
  hasEnvelopeSearch = false;
  envelopeBatchResults.replaceChildren();
  envelopeBatchStatus.textContent = '';
  refreshEnvelopeBatchSelection();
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

function refreshEnvelopeBatchSelection() {
  envelopeBatchAdd.disabled = selectedDestinations.size === 0 || busyNow;
  envelopeBatchReview.disabled = queuedDestinations.size === 0 || busyNow;
  envelopeBatchPreview.disabled = queuedDestinations.size === 0 || busyNow;
  document.querySelector('#envelope-batch-count').textContent = `印刷リスト：${queuedDestinations.size}通`;
}

function showEnvelopeQueue(show) {
  envelopeCandidatePanel.hidden = show;
  envelopeQueuePanel.hidden = !show;
  document.querySelector('#envelope-step-candidates').toggleAttribute('aria-current', !show);
  document.querySelector('#envelope-step-list').toggleAttribute('aria-current', show);
  document.querySelector(show ? '#envelope-step-list' : '#envelope-step-candidates').setAttribute('aria-current', 'step');
  if (show) {
    const list = document.querySelector('#envelope-queue-destinations');
    list.replaceChildren(...[...queuedDestinations].map(([id, { item, number, company }]) => {
      const row = previewText('li', [number, company, item.Label, item.Address1].filter(Boolean).join(' ／ '));
      const remove = previewText('button', '取り消す');
      remove.type = 'button';
      remove.setAttribute('aria-label', `${number} を印刷リストから取り消す`);
      remove.addEventListener('click', () => {
        queuedDestinations.delete(id);
        showEnvelopeQueue(true);
      });
      row.append(' ', remove);
      return row;
    }));
    if (!list.children.length) list.append(previewText('li', '印刷リストは空です。'));
  }
  refreshEnvelopeBatchSelection();
}

function renderEnvelopeCandidates() {
  envelopeBatchResults.replaceChildren();
  const groups = envelopeCandidates.filter(group =>
    (!envelopeHideOverseas.checked || !group.overseas) && (envelopeCandidateFilter.value === 'all' || group.candidate));
  const visibleDestinations = new Set(groups.flatMap(group => group.destinations.map(({ item }) => item.DestinationUuid)));
  for (const id of selectedDestinations.keys()) {
    if (!visibleDestinations.has(id)) selectedDestinations.delete(id);
  }
  refreshEnvelopeBatchSelection();
  if (!hasEnvelopeSearch) return;
  const fragment = document.createDocumentFragment();
  for (const { customer, destinations, orders, candidate, currentAmount, nextAmount } of groups) {
    const section = document.createElement('section');
    const title = [customer.Code, customer.Name, customer.BillingCategory,
      customer.Delivery || '送付方法未設定'].filter(Boolean).join(' ／ ');
    section.append(previewText('h3', title));
    const amount = value => value == null ? '—' : integerFormat.format(value) + '円';
    section.append(previewText('p', `次回請求高 ${amount(nextAmount)} ／ 今回請求高 ${amount(currentAmount)} ／ ${candidate ? '候補：' + candidate : '候補外'}`));
    if (destinations.length) {
      const choices = document.createElement('fieldset');
      choices.append(previewText('legend', '今回の送付先'));
      for (const destination of destinations) {
        const { item, number, company } = destination;
        const checkbox = document.createElement('input');
        checkbox.type = 'checkbox';
        const id = item.DestinationUuid;
        checkbox.checked = selectedDestinations.has(id);
        checkbox.addEventListener('change', () => {
          if (checkbox.checked) selectedDestinations.set(id, destination);
          else selectedDestinations.delete(id);
          refreshEnvelopeBatchSelection();
        });
        const label = document.createElement('label');
        label.append(checkbox, previewText('span', [number, company, item.Label, item.Address1].filter(Boolean).join(' ／ ')));
        choices.append(label);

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
    if (envelopeBatchForm.elements.includeSales.checked) section.append(details);
    fragment.append(section);
  }
  envelopeBatchResults.append(fragment);
  envelopeBatchStatus.textContent = groups.length
    ? `得意先 ${groups.length}件。得意先ごとに郵送する送付先を選んでください。`
    : '該当する得意先がありません。表示条件を変更して確認できます。';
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
      ? '締め日を選んで検索してください。'
      : 'AS400の得意先情報に締め日が見つかりませんでした。';
  } else {
    envelopeCandidates = data.envelopeCandidates;
    hasEnvelopeSearch = true;
    renderEnvelopeCandidates();
  }
  refreshEnvelopeBatchSelection();
  return true;
}

document.querySelector('#envelope-batch-open').addEventListener('click', () => {
  openBillingPage(envelopeBatchDialog);
  if (envelopeClosingDays) return;
  clearEnvelopeBatchResults();
  const today = new Date();
  envelopeBatchForm.elements.month.value = today.getFullYear() + '-' + String(today.getMonth() + 1).padStart(2, '0');
  showEnvelopeQueue(false);
  requestEnvelopeBatch('envelope-closing-days');
});
envelopeBatchForm.elements.source.addEventListener('change', updateEnvelopeClosingDays);
for (const name of ['closing', 'month']) envelopeBatchForm.elements[name].addEventListener('change', updateEnvelopeBatchPeriod);
envelopeBatchForm.elements.includeSales.addEventListener('change', event => {
  const period = document.querySelector('#envelope-sales-period');
  period.hidden = !event.target.checked;
  for (const input of period.querySelectorAll('input')) input.disabled = period.hidden;
  if (!period.hidden) updateEnvelopeBatchPeriod();
});
envelopeBatchForm.addEventListener('change', clearEnvelopeBatchResults);
envelopeCandidateFilter.addEventListener('change', renderEnvelopeCandidates);
envelopeHideOverseas.addEventListener('change', renderEnvelopeCandidates);
envelopeBatchForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow) return;
  clearEnvelopeBatchResults();
  requestEnvelopeBatch('envelope-candidates', Object.fromEntries(new FormData(envelopeBatchForm)));
});
envelopeBatchAdd.addEventListener('click', () => {
  if (busyNow || !selectedDestinations.size) return;
  for (const [id, destination] of selectedDestinations) queuedDestinations.set(id, destination);
  selectedDestinations.clear();
  renderEnvelopeCandidates();
  showEnvelopeQueue(true);
});
envelopeBatchReview.addEventListener('click', () => { if (!busyNow) showEnvelopeQueue(true); });
document.querySelector('#envelope-batch-back').addEventListener('click', () => showEnvelopeQueue(false));
envelopeBatchPreview.addEventListener('click', () => {
  if (!busyNow && queuedDestinations.size) {
    openEnvelopeBatchPreview([...queuedDestinations.values()], true);
  }
});
document.querySelector('#envelope-preview').addEventListener('close', refreshEnvelopeBatchSelection);
document.querySelector('#envelope-batch-close').addEventListener('click', () => closeBillingPage(envelopeBatchDialog));
envelopeBatchDialog.addEventListener('cancel', event => { if (envelopeBatchPending) event.preventDefault(); });
