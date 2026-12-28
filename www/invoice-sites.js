const invoiceMethods = [
  { bit: 1, key: 'postal', label: '郵送' }, { bit: 2, key: 'fax', label: '先行FAX' },
  { bit: 4, key: 'mail', label: 'メール' }, { bit: 8, key: 'billone', label: 'Bill One' }
];

function legacyInvoiceMethods(value) {
  switch (normalizeCustomerTerm(value ?? '').replace(/\s/g, '')) {
    case '郵送': return 1;
    case 'メール': return 4;
    case 'billone': return 8;
    default: return 0;
  }
}

function invoiceMethodFields(value) {
  const group = document.createElement('fieldset');
  group.className = 'invoice-method-fields';
  group.append(previewText('legend', '請求書の送付方法'));
  for (const method of invoiceMethods) {
    const input = document.createElement('input');
    input.type = 'checkbox';
    input.dataset.invoiceMethod = method.bit;
    input.checked = Boolean(value & method.bit);
    const label = document.createElement('label');
    label.append(input, ' ' + method.label);
    group.append(label);
  }
  return group;
}

function readInvoiceMethodsFrom(container) {
  return [...container.querySelectorAll('[data-invoice-method]:checked')]
    .reduce((bits, input) => bits | Number(input.dataset.invoiceMethod), 0);
}

const invoiceSitesEditor = document.querySelector('#customer-invoice-sites');

function invoiceSiteField(key, labelText, value, maxLength, multiline = false) {
  const label = previewText('label', labelText);
  const field = document.createElement(multiline ? 'textarea' : 'input');
  field.dataset.siteField = key;
  field.value = value ?? '';
  field.maxLength = maxLength;
  label.append(field);
  return label;
}

function updateInvoiceSitePostal(select, selected) {
  select.replaceChildren(new Option('指定なし', ''));
  for (const { item, number } of profileDestinations(activeCustomerProfile, customerProfileCode.value)) {
    select.add(new Option([number, item.Label || item.CompanyName, item.Address1].filter(Boolean).join(' ／ '),
      item.DestinationUuid));
  }
  if (selected && ![...select.options].some(option => option.value === selected))
    select.add(new Option('登録先が見つかりません。選び直してください', selected));
  select.value = selected || '';
}

function refreshInvoiceSitePostal() {
  for (const select of invoiceSitesEditor.querySelectorAll('[data-site-field=PostalId]'))
    updateInvoiceSitePostal(select, select.value);
}

function addInvoiceSite(site = {}, open = false) {
  const editor = document.createElement('details');
  editor.open = open;
  const heading = previewText('summary', site.Name || '新しい拠点');
  const name = invoiceSiteField('Name', '拠点名', site.Name, 80);
  name.lastChild.required = true;
  name.lastChild.addEventListener('input', () => {
    heading.textContent = name.lastChild.value.trim() || '新しい拠点';
  });
  const postal = previewText('label', '郵送先');
  const select = document.createElement('select');
  select.dataset.siteField = 'PostalId';
  updateInvoiceSitePostal(select, site.PostalId);
  postal.append(select);

  const fax = document.createElement('fieldset');
  fax.append(previewText('legend', '固定FAX先'),
    invoiceSiteField('FaxNumber', 'FAX番号', site.Fax?.Number, 40),
    invoiceSiteField('FaxRecipient', 'FAXの宛名', site.Fax?.Recipient, 140),
    invoiceSiteField('FaxDepartment', 'FAXの部署・担当', site.Fax?.Department, 140),
    invoiceSiteField('FaxHonorific', 'FAXの敬称', site.Fax?.Honorific, 10));
  const faxPresets = activeCustomerProfile?.FaxDestinations ?? [];
  if (faxPresets.length) {
    const preset = document.createElement('select');
    preset.setAttribute('aria-label', '登録済みのFAX送付先');
    preset.add(new Option('登録済みのFAX送付先', ''));
    faxPresets.forEach((item, index) => preset.add(new Option([item.Label, item.Number].join(' ／ '), String(index))));
    fax.append(preset, closingButton('FAX先を転記', () => {
      if (!preset.value) return;
      const selected = faxPresets[Number(preset.value)];
      for (const input of fax.querySelectorAll('[data-site-field]'))
        input.value = selected[input.dataset.siteField.slice(3)] ?? '';
    }));
  }
  const mail = document.createElement('fieldset');
  mail.append(previewText('legend', '固定メール先'),
    invoiceSiteField('To', 'To', site.Mail?.To, 2000),
    invoiceSiteField('Cc', 'CC', site.Mail?.Cc, 2000),
    invoiceSiteField('Subject', '件名', site.Mail?.Subject, 2000),
    invoiceSiteField('Body', '本文', site.Mail?.Body, 2000, true));
  const templates = activeCustomerProfile?.InvoiceMail ?? [];
  if (templates.length) {
    const template = document.createElement('select');
    template.setAttribute('aria-label', '取り込み済みのメール設定');
    template.add(new Option('取り込み済みのメール設定', ''));
    templates.forEach((item, index) => template.add(new Option([item.Target, item.To].filter(Boolean).join(' ／ '), String(index))));
    mail.append(template, closingButton('設定を転記', () => {
      if (!template.value) return;
      for (const input of mail.querySelectorAll('[data-site-field]'))
        input.value = templates[Number(template.value)][input.dataset.siteField] ?? '';
    }));
  }
  editor.append(heading, name, invoiceMethodFields(site.Methods ?? 0), postal, fax, mail, closingButton('この拠点を削除', () => editor.remove()));
  invoiceSitesEditor.append(editor);
  if (open) name.lastChild.focus();
}

function renderInvoiceSites(profile) {
  const methods = profile?.InvoiceDeliveryMethods ?? legacyInvoiceMethods(profile?.Fields?.billingMethod);
  document.querySelector('#customer-invoice-methods').replaceChildren(invoiceMethodFields(methods));
  invoiceSitesEditor.replaceChildren();
  for (const site of profile?.InvoiceSites ?? []) addInvoiceSite(site);
}

function readInvoiceSites() {
  return [...invoiceSitesEditor.children].map(editor => {
    const field = Object.fromEntries([...editor.querySelectorAll('[data-site-field]')]
      .map(input => [input.dataset.siteField, input.value.trim()]));
    return {
      Name: field.Name, Methods: readInvoiceMethodsFrom(editor), PostalId: field.PostalId || null,
      Fax: [field.FaxNumber, field.FaxRecipient, field.FaxDepartment, field.FaxHonorific].some(Boolean) ? {
        Label: field.Name, Number: field.FaxNumber, Recipient: field.FaxRecipient,
        Department: field.FaxDepartment, Honorific: field.FaxHonorific
      } : null,
      Mail: [field.To, field.Cc, field.Subject, field.Body].some(Boolean) ? {
        To: field.To, Cc: field.Cc, Subject: field.Subject, Body: field.Body
      } : null
    };
  });
}

document.querySelector('#customer-invoice-site-add').onclick = () => { if (!busyNow) addInvoiceSite({}, true); };
