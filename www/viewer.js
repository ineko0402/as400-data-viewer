const form = document.querySelector('form');
const controls = document.querySelectorAll('button');
const status = document.querySelector('#status');
const summary = document.querySelector('#summary');
const head = document.querySelector('thead');
const body = document.querySelector('tbody');
const host = window.chrome.webview;
let hasRows = false;
let searchLabel = '';

function setBusy(busy) {
  for (const button of controls) {
    button.disabled = busy || (Boolean(button.dataset.action) && !hasRows);
  }
}

function makeRow(tag, values) {
  const row = document.createElement('tr');
  for (const value of values) {
    const cell = document.createElement(tag);
    cell.textContent = value;
    row.append(cell);
  }
  return row;
}

form.addEventListener('submit', event => {
  event.preventDefault();
  const data = new FormData(form);
  const qn = data.get('qn').trim();
  const customer = data.get('customer').trim();
  hasRows = false;
  head.replaceChildren();
  body.replaceChildren();
  summary.textContent = '';
  searchLabel = [qn && 'QN ' + qn, customer && '客先コード ' + customer].filter(Boolean).join(' ／ ');
  status.textContent = '検索中…';
  setBusy(true);
  host.postMessage({ action: 'search', qn, customer });
});

for (const button of document.querySelectorAll('[data-action]')) {
  button.addEventListener('click', () => {
    setBusy(true);
    status.textContent = '';
    host.postMessage({ action: button.dataset.action });
  });
}

host.addEventListener('message', ({ data }) => {
  status.textContent = data.error ?? '';
  if (data.rows) {
    hasRows = data.rows.length > 0;
    head.replaceChildren(makeRow('th', data.headers));
    body.replaceChildren(...data.rows.map(row => makeRow('td', row)));
    const count = data.truncated ? '先頭100件を表示' : data.rows.length + '件';
    summary.textContent = searchLabel + ' ／ ' + count;
  }
  setBusy(false);
});
