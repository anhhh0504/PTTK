let myAccounts = [];
let lookupTimer = null;
let currentIdempotencyKey = cryptoRandomKey();
let lastEvaluatedPolicy = null;
let currentBiometricToken = null;
let lastCompletedTransferPayload = null;

function cryptoRandomKey() {
  return 'IDEM-' + Date.now() + '-' + Math.random().toString(36).slice(2, 10);
}

function updateIdempotencyBadge() {
  const el = document.getElementById('transferIdemBadge');
  if (el) el.textContent = `Key: ${currentIdempotencyKey}`;
}

document.addEventListener('DOMContentLoaded', async () => {
  const user = requireAuth();
  if (!user) return;

  updateIdempotencyBadge();

  await Promise.all([
    loadSourceAccounts(),
    loadBeneficiaries(),
    loadTransferHistory(),
    loadBillHistory()
  ]);

  document.getElementById('toAccountInput')?.addEventListener('input', () => {
    clearTimeout(lookupTimer);
    lookupTimer = setTimeout(lookupRecipient, 350);
  });

  document.getElementById('externalBankCode')?.addEventListener('change', lookupRecipient);
  document.getElementById('transferForm')?.addEventListener('submit', handleTransferSubmit);
  document.getElementById('billPaymentForm')?.addEventListener('submit', handleBillSubmit);
});

function switchTransferTab(name, btn) {
  document.querySelectorAll('.tab-btn').forEach(b => b.classList.remove('active'));
  btn.classList.add('active');
  document.getElementById('tabTransferSection').classList.toggle('hidden', name !== 'transfer');
  document.getElementById('tabBillsSection').classList.toggle('hidden', name !== 'bills');
}

function onScopeChange() {
  const scope = document.getElementById('transferScope').value;
  document.getElementById('interbankFields').classList.toggle('hidden', scope !== 'Interbank');
  lookupRecipient();
}

async function loadSourceAccounts() {
  try {
    const res = await apiFetch('/api/accounts');
    myAccounts = (res.data || []).filter(a => a.status === 'Active');
    const opts = myAccounts.map(a =>
      `<option value="${a.accountNumber}">${a.accountNumber} (${a.accountType}) — ${formatVND(a.balance)}</option>`
    ).join('');
    document.getElementById('fromAccountSelect').innerHTML = opts;
    document.getElementById('billAccountSelect').innerHTML = opts;
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function loadBeneficiaries() {
  try {
    const res = await apiFetch('/api/accounts/beneficiaries');
    const list = res.data || [];
    const box = document.getElementById('beneficiariesChips');
    if (!list.length) {
      box.innerHTML = '<span style="font-size:12px;color:var(--text-muted);">Chưa có người thụ hưởng nào.</span>';
      return;
    }
    box.innerHTML = list.map(b => {
      const scope = b.bankName === 'NovaBank' ? 'Internal' : 'Interbank';
      return `<button type="button" class="chip-btn" onclick="pickBeneficiary('${b.beneficiaryAccountNumber}','${b.beneficiaryName}','${b.bankName}','${scope}')">${b.nickname} (${b.bankName})</button>`;
    }).join('');
  } catch { }
}

function pickBeneficiary(accNo, ownerName, bankName, scope) {
  document.getElementById('transferScope').value = scope;
  onScopeChange();
  document.getElementById('toAccountInput').value = accNo;
  if (scope === 'Interbank') {
    document.getElementById('externalBankCode').value = bankName;
    document.getElementById('externalOwnerName').value = ownerName;
  }
  lookupRecipient();
}

async function saveCurrentToBeneficiaries() {
  const accNo = document.getElementById('toAccountInput').value.trim();
  const scope = document.getElementById('transferScope').value;
  const bankName = scope === 'Interbank' ? document.getElementById('externalBankCode').value : 'NovaBank';
  let ownerName = document.getElementById('externalOwnerName').value.trim();

  if (!accNo) {
    showToast('Vui lòng nhập số tài khoản trước khi lưu.', 'error');
    return;
  }

  if (scope === 'Internal') {
    try {
      const lookup = await apiFetch(`/api/accounts/lookup?accountNumber=${encodeURIComponent(accNo)}`);
      ownerName = lookup.data.ownerFullName;
    } catch (err) {
      showToast(err.message, 'error');
      return;
    }
  }

  const nickname = prompt('Nhập tên gợi nhớ cho người thụ hưởng:', ownerName || accNo);
  if (!nickname) return;

  try {
    await apiFetch('/api/accounts/beneficiaries', {
      method: 'POST',
      body: JSON.stringify({
        nickname,
        beneficiaryAccountNumber: accNo,
        beneficiaryName: ownerName || accNo,
        bankName
      })
    });
    showToast('Đã lưu vào danh bạ thụ hưởng!');
    await loadBeneficiaries();
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function lookupRecipient() {
  const scope = document.getElementById('transferScope').value;
  const accNo = document.getElementById('toAccountInput').value.trim();
  const box = document.getElementById('recipientPreview');

  if (accNo.length < 6) {
    box.innerHTML = '<span style="color:var(--text-muted);">Nhập số tài khoản thụ hưởng để tự động kiểm tra tên chủ tài khoản.</span>';
    return;
  }

  if (scope === 'Interbank') {
    const bankCode = document.getElementById('externalBankCode').value;
    try {
      const res = await apiFetch(`/api/transfers/interbank-lookup?bankCode=${encodeURIComponent(bankCode)}&accountNumber=${encodeURIComponent(accNo)}`);
      const d = res.data;
      if (!document.getElementById('externalOwnerName').value.trim()) {
        document.getElementById('externalOwnerName').value = d.ownerFullName;
      }
      box.innerHTML = `
        <div style="display:flex;justify-content:space-between;align-items:center;">
          <div>
            <div style="font-size:12px;color:#7dd3fc;">${d.switchNetwork} · ${d.bankName}</div>
            <div style="font-weight:700;color:#34d399;font-size:15px;">${d.ownerFullName}</div>
          </div>
          <span class="badge badge-info">Liên ngân hàng</span>
        </div>
      `;
    } catch (err) {
      box.innerHTML = `<span style="color:#fca5a5;">${err.message}</span>`;
    }
    return;
  }

  try {
    const res = await apiFetch(`/api/accounts/lookup?accountNumber=${encodeURIComponent(accNo)}`);
    const d = res.data;
    box.innerHTML = `
      <div style="display:flex;justify-content:space-between;align-items:center;">
        <div>
          <div style="font-size:12px;color:var(--text-muted);">Chủ tài khoản nhận (Nội bộ)</div>
          <div style="font-weight:700;color:#34d399;font-size:15px;">${d.ownerFullName}</div>
        </div>
        ${statusBadgeHtml(d.status)}
      </div>
    `;
  } catch (err) {
    box.innerHTML = `<span style="color:#fca5a5;">${err.message}</span>`;
  }
}

function setQuickRecipient(accountNumber, scope = 'Internal') {
  document.getElementById('transferScope').value = scope;
  onScopeChange();
  document.getElementById('toAccountInput').value = accountNumber;
  lookupRecipient();
}

function setQuickAmount(amount) {
  document.getElementById('transferAmount').value = amount;
}

async function checkAuthPolicy() {
  const fromAccountNumber = document.getElementById('fromAccountSelect').value;
  const amount = Number(document.getElementById('transferAmount').value || 0);
  const useNewDevice = document.getElementById('simulateNewDevice').checked;
  const deviceId = useNewDevice ? 'NEW-DEVICE-' + Date.now() : getDeviceId();

  currentBiometricToken = null;
  const bioStatus = document.getElementById('biometricStatusText');
  if (bioStatus) {
    bioStatus.textContent = 'Chưa đối chiếu sinh trắc học.';
    bioStatus.style.color = '#fcd34d';
  }

  try {
    const res = await apiFetch('/api/transfers/check-auth-method', {
      method: 'POST',
      body: JSON.stringify({
        fromAccountNumber,
        amount,
        deviceId,
        deviceName: useNewDevice ? 'Thiết bị lạ mô phỏng' : 'Trình duyệt tin cậy',
        purpose: 'Transfer'
      })
    });

    const d = res.data;
    lastEvaluatedPolicy = { ...d, deviceId };

    document.getElementById('authPolicyResult').innerHTML = `
      <div>Phương thức bắt buộc: <span class="badge ${d.requiredMethod === 'Biometric' ? 'badge-warn' : 'badge-success'}">${d.requiredMethod}</span></div>
      <div style="margin-top:4px;">${d.reason}</div>
      <div class="mono" style="margin-top:6px;font-size:11.5px;color:#94a3b8;">
        Đơn lẻ &gt;10tr: <strong>${d.exceedsSingleLimit ? 'CÓ' : 'Không'}</strong> ·
        Tổng ngày (${formatVND(d.todayTotalBefore)} → ${formatVND(d.todayTotalAfter)}) &gt;20tr: <strong>${d.exceedsDailyLimit ? 'CÓ' : 'Không'}</strong> ·
        Thiết bị mới: <strong>${d.isNewDevice ? 'CÓ' : 'Không'}</strong>
      </div>
    `;

    if (d.requiredMethod === 'OTP') {
      document.getElementById('otpInputBox').classList.remove('hidden');
      document.getElementById('biometricInputBox').classList.add('hidden');
      document.getElementById('demoOtpHint').textContent = `SMS Demo OTP (${d.otpTtlSeconds}s): ${d.demoOtpCode}`;
      document.getElementById('transferOtpInput').value = d.demoOtpCode || '';
    } else {
      document.getElementById('otpInputBox').classList.add('hidden');
      document.getElementById('biometricInputBox').classList.remove('hidden');
    }
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function performBiometricEkyc() {
  try {
    const res = await apiFetch('/api/auth/biometric-verify', {
      method: 'POST',
      body: JSON.stringify({ livenessCheckCode: 'BLINK-OK' })
    });
    const d = res.data;
    currentBiometricToken = d.biometricToken;
    const statusEl = document.getElementById('biometricStatusText');
    if (statusEl) {
      statusEl.textContent = `Đã xác thực eKYC thành công · Độ khớp khuôn mặt: ${d.matchScore}% (HSM Token hợp lệ 5 phút)`;
      statusEl.style.color = '#34d399';
    }
    showToast(`eKYC Sinh trắc học thành công (${d.matchScore}%)!`);
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function handleTransferSubmit(e) {
  e.preventDefault();
  const btn = document.getElementById('transferSubmitBtn');
  btn.disabled = true;

  try {
    const scope = document.getElementById('transferScope').value;
    const useNewDevice = document.getElementById('simulateNewDevice').checked;
    const deviceId = lastEvaluatedPolicy?.deviceId || (useNewDevice ? 'NEW-DEVICE-TEMP' : getDeviceId());

    const payload = {
      fromAccountNumber: document.getElementById('fromAccountSelect').value,
      toAccountNumber: document.getElementById('toAccountInput').value.trim(),
      transferScope: scope,
      externalBankCode: scope === 'Interbank' ? document.getElementById('externalBankCode').value : null,
      externalOwnerName: scope === 'Interbank' ? document.getElementById('externalOwnerName').value.trim() : null,
      amount: Number(document.getElementById('transferAmount').value),
      note: document.getElementById('transferNote').value.trim() || 'Chuyển khoản trực tuyến',
      idempotencyKey: currentIdempotencyKey,
      deviceId,
      deviceName: useNewDevice ? 'Thiết bị mới' : 'Trình duyệt tin cậy',
      otpCode: document.getElementById('transferOtpInput').value.trim(),
      biometricVerified: Boolean(currentBiometricToken),
      biometricToken: currentBiometricToken,
      simulateCoreTimeout: document.getElementById('simulateTimeout').checked
    };

    const res = await apiFetch('/api/transfers', {
      method: 'POST',
      body: JSON.stringify(payload)
    });

    lastCompletedTransferPayload = { ...payload, simulateCoreTimeout: false };
    showToast('Chuyển khoản thành công!');
    currentIdempotencyKey = cryptoRandomKey(); // Tạo key mới cho lệnh tiếp theo
    updateIdempotencyBadge();
    lastEvaluatedPolicy = null;
    currentBiometricToken = null;
    renderTransferReceipt(res.data);
    await Promise.all([loadSourceAccounts(), loadTransferHistory()]);
  } catch (err) {
    showToast(err.message, 'error');
  } finally {
    btn.disabled = false;
  }
}

async function replayLastTransfer() {
  if (!lastCompletedTransferPayload) return;
  try {
    const res = await apiFetch('/api/transfers', {
      method: 'POST',
      body: JSON.stringify(lastCompletedTransferPayload)
    });
    renderTransferReceipt(res.data);
    showToast(res.data.idempotentReplay ? 'Idempotent Replay: Không trừ tiền lần 2!' : 'Đã kiểm tra.', 'info');
  } catch (err) {
    showToast(err.message, 'error');
  }
}

function renderTransferReceipt(trf) {
  const card = document.getElementById('receiptCard');
  card.classList.remove('hidden');
  document.getElementById('replayTransferBtn')?.classList.remove('hidden');

  const badge = document.getElementById('receiptStatusBadge');
  if (badge) {
    badge.className = trf.idempotentReplay ? 'badge badge-info' : 'badge badge-success';
    badge.textContent = trf.idempotentReplay ? 'Idempotent Replay (Không trừ lần 2)' : 'Completed';
  }

  document.getElementById('receiptBody').innerHTML = `
    <div style="display:grid;gap:10px;font-size:14px;">
      <div style="display:flex;justify-content:space-between;"><span>Mã giao dịch</span><strong class="mono">${trf.transferCode}</strong></div>
      <div style="display:flex;justify-content:space-between;"><span>IdempotencyKey</span><strong class="mono" style="font-size:12px;">${trf.idempotencyKey || '-'}</strong></div>
      <div style="display:flex;justify-content:space-between;"><span>Loại / Xác thực</span><strong>${trf.transferScope} · ${trf.authMethod}</strong></div>
      <div style="display:flex;justify-content:space-between;"><span>Từ tài khoản</span><strong class="mono">${trf.fromAccountNumber}</strong></div>
      <div style="display:flex;justify-content:space-between;"><span>Đến tài khoản</span><strong class="mono">${trf.toAccountNumber} (${trf.toOwnerName}${trf.externalBankCode ? ' - ' + trf.externalBankCode : ''})</strong></div>
      <div style="display:flex;justify-content:space-between;"><span>Số tiền</span><strong class="mono amount-plus">${formatVND(trf.amount)}</strong></div>
      <div style="display:flex;justify-content:space-between;"><span>Phí giao dịch</span><strong class="mono">${formatVND(trf.fee)}</strong></div>
      <div style="display:flex;justify-content:space-between;"><span>Số dư còn lại</span><strong class="mono">${formatVND(trf.balanceAfter)}</strong></div>
      <div style="display:flex;justify-content:space-between;"><span>Nội dung</span><span>${trf.note}</span></div>
      <div style="display:flex;justify-content:space-between;"><span>Thời gian</span><span>${formatDateTime(trf.createdAt)}</span></div>
    </div>
  `;
}

async function loadTransferHistory() {
  try {
    const res = await apiFetch('/api/transfers');
    const items = res.data || [];
    const tbody = document.getElementById('transferHistoryBody');

    if (!items.length) {
      tbody.innerHTML = '<tr><td colspan="7" style="text-align:center;color:var(--text-muted);">Chưa có lệnh chuyển khoản nào.</td></tr>';
      return;
    }

    tbody.innerHTML = items.map(t => `
      <tr>
        <td class="mono">${t.transferCode}</td>
        <td><span class="badge badge-info">${t.transferScope}</span> <span class="mono" style="font-size:11.5px;">${t.authMethod}</span></td>
        <td class="mono">${t.fromAccountNumber}<br><small style="color:var(--text-muted);">${t.fromOwnerName}</small></td>
        <td class="mono">${t.toAccountNumber}${t.externalBankCode ? ` (${t.externalBankCode})` : ''}<br><small style="color:var(--text-muted);">${t.toOwnerName}</small></td>
        <td class="mono" style="font-weight:700;">${formatVND(t.amount)}<br><small style="color:var(--text-muted);">Phí: ${formatVND(t.fee)}</small></td>
        <td>${t.note}</td>
        <td style="font-size:12.5px;color:var(--text-muted);">${formatDateTime(t.createdAt)}</td>
      </tr>
    `).join('');
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function requestBillOtp() {
  try {
    const res = await apiFetch('/api/transfers/check-auth-method', {
      method: 'POST',
      body: JSON.stringify({
        fromAccountNumber: document.getElementById('billAccountSelect').value,
        amount: Number(document.getElementById('billAmount').value || 0),
        deviceId: getDeviceId(),
        purpose: 'BillPayment'
      })
    });
    if (res.data.requiredMethod === 'OTP') {
      document.getElementById('billOtpHint').textContent = `SMS OTP: ${res.data.demoOtpCode}`;
      document.getElementById('billOtpInput').value = res.data.demoOtpCode || '';
    } else {
      document.getElementById('billOtpHint').textContent = res.data.reason;
    }
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function handleBillSubmit(e) {
  e.preventDefault();
  try {
    const res = await apiFetch('/api/transfers/bill-payments', {
      method: 'POST',
      body: JSON.stringify({
        fromAccountNumber: document.getElementById('billAccountSelect').value,
        providerCode: document.getElementById('billProviderSelect').value,
        customerRef: document.getElementById('billCustomerRef').value.trim(),
        amount: Number(document.getElementById('billAmount').value),
        idempotencyKey: cryptoRandomKey(),
        deviceId: getDeviceId(),
        otpCode: document.getElementById('billOtpInput').value.trim(),
        biometricVerified: document.getElementById('billBiometricCheck').checked
      })
    });
    showToast(`Thanh toán hóa đơn ${res.data.billCode} thành công!`);
    await Promise.all([loadSourceAccounts(), loadBillHistory()]);
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function loadBillHistory() {
  try {
    const res = await apiFetch('/api/transfers/bill-payments');
    const items = res.data || [];
    const tbody = document.getElementById('billHistoryBody');
    if (!items.length) {
      tbody.innerHTML = '<tr><td colspan="5" style="text-align:center;color:var(--text-muted);">Chưa có hóa đơn nào.</td></tr>';
      return;
    }
    tbody.innerHTML = items.map(b => `
      <tr>
        <td class="mono">${b.billCode}</td>
        <td>${b.providerCode}</td>
        <td class="mono">${b.customerRef}</td>
        <td class="mono" style="font-weight:700;">${formatVND(b.amount)}</td>
        <td style="font-size:12px;color:var(--text-muted);">${formatDateTime(b.paidAt)}</td>
      </tr>
    `).join('');
  } catch { }
}
