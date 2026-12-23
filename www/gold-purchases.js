const reportPresets = document.querySelector('#report-presets');
const goldForm = document.querySelector('#gold-purchase-form');
const goldStatus = document.querySelector('#gold-status');
const goldResults = document.querySelector('#gold-results');
const goldMessage = document.querySelector('#gold-message');
const goldMessagePanel = document.querySelector('#gold-message-panel');
const goldSupplierStorage = 'gold-purchase-supplier-codes';
const goldQuantityFormat = new Intl.NumberFormat('ja-JP', { maximumFractionDigits: 20 });
let goldPending = false;
const goldMailForm = document.querySelector('#gold-mail-form');
const goldMailSettings = 'gold-mail-settings';
try {
  const settings = JSON.parse(localStorage.getItem(goldMailSettings) ?? '{}');
  goldMailForm.elements.to.value = settings.to ?? '';
  if (settings.sender) goldMailForm.elements.sender.add(new Option(settings.sender, settings.sender));
} catch { /* Settings can be entered again. */ }

for (const tab of reportPresets.querySelectorAll('[role=tab]')) {
  tab.addEventListener('click', () => {
    for (const button of reportPresets.querySelectorAll('[role=tab]')) {
      const active = button === tab;
      button.setAttribute('aria-selected', String(active));
      button.tabIndex = active ? 0 : -1;
      document.getElementById(button.getAttribute('aria-controls')).hidden = !active;
    }
  });
}
bindTabKeys(reportPresets);

goldForm.elements.month.value = dateText(new Date(today.getFullYear(), today.getMonth() - 1, 1)).slice(0, 7);
try { goldForm.elements.suppliers.value = localStorage.getItem(goldSupplierStorage) ?? ''; } catch { /* Storage is optional. */ }

function clearGoldPurchases() {
  goldMessagePanel.hidden = true;
  goldMessage.value = '';
  goldResults.replaceChildren();
  goldStatus.textContent = '';
}

function handleGoldPurchaseResponse(data) {
  if (!goldPending || (!data.goldPurchases && !data.goldCopied && !data.goldAccounts && !data.goldDraft && !data.error)) return false;
  goldPending = false;
  setBusy(false);
  refreshTaxSalesControls();
  if (data.error) goldStatus.textContent = data.error;
  else if (data.goldAccounts) {
    const sender = goldMailForm.elements.sender;
    const before = sender.value;
    sender.replaceChildren(new Option('部署のアカウントを選択', ''), ...data.goldAccounts.map(account => new Option(account, account)));
    if (data.goldAccounts.includes(before)) sender.value = before;
    goldStatus.textContent = data.goldAccounts.length ? '部署の送信元を選んでください。' : 'Outlookの登録アカウントがありません。';
  } else if (data.goldDraft) goldStatus.textContent = 'Outlookの下書きを保存して開きました。';
  else if (data.goldCopied) goldStatus.textContent = '報告文をコピーしました。';
  else {
    const table = closingTable(['仕入先コード', '仕入先名', '区分', '数量（g）', '金額（円）']);
    const rows = data.goldPurchases;
    for (const row of rows) table.tBodies[0].append(makeRow('td', [row.Code, row.Name,
      row.Adjustment ? '返品・マイナス' : '仕入', goldQuantityFormat.format(row.Quantity), integerFormat.format(row.Amount)]));
    if (rows.length) goldResults.replaceChildren(table);
    goldStatus.textContent = rows.length ? `${rows.length}行` : '対象月に該当するAu仕入はありません。';
    goldMessage.value = data.goldReport;
    const [year, month] = goldForm.elements.month.value.split('-').map(Number);
    goldMailForm.elements.subject.value = `Au ${year}年${month}月仕入報告`;
    goldMessagePanel.hidden = false;
  }
  return true;
}

goldForm.addEventListener('input', clearGoldPurchases);
goldForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow) return;
  clearGoldPurchases();
  const { month, suppliers } = Object.fromEntries(new FormData(goldForm));
  try { localStorage.setItem(goldSupplierStorage, suppliers); } catch { /* The filter still works. */ }
  goldPending = true;
  setBusy(true);
  goldStatus.textContent = '集計中…';
  host.postMessage({ action: 'gold-purchases', month, suppliers });
});
document.querySelector('#gold-copy').addEventListener('click', () => {
  if (busyNow || !goldMessage.value.trim()) return;
  goldPending = true;
  setBusy(true);
  host.postMessage({ action: 'gold-copy', text: goldMessage.value });
});

document.querySelector('#gold-mail-accounts').addEventListener('click', () => {
  if (busyNow) return;
  goldPending = true;
  setBusy(true);
  host.postMessage({ action: 'gold-mail-accounts' });
});
function saveGoldMailSettings() {
  const { to, sender } = goldMailForm.elements;
  if (!to.reportValidity() || !sender.reportValidity()) return false;
  try { localStorage.setItem(goldMailSettings, JSON.stringify({ to: to.value, sender: sender.value })); }
  catch { goldStatus.textContent = '宛先と送信元を保存できませんでした。'; return false; }
  return true;
}
document.querySelector('#gold-mail-save').addEventListener('click', () => {
  if (saveGoldMailSettings()) goldStatus.textContent = '宛先と送信元を保存しました。';
});
goldMailForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow || !goldMessage.value.trim()) return;
  const { to, sender, subject } = Object.fromEntries(new FormData(goldMailForm));
  saveGoldMailSettings();
  goldPending = true;
  setBusy(true);
  host.postMessage({ action: 'gold-mail-draft', to, sender, subject, body: goldMessage.value });
});
