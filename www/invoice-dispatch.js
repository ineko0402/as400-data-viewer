const invoiceDispatchPage = document.querySelector('#invoice-dispatch');
const invoiceDispatchForm = document.querySelector('#invoice-dispatch-form');
const invoiceDispatchFields = invoiceDispatchForm.elements;
const invoiceDispatchStatus = document.querySelector('#invoice-dispatch-status');
const invoiceDispatchPreviewButton = document.querySelector('#invoice-dispatch-preview');
const invoiceDispatchFinish = document.querySelector('#invoice-dispatch-finish');
const invoiceDispatchSettingsKey = 'invoice-dispatch-sender';
let invoiceDispatchTargets = [];
let invoiceDispatchSource;
let invoiceDispatchPreviewId;
let invoiceDispatchPending = '';
let invoiceSignatures = null;
const invoiceSignatureSettings = document.querySelector('#invoice-dispatch-settings');
const invoiceSignatureStatus = document.querySelector('#invoice-signature-status');

function renderInvoiceSignatures(selected) {
  const signatures = invoiceSignatures ?? [];
  const options = [new Option('署名なし', ''), ...signatures.map(name => new Option(name, name))];
  const match = signatures.find(name => name.toLowerCase() === selected.toLowerCase());
  if (selected && !match) options.push(new Option(selected + (invoiceSignatures ? '（このPCでは未検出）' : ''), selected));
  invoiceDispatchFields.signature.replaceChildren(...options);
  invoiceDispatchFields.signature.value = match ?? selected;
}

function chosenInvoiceDispatchTarget() {
  const index = invoiceDispatchFields.target.value;
  return index === '' ? null : invoiceDispatchTargets[Number(index)];
}

function invoiceDispatchChoices(customer) {
  if (customer.InvoiceSites?.length) return customer.InvoiceSites
    .map(site => ({ customer, site, label: site.Name, fax: site.Fax, mail: site.Mail }));
  const templates = (customer.InvoiceMail ?? []).filter(mail => mail.Target === '対象' && mail.To);
  const mailChoices = templates.length ? templates : customer.Email?.trim() ? [{ To: customer.Email }] : [];
  return [
    { customer, label: '' },
    ...(customer.FaxDestinations ?? []).map(fax => ({ customer, label: fax.Label, fax })),
    ...mailChoices.map(mail => ({ customer, label: mail.Addressee || mail.To, mail }))
  ];
}

function refreshInvoiceDispatchControls() {
  const mode = invoiceDispatchFields.mode.value;
  const fax = mode === 'fax';
  const mail = mode === 'mail';
  const target = chosenInvoiceDispatchTarget();
  document.querySelector('#invoice-dispatch-filename').hidden = fax;
  invoiceDispatchFields.fileName.disabled = fax || Boolean(invoiceDispatchPending);
  document.querySelector('#invoice-dispatch-mail').hidden = !mail;
  invoiceDispatchPreviewButton.textContent = fax ? 'FAX送付状へ進む' : 'PDFをプレビュー';
  invoiceDispatchPreviewButton.disabled = Boolean(invoiceDispatchPending) || !invoiceDispatchSource || !target ||
    (fax && !target.fax) || (mail && !target.mail);
  invoiceDispatchFinish.hidden = fax;
  invoiceDispatchFinish.textContent = mail ? 'Outlookの下書きを開く' : 'PDFを保存';
  invoiceDispatchFinish.disabled = Boolean(invoiceDispatchPending) || !invoiceDispatchPreviewId;
}

function fillInvoiceDispatchDefaults() {
  const target = chosenInvoiceDispatchTarget();
  const { mode, month, company, sender } = invoiceDispatchFields;
  const mail = target?.mail;
  const formal = mail?.FormalName || target?.customer.FormalName || target?.customer.Name || '';
  const site = target?.site?.Name || '';
  const [year, monthNumber] = month.value.split('-');
  const monthLabel = year && monthNumber ? `${year}年${Number(monthNumber)}月分` : '';
  const addressee = mail?.Addressee || (site ? site + ' 御中' : '御中');
  const greeting = addressee === '御中' ? formal + ' 御中' : formal + '\n' + addressee;
  const fileParts = [month.value.replace('-', ''), '請求書', company.value.trim(), formal, site];
  invoiceDispatchFields.fileName.value = target ? (fileParts.filter(Boolean).join('_').replace(/[\\/:*?"<>|]/g, '_') + '.pdf') : '';
  invoiceDispatchFields.to.value = mail?.To ?? '';
  invoiceDispatchFields.cc.value = mail?.Cc ?? '';
  invoiceDispatchFields.subject.value = mail?.Subject || (monthLabel ? `${company.value ? '【' + company.value + '】' : ''}${monthLabel} 請求書送付` : '');
  const senderLine = [company.value.trim(), sender.value.trim()].filter(Boolean).join('の');
  invoiceDispatchFields.body.value = mail?.Body || (formal && monthLabel
    ? `${greeting}\n\nいつもお世話になっております。\n${senderLine ? senderLine + 'です。\n' : ''}\n${monthLabel}の請求書をPDFにてお送りいたします。\nご確認のほど、よろしくお願いいたします。` : '');
  const requirement = mode.value === 'fax' && target && !target.fax ? 'FAX番号が登録された宛先を選んでください。' :
    mode.value === 'mail' && target && !mail ? 'メールが登録された宛先を選んでください。' : '';
  invoiceDispatchStatus.textContent = requirement || (mail?.Notes ? '特記事項　' + mail.Notes : '');
}

function invalidateInvoiceDispatch() {
  invoiceDispatchPreviewId = null;
  refreshInvoiceDispatchControls();
}

function openInvoiceDispatch(customer, site, mode = 'billone', fixedTarget = null) {
  if (busyNow) return;
  invoiceDispatchTargets = fixedTarget ? [fixedTarget] : envelopeCandidates.flatMap(({ customer }) => invoiceDispatchChoices(customer));
  invoiceDispatchForm.reset();
  invoiceDispatchStatus.classList.remove('dispatch-error');
  const fields = invoiceDispatchFields;
  const remembered = (() => {
    try { return JSON.parse(localStorage.getItem(invoiceDispatchSettingsKey) || '{}') ?? {}; }
    catch { return {}; }
  })();
  for (const key of ['company', 'sender']) fields[key].value = remembered[key] ?? '';
  renderInvoiceSignatures(remembered.signature ?? '');
  fields.month.value = dateText(new Date()).slice(0, 7);
  fields.mode.value = mode;
  fields.target.replaceChildren(new Option('得意先・拠点を選択', ''),
    ...invoiceDispatchTargets.map((item, index) => new Option(
      [item.customer.Code, item.customer.Name, item.label].filter(Boolean).join(' ／ '), String(index))));
  const selected = invoiceDispatchTargets.findIndex(item => item.customer === customer && item.site === site);
  if (selected >= 0) fields.target.selectedIndex = selected + 1;
  const context = document.querySelector('#invoice-dispatch-context');
  const fixed = Boolean(fixedTarget && selected >= 0);
  context.hidden = !fixed;
  context.textContent = fixed ? fields.target.selectedOptions[0].text : '';
  document.querySelector('#invoice-dispatch-target').hidden = fixed;
  if (invoiceDispatchSource) fields.pages.value = invoiceDispatchSource.pages;
  fillInvoiceDispatchDefaults();
  invalidateInvoiceDispatch();
  openBillingPage(invoiceDispatchPage);
}

function requestInvoiceDispatch(action, fields = {}) {
  if (busyNow) return;
  invoiceDispatchPending = action;
  invoiceDispatchStatus.classList.remove('dispatch-error');
  invoiceDispatchStatus.textContent = '処理中…';
  setBusy(true);
  for (const field of invoiceDispatchForm.elements) field.disabled = true;
  host.postMessage({ action, ...fields });
}

document.querySelector('#invoice-dispatch-open').onclick = () => openInvoiceDispatch();
document.querySelector('#invoice-dispatch-signatures').onclick = () => requestInvoiceDispatch('invoice-dispatch-signatures');
invoiceSignatureSettings.addEventListener('toggle', () => {
  if (invoiceSignatureSettings.open && invoiceSignatures === null)
    requestInvoiceDispatch('invoice-dispatch-signatures');
});
document.querySelector('#invoice-dispatch-pick').onclick = () => requestInvoiceDispatch('invoice-dispatch-pick');
document.querySelector('#invoice-dispatch-close').onclick = () => closeBillingPage(invoiceDispatchPage);

invoiceDispatchForm.addEventListener('input', event => {
  if (event.target === invoiceDispatchFields.pages && invoiceDispatchSource)
    invoiceDispatchSource.pages = invoiceDispatchFields.pages.value;
  invalidateInvoiceDispatch();
});
for (const key of ['target', 'mode', 'month', 'company', 'sender']) {
  invoiceDispatchFields[key].addEventListener('change', () => {
    fillInvoiceDispatchDefaults();
    invalidateInvoiceDispatch();
  });
}

document.querySelector('#invoice-dispatch-settings-save').onclick = () => {
  try {
    localStorage.setItem(invoiceDispatchSettingsKey, JSON.stringify(Object.fromEntries(
      ['company', 'sender', 'signature'].map(key => [key, invoiceDispatchFields[key].value.trim()]))));
    invoiceDispatchStatus.textContent = '送信者と署名の設定を保存しました。';
  } catch {
    invoiceDispatchStatus.textContent = '送信者と署名の設定を保存できませんでした。';
  }
};

invoiceDispatchForm.addEventListener('submit', event => {
  event.preventDefault();
  if (busyNow || invoiceDispatchPreviewButton.disabled) return;
  const fields = Object.fromEntries(new FormData(invoiceDispatchForm));
  const pages = fields.pages.normalize('NFKC').replaceAll('、', ',');
  if (fields.mode === 'fax') {
    openFaxFromInvoiceDispatch(chosenInvoiceDispatchTarget().fax, pages, [fields.company, fields.sender].filter(Boolean).join('　'), fields.month);
    return;
  }
  invalidateInvoiceDispatch();
  requestInvoiceDispatch('invoice-dispatch-preview', { ...fields, pages });
});
invoiceDispatchFinish.onclick = () => {
  if (!invoiceDispatchPreviewId) return;
  requestInvoiceDispatch(invoiceDispatchFields.mode.value === 'mail' ? 'invoice-dispatch-draft' : 'invoice-dispatch-save',
    { previewId: invoiceDispatchPreviewId });
};

function handleInvoiceDispatchResponse(data) {
  if (!invoiceDispatchPending || (!data.invoiceDispatch && !data.error)) return false;
  const action = invoiceDispatchPending;
  invoiceDispatchPending = '';
  for (const field of invoiceDispatchForm.elements) field.disabled = false;
  setBusy(false);
  if (action === 'invoice-dispatch-signatures') {
    if (data.signatures) {
      const selected = invoiceDispatchFields.signature.value;
      invoiceSignatures = data.signatures;
      renderInvoiceSignatures(selected);
    }
    invoiceSignatureStatus.textContent = data.error ?? (invoiceSignatures.length
      ? `${invoiceSignatures.length}件の署名が見つかりました。`
      : 'このPCにクラシックOutlookのテキスト署名が見つかりません。Outlookの下書きで署名を挿入できます。');
    invoiceDispatchStatus.textContent = '';
    refreshInvoiceDispatchControls();
    return true;
  }
  if (data.file) {
    const pages = data.pageCount === 1 ? '1' : `1-${data.pageCount}`;
    invoiceDispatchSource = { pages };
    document.querySelector('#invoice-dispatch-file').textContent = `${data.file} ／ ${data.pageCount}ページ`;
    invoiceDispatchFields.pages.value = pages;
    invoiceDispatchPreviewId = null;
  }
  if (data.previewId) {
    invoiceDispatchPreviewId = data.previewId;
    invoiceDispatchFields.fileName.value = data.fileName;
  }
  if (data.saved || data.error) invoiceDispatchPreviewId = null;
  invoiceDispatchStatus.classList.toggle('dispatch-error', Boolean(data.error));
  invoiceDispatchStatus.textContent = data.error ?? (data.saved ?
    data.draft ? 'Outlookの下書きを開きました。宛先と添付を確認してください。' : '提出用PDFを保存しました。' :
    data.previewId ? `${data.pages}ページのプレビューを開きました。` : '');
  refreshInvoiceDispatchControls();
  return true;
}
