const envelopeBatchDialog = document.querySelector('#envelope-batch');
const envelopeBatchStatus = document.querySelector('#envelope-batch-status');
const envelopeBatchResults = document.querySelector('#envelope-batch-results');
const envelopeBatchPreview = document.querySelector('#envelope-batch-preview');
const envelopeCandidateFilter = document.querySelector('#envelope-candidate-filter');
const envelopeHideOverseas = document.querySelector('#envelope-hide-overseas');
const closingTabs = document.querySelector('#closing-workflow-tabs');
const closingOrders = document.querySelector('#closing-orders');
const closingOrdersForm = document.querySelector('#closing-orders-form');
const closingOrdersStatus = document.querySelector('#closing-orders-status');
const closingOrdersResults = document.querySelector('#closing-orders-results');
const queuedDestinations = new Map();
const queuedFaxDestinations = new Map();
const closingStorageKey = 'invoice-closing-day';
let envelopeBatchPending = '';
let envelopeClosingDays = null;
let closingDay = '';
let closingOrderCode = '';
let envelopeCandidates = [];
let loadedClosingDay = null;
let closingCandidatesError = false;

function closingButton(label, action) {
  const button = previewText('button', label);
  button.type = 'button';
  button.addEventListener('click', () => { if (!busyNow) action(); });
  return button;
}

function closingTable(headers) {
  const table = document.createElement('table');
  const header = table.createTHead().insertRow();
  for (const label of headers) {
    const cell = previewText('th', label);
    cell.scope = 'col';
    header.append(cell);
  }
  table.createTBody();
  return table;
}

function clearEnvelopeBatchResults() {
  envelopeCandidates = [];
  loadedClosingDay = null;
  closingCandidatesError = false;
  renderEnvelopeCandidates();
  refreshEnvelopeBatchSelection();
}

function requestEnvelopeBatch(action, fields = {}) {
  envelopeBatchPending = action;
  setBusy(true);
  (action === 'invoice-orders' ? closingOrdersStatus : envelopeBatchStatus).textContent = '読み込み中…';
  if (action !== 'invoice-orders') {
    envelopeBatchResults.setAttribute('aria-busy', 'true');
    envelopeBatchResults.inert = true;
    if (loadedClosingDay !== closingDay || !envelopeBatchResults.firstChild)
      renderEnvelopeCandidates('読み込み中…');
  }
  host.postMessage({ action, ...fields });
}

function searchClosingCandidates(refresh = false) {
  if (busyNow) return;
  closingCandidatesError = false;
  if (!envelopeClosingDays) {
    requestEnvelopeBatch('envelope-closing-days', { refresh });
    return;
  }
  if (!closingDay) {
    clearEnvelopeBatchResults();
    renderEnvelopeCandidates('AS400の得意先情報に締日が見つかりませんでした。');
    return;
  }
  requestEnvelopeBatch('envelope-candidates', { closing: closingDay });
}

function setClosingDay(day) {
  closingDay = day;
  document.querySelector('#closing-day').textContent = day === '31' ? '月末' : day ? day + '日' : '—';
  if (day) {
    try { localStorage.setItem(closingStorageKey, day); } catch { /* Storage may be unavailable. */ }
  }
  searchClosingCandidates();
}

function stepClosingDay(step) {
  const choices = envelopeClosingDays?.as400 ?? [];
  if (!choices.length) return;
  const index = choices.indexOf(closingDay);
  setClosingDay(choices[(index + step + choices.length) % choices.length]);
}

function refreshEnvelopeBatchSelection() {
  const choices = envelopeClosingDays?.as400 ?? [];
  for (const id of ['closing-previous', 'closing-next'])
    document.getElementById(id).disabled = busyNow || choices.length < 2;
  envelopeBatchPreview.disabled = busyNow || !queuedDestinations.size;
  document.querySelector('#envelope-batch-count').textContent =
    `封筒 ${queuedDestinations.size}件 ／ FAX ${queuedFaxDestinations.size}件`;
}

function openClosingOrders(customer, groupKey) {
  closingOrderCode = customer.Code;
  document.querySelector('#closing-orders-customer').textContent =
    [customer.Code, customer.Name, groupKey ? 'まとめ請求 ' + groupKey.trim() : ''].filter(Boolean).join(' ／ ');
  const today = new Date();
  const day = Number(closingDay);
  const previous = new Date(today.getFullYear(), today.getMonth() - 1,
    Math.min(day, new Date(today.getFullYear(), today.getMonth(), 0).getDate()));
  previous.setDate(previous.getDate() + 1);
  const end = new Date(today.getFullYear(), today.getMonth(),
    Math.min(day, new Date(today.getFullYear(), today.getMonth() + 1, 0).getDate()));
  closingOrdersForm.elements.start.value = dateText(previous);
  closingOrdersForm.elements.end.value = dateText(end);
  updatePeriodMinimum(closingOrdersForm);
  closingOrdersResults.replaceChildren();
  closingOrdersStatus.textContent = '';
  closingOrders.showModal();
}

function renderClosingOrders(result) {
  const table = closingTable(['得意先コード', '注文番号', 'QN', '売上日', '売上金額（円）']);
  const body = table.tBodies[0];
  for (const line of result.rows)
    body.append(makeRow('td', [line.code, line.order, line.qn, line.date, integerFormat.format(line.amount)]));
  if (!body.rows.length) {
    const row = makeRow('td', ['該当する売上明細がありません。']);
    row.cells[0].colSpan = 5;
    body.append(row);
  }
  closingOrdersResults.replaceChildren(table);
  closingOrdersStatus.textContent = `${result.rows.length}件 ／ 対象：${result.codes.join('、')}`;
}

const closingMethodFilter = document.querySelector('#closing-method-filter');
const closingCustomerQuery = document.querySelector('#closing-customer-query');
closingCustomerQuery.addEventListener('input', () => {
  if (!envelopeBatchPending && !closingCandidatesError) renderEnvelopeCandidates();
});
closingMethodFilter.addEventListener('change', () => { if (!envelopeBatchPending && !closingCandidatesError) renderEnvelopeCandidates(); });

function closingMethodsFor(customer, site) {
  return site ? site.Methods ?? 0 : customer.InvoiceDeliveryMethods ?? legacyInvoiceMethods(customer.Delivery);
}

function closingMethodVisible(method, filter) {
  return filter === 'all' || filter === method.key ||
    (filter === 'digital' && ['mail', 'billone'].includes(method.key));
}

function closingDestinationActions(cell, customer, site, destinations, method) {
  const setup = () => openCustomerProfiles(false, customer.Code);
  if (method.key === 'postal') {
    const postal = site ? destinations.filter(item => item.item.DestinationUuid === site.PostalId) : destinations;
    if (!postal.length) cell.append(closingButton('郵送先を登録', setup));
    for (const item of postal) {
      const key = item.item.DestinationUuid;
      const label = postal.length > 1 ? '郵送 ' + item.number : '郵送';
      const button = closingButton(queuedDestinations.has(key) ? label + '追加済み' : label, () => {
        queuedDestinations.set(key, { ...item, siteName: site?.Name });
        button.textContent = label + '追加済み';
        button.disabled = true;
        refreshEnvelopeBatchSelection();
      });
      button.title = [item.item.Label, item.item.Address1].filter(Boolean).join(' ／ ');
      button.disabled = queuedDestinations.has(key);
      cell.append(button);
    }
    return;
  }

  if (method.key === 'billone') {
    cell.append(closingButton(method.label, () => openInvoiceDispatch(customer, site, method.key,
      { customer, site, label: site?.Name ?? '' })));
    return;
  }
  const targets = invoiceDispatchChoices(customer).filter(item => item.site === site && item[method.key]);
  if (!targets.length) {
    cell.append(closingButton(method.key === 'fax' ? 'FAX送付先を登録' : 'メール宛先を登録', setup));
    return;
  }
  for (const target of targets) {
    const label = targets.length > 1 ? method.label + ' ' + (target.label || target.mail?.To) : method.label;
    const fax = method.key === 'fax' ? target.fax : null;
    const key = fax && JSON.stringify([customer.Code, site?.Name ?? fax.Label, fax.Number, faxDestinationName(fax)]);
    const button = closingButton(label, () => {
      if (fax) {
        queuedFaxDestinations.set(key, { customer, destination: fax });
        button.textContent = label + '（リスト追加済み）';
        refreshEnvelopeBatchSelection();
      }
      openInvoiceDispatch(customer, site, method.key, target);
    });
    if (fax && queuedFaxDestinations.has(key)) button.textContent = label + '（リスト追加済み）';
    button.title = method.key === 'fax' ? target.fax.Number : method.key === 'mail' ? target.mail.To : '';
    cell.append(button);
  }
}

function renderEnvelopeCandidates(message = '') {
  const groups = (message || loadedClosingDay !== closingDay ? [] : envelopeCandidates).filter(group =>
    (!envelopeHideOverseas.checked || !group.overseas) && (envelopeCandidateFilter.value === 'all' || group.candidate));
  const table = closingTable(['得意先・拠点', '次回請求高', '今回請求高', '送付方法', '明細']);
  const body = table.tBodies[0];
  const amount = value => value == null ? '—' : integerFormat.format(value) + '円';
  const filter = closingMethodFilter.querySelector(':checked').value;
  const query = normalizeCustomerTerm(closingCustomerQuery.value);
  let count = 0;

  for (const { customer, destinations, groupKey, candidate, currentAmount, nextAmount } of groups) {
    const sites = customer.InvoiceSites?.length ? customer.InvoiceSites : [undefined];
    let shown = false;
    for (const site of sites) {
      if (query && ![customer.Code, customer.Name, site?.Name].some(value => normalizeCustomerTerm(value ?? '').includes(query))) continue;
      const bits = closingMethodsFor(customer, site);
      const methods = invoiceMethods.filter(method => (bits & method.bit) && closingMethodVisible(method, filter));
      if (!methods.length && filter !== 'all') continue;
      const row = makeRow('td', ['',
        !shown ? amount(nextAmount) : '', !shown ? amount(currentAmount) : '', '', '']);
      const identity = row.cells[0];
      identity.replaceChildren(previewText('strong', [customer.Code, customer.Name].filter(Boolean).join(' ／ ')));
      const context = [site?.Name, !shown ? candidate : '', groupKey ? 'まとめ請求 ' + groupKey.trim() : ''].filter(Boolean);
      if (context.length) identity.append(previewText('small', context.join(' ／ ')));
      row.cells[1].classList.add('amount');
      row.cells[2].classList.add('amount');
      if (!shown) row.cells[4].append(closingButton('QN確認', () => openClosingOrders(customer, groupKey)));
      if (!shown && methods.length) row.cells[4].append(closingButton('送付設定', () => openCustomerProfiles(false, customer.Code)));
      const actions = row.cells[3];
      actions.className = 'closing-method-actions';
      for (const method of methods) closingDestinationActions(actions, customer, site, destinations, method);
      if (!methods.length) actions.append(closingButton('送付方法を設定', () => openCustomerProfiles(false, customer.Code)));
      body.append(row);
      shown = true;
    }
    if (shown) count++;
  }
  if (!body.rows.length) {
    const row = makeRow('td', [message || (loadedClosingDay === null ?
      '締日を取得すると候補が表示されます。' : '条件に合う得意先がありません。')]);
    row.className = 'table-message';
    row.cells[0].colSpan = 5;
    body.append(row);
  }
  envelopeBatchResults.replaceChildren(table);
  envelopeBatchStatus.textContent = message || `得意先 ${count}件`;
}

function renderClosingLists() {
  const render = (id, entries, makeEntry) => {
    const list = document.getElementById(id);
    list.replaceChildren(...[...entries].map(makeEntry));
    if (!list.children.length) list.append(previewText('li', '追加された送付先はありません。'));
  };
  const removable = (queue, key, text) => {
    const item = previewText('li', text + ' ');
    item.append(closingButton('取り消す', () => {
      queue.delete(key);
      renderClosingLists();
      refreshEnvelopeBatchSelection();
    }));
    return item;
  };
  render('envelope-queue-destinations', queuedDestinations, ([key, { item, number, company, siteName }]) =>
    removable(queuedDestinations, key, [number, company, siteName, item.Label, item.Address1].filter(Boolean).join(' ／ ')));
  const faxLabel = ({ customer, destination }) =>
    [customer.Code, customer.Name, destination.Label, destination.Number].filter(Boolean).join(' ／ ');
  render('closing-fax-queue', queuedFaxDestinations, ([key, value]) => removable(queuedFaxDestinations, key, faxLabel(value)));
  render('closing-fax-preview', queuedFaxDestinations, ([, value]) => {
    const item = document.createElement('li');
    item.append(closingButton(faxLabel(value), () => openFaxPreparation(value.destination)));
    return item;
  });
}

function handleEnvelopeBatchResponse(data) {
  if (!envelopeBatchPending || (!data.envelopeClosingDays && !data.envelopeCandidates && !data.invoiceOrders && !data.error))
    return false;
  const action = envelopeBatchPending;
  envelopeBatchPending = '';
  setBusy(false);
  if (action !== 'invoice-orders') {
    envelopeBatchResults.setAttribute('aria-busy', 'false');
    envelopeBatchResults.inert = false;
  }
  if (data.error) {
    if (action === 'invoice-orders') closingOrdersStatus.textContent = data.error;
    else {
      closingCandidatesError = true;
      renderEnvelopeCandidates('候補を取得できませんでした。上の「再取得」からやり直せます。');
      envelopeBatchStatus.textContent = data.error;
    }
  } else if (data.envelopeClosingDays) {
    envelopeClosingDays = data.envelopeClosingDays;
    let saved = closingDay;
    try { saved ||= localStorage.getItem(closingStorageKey); } catch { /* Storage may be unavailable. */ }
    const choices = envelopeClosingDays.as400;
    setClosingDay(choices.includes(saved) ? saved : choices[0] ?? '');
  } else if (data.invoiceOrders) {
    renderClosingOrders(data.invoiceOrders);
  } else {
    envelopeCandidates = data.envelopeCandidates;
    loadedClosingDay = closingDay;
    renderEnvelopeCandidates();
  }
  refreshEnvelopeBatchSelection();
  return true;
}

document.querySelector('#envelope-batch-open').addEventListener('click', () => {
  openBillingPage(envelopeBatchDialog);
  if (!envelopeClosingDays) searchClosingCandidates();
  refreshEnvelopeBatchSelection();
});
document.querySelector('#closing-previous').addEventListener('click', () => stepClosingDay(-1));
document.querySelector('#closing-next').addEventListener('click', () => stepClosingDay(1));
document.querySelector('#closing-search').addEventListener('click', () => {
  envelopeClosingDays = null;
  searchClosingCandidates(true);
});
for (const control of [envelopeCandidateFilter, envelopeHideOverseas])
  control.addEventListener('change', () => { if (!envelopeBatchPending && !closingCandidatesError) renderEnvelopeCandidates(); });
for (const tab of closingTabs.querySelectorAll('[role=tab]')) {
  tab.addEventListener('click', () => {
    for (const item of closingTabs.querySelectorAll('[role=tab]')) {
      const active = item === tab;
      item.setAttribute('aria-selected', String(active));
      item.tabIndex = active ? 0 : -1;
      document.getElementById(item.getAttribute('aria-controls')).hidden = !active;
    }
    renderClosingLists();
    refreshEnvelopeBatchSelection();
  });
}
bindTabKeys(closingTabs);
closingOrdersForm.elements.start.addEventListener('input', () => updatePeriodMinimum(closingOrdersForm));
closingOrdersForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow) return;
  closingOrdersResults.replaceChildren();
  requestEnvelopeBatch('invoice-orders', { code: closingOrderCode, ...Object.fromEntries(new FormData(closingOrdersForm)) });
});
document.querySelector('#closing-orders-close').addEventListener('click', () => closingOrders.close());
closingOrders.addEventListener('cancel', event => { if (envelopeBatchPending) event.preventDefault(); });
envelopeBatchPreview.addEventListener('click', () => {
  if (!busyNow && queuedDestinations.size) openEnvelopeBatchPreview([...queuedDestinations.values()], true);
});
document.querySelector('#envelope-preview').addEventListener('close', refreshEnvelopeBatchSelection);
