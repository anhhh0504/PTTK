let atmMachines = [];
let selectedMachineId = null;
let atmSession = null;
let sessionTimerInterval = null;
let sessionSecondsLeft = 0;
let lastWithdrawPayload = null;
let currentWithdrawIdemKey = generateAtmIdemKey();

function generateAtmIdemKey() {
  return 'ATM-IDEM-' + Date.now() + '-' + Math.random().toString(36).slice(2, 8);
}

document.addEventListener('DOMContentLoaded', async () => {
  const user = getCurrentUser();
  if (user) {
    renderSidebarUser(user);
    document.getElementById('guestLoginHint')?.classList.add('hidden');
    await loadMyCardsForQuickInsert();
  } else {
    document.getElementById('myCardsBox')?.classList.add('hidden');
    document.getElementById('logoutBtn')?.classList.add('hidden');
  }

  await loadAtmMachines();
});

function setSessionStateBadge(text) {
  const el = document.getElementById('atmSessionStateBadge');
  if (el) el.textContent = `Phiên: ${text}`;
}

function setMachineStateBadge(status) {
  const el = document.getElementById('atmMachineStateBadge');
  if (!el) return;
  const labelMap = {
    Off: 'ATM: Tắt (Off)',
    Online: 'ATM: Sẵn sàng (Online)',
    Serving: 'ATM: Đang phục vụ (Serving)',
    OutOfCash: 'ATM: Hết tiền (OutOfCash)',
    Maintenance: 'ATM: Bảo trì (Maintenance)'
  };
  el.textContent = labelMap[status] || `ATM: ${status}`;
}

function updateHardwareStatus(dispenserStatus = 'Sẵn sàng', cardStatus = 'Sẵn sàng') {
  const cr = document.getElementById('hwCardReader');
  const cd = document.getElementById('hwCashDispenser');
  if (cr) cr.textContent = `CardReader: ${cardStatus}`;
  if (cd) cd.textContent = `CashDispenser: ${dispenserStatus}`;
}

function startSessionCountdown(seconds = 120) {
  stopSessionCountdown();
  sessionSecondsLeft = seconds;
  const badge = document.getElementById('atmTimerBadge');
  badge?.classList.remove('hidden');
  if (badge) badge.textContent = `Còn: ${sessionSecondsLeft}s`;

  sessionTimerInterval = setInterval(async () => {
    sessionSecondsLeft -= 1;
    if (badge) badge.textContent = `Còn: ${Math.max(0, sessionSecondsLeft)}s`;
    if (sessionSecondsLeft <= 0) {
      stopSessionCountdown();
      await ejectCard('TimedOut');
    }
  }, 1000);
}

function stopSessionCountdown() {
  if (sessionTimerInterval) {
    clearInterval(sessionTimerInterval);
    sessionTimerInterval = null;
  }
  document.getElementById('atmTimerBadge')?.classList.add('hidden');
}

async function loadAtmMachines() {
  try {
    const res = await apiFetch('/api/atm/machines', { skipAuthRedirect: true });
    atmMachines = res.data || [];
    const select = document.getElementById('atmMachineSelect');
    select.innerHTML = atmMachines.map(m =>
      `<option value="${m.id}">${m.machineCode} — ${m.location} (${m.status} | Quỹ: ${formatVND(m.cashAvailable)})</option>`
    ).join('');

    if (!selectedMachineId || !atmMachines.some(m => m.id === selectedMachineId)) {
      const firstOnline = atmMachines.find(m => m.status === 'Online') || atmMachines[0];
      if (firstOnline) selectedMachineId = firstOnline.id;
    }
    if (selectedMachineId) select.value = selectedMachineId;

    select.onchange = () => {
      selectedMachineId = Number(select.value);
      renderMachinesList();
    };

    renderMachinesList();
  } catch (err) {
    showToast(err.message, 'error');
  }
}

function renderMachinesList() {
  const selected = atmMachines.find(m => m.id === selectedMachineId);
  if (selected) setMachineStateBadge(selected.status);

  const container = document.getElementById('machinesStatusList');
  container.innerHTML = atmMachines.map(m => {
    const denomSummary = (m.denominations || [])
      .map(d => `${(d.denomination / 1000)}k: <strong>${d.quantity}</strong> tờ`)
      .join(' · ');

    return `
      <div style="padding:12px;border-radius:10px;border:1px solid ${m.id === selectedMachineId ? 'var(--primary)' : 'var(--border)'};background:rgba(13,21,38,0.7);cursor:pointer;" onclick="selectMachine(${m.id})">
        <div style="display:flex;justify-content:space-between;align-items:center;">
          <div>
            <div class="mono" style="font-weight:700;font-size:13.5px;">${m.machineCode}</div>
            <div style="font-size:12px;color:var(--text-muted);">${m.location}</div>
          </div>
          <div style="text-align:right;">
            ${statusBadgeHtml(m.status)}
            <div class="mono" style="font-size:12.5px;margin-top:4px;font-weight:700;">${formatVND(m.cashAvailable)}</div>
          </div>
        </div>
        <div class="mono" style="font-size:11.5px;color:#94a3b8;margin-top:8px;padding-top:6px;border-top:1px solid rgba(148,163,184,0.12);">
          ${denomSummary || 'Chưa cấu hình khay tiền'}
        </div>
      </div>
    `;
  }).join('');
}

function selectMachine(id) {
  selectedMachineId = id;
  document.getElementById('atmMachineSelect').value = id;
  renderMachinesList();
}

async function loadMyCardsForQuickInsert() {
  try {
    const res = await apiFetch('/api/atm/cards', { skipAuthRedirect: true });
    const cards = res.data || [];
    const box = document.getElementById('myCardsChips');
    if (!cards.length) {
      box.innerHTML = '<span style="font-size:12px;color:var(--text-muted);">Bạn chưa có thẻ ATM nào.</span>';
      return;
    }
    box.innerHTML = cards.map(c =>
      `<button type="button" class="chip-btn mono" onclick="insertCard('${c.cardNumber}', '')">${c.maskedCardNumber} (${c.status})</button>`
    ).join('');
  } catch { }
}

function insertCard(cardNumber, pin = '') {
  document.getElementById('atmCardInput').value = cardNumber;
  if (pin) document.getElementById('atmPinInput').value = pin;
  startCardSession();
}

async function startCardSession() {
  const cardNumber = document.getElementById('atmCardInput').value.replace(/\s+/g, '').trim();
  const machineId = Number(document.getElementById('atmMachineSelect').value);
  if (!cardNumber) {
    showToast('Vui lòng nhập số thẻ để đưa vào đầu đọc.', 'error');
    return;
  }

  try {
    const res = await apiFetch('/api/atm/insert-card', {
      method: 'POST',
      skipAuthRedirect: true,
      body: JSON.stringify({ machineId, cardNumber })
    });
    const d = res.data;
    atmSession = {
      sessionCode: d.sessionCode,
      cardNumber,
      pin: '',
      info: null
    };
    setSessionStateBadge('Chờ PIN (WaitingPin)');
    setMachineStateBadge(d.machineStatus);
    updateHardwareStatus('Sẵn sàng', `Đã giữ thẻ (${d.maskedCardNumber})`);
    startSessionCountdown(d.timeoutSecondsRemaining || 120);
    await loadAtmMachines();
    showToast(d.message, 'info');
  } catch (err) {
    showToast(err.message, 'error');
  }
}

function pressKeypad(digit) {
  const pinInput = document.getElementById('atmPinInput');
  if (pinInput.value.length < 6) pinInput.value += digit;
}

function clearKeypad() { document.getElementById('atmPinInput').value = ''; }
function backspaceKeypad() {
  const pinInput = document.getElementById('atmPinInput');
  pinInput.value = pinInput.value.slice(0, -1);
}

async function verifyAtmCard() {
  const cardNumber = document.getElementById('atmCardInput').value.replace(/\s+/g, '').trim();
  const pin = document.getElementById('atmPinInput').value.trim();
  const machineId = Number(document.getElementById('atmMachineSelect').value);

  if (!cardNumber || pin.length !== 6) {
    showToast('Vui lòng nhập số thẻ và mã PIN gồm 6 chữ số.', 'error');
    return;
  }

  try {
    const res = await apiFetch('/api/atm/verify-card', {
      method: 'POST',
      skipAuthRedirect: true,
      body: JSON.stringify({
        cardNumber,
        pin,
        machineId,
        sessionCode: atmSession?.sessionCode || null
      })
    });

    atmSession = {
      sessionCode: res.data.sessionCode,
      cardNumber,
      pin,
      info: res.data
    };
    showAtmPanel('menu');
    renderAtmHeaderInfo();
    setSessionStateBadge('Chọn giao dịch');
    if (res.data.machineStatus) setMachineStateBadge(res.data.machineStatus);
    startSessionCountdown(res.data.timeoutSecondsRemaining || 120);
    await loadAtmMachines();
    showToast('Xác thực thẻ ATM thành công!');
  } catch (err) {
    if (err.message.includes('GIỮ THẺ') || err.message.includes('Retained')) {
      stopSessionCountdown();
      atmSession = null;
      setSessionStateBadge('GIỮ THẺ (CardRetained)');
      updateHardwareStatus('Sẵn sàng', 'Đã nuốt thẻ (Retained)');
      await loadAtmMachines();
    }
    showToast(err.message, 'error');
  }
}

function renderAtmHeaderInfo() {
  if (!atmSession?.info) return;
  const d = atmSession.info;
  document.getElementById('atmSessionCodeEl').textContent = atmSession.sessionCode || '-';
  document.getElementById('atmOwnerName').textContent = d.ownerName;
  document.getElementById('atmCardMasked').textContent = d.maskedCardNumber;
  document.getElementById('atmBalanceEl').textContent = formatVND(d.balance);
  document.getElementById('atmRemainingLimitEl').textContent = formatVND(d.remainingDailyLimit);
}

function showAtmPanel(panel) {
  ['atmStepAuth', 'atmStepMenu', 'atmStepWithdraw', 'atmStepTransfer', 'atmStepDeposit', 'atmStepPin', 'atmStepReceipt'].forEach(id => {
    document.getElementById(id)?.classList.add('hidden');
  });
  const map = {
    auth: 'atmStepAuth',
    menu: 'atmStepMenu',
    withdraw: 'atmStepWithdraw',
    transfer: 'atmStepTransfer',
    deposit: 'atmStepDeposit',
    pin: 'atmStepPin',
    receipt: 'atmStepReceipt'
  };
  document.getElementById(map[panel])?.classList.remove('hidden');
  if (panel === 'withdraw') {
    currentWithdrawIdemKey = generateAtmIdemKey();
    const el = document.getElementById('atmWithdrawIdemEl');
    if (el) el.textContent = `Key: ${currentWithdrawIdemKey}`;
  }
  if (panel === 'menu') setSessionStateBadge('Chọn giao dịch');
}

async function ejectCard(reason = 'CustomerCompleted') {
  stopSessionCountdown();
  const sessionCode = atmSession?.sessionCode;
  if (sessionCode) {
    try {
      const res = await apiFetch('/api/atm/eject-card', {
        method: 'POST',
        skipAuthRedirect: true,
        body: JSON.stringify({ sessionCode, reason })
      });
      if (res.data?.machineStatus) setMachineStateBadge(res.data.machineStatus);
    } catch { }
  }

  atmSession = null;
  lastWithdrawPayload = null;
  document.getElementById('atmPinInput').value = '';
  showAtmPanel('auth');
  setSessionStateBadge(reason === 'TimedOut' ? 'Hết giờ → Trả thẻ' : 'Trả thẻ → Chờ thẻ');
  updateHardwareStatus('Sẵn sàng', 'Sẵn sàng');
  await loadAtmMachines();
  showToast(reason === 'TimedOut' ? 'Hết giờ chờ thao tác! Máy ATM đã tự động trả thẻ.' : 'Đã trả thẻ ATM. Cảm ơn quý khách!', 'info');
}

async function executeWithdraw(amount) {
  if (!atmSession) return;
  const val = Number(amount || document.getElementById('customWithdrawAmount').value);
  if (!val || val < 50000) {
    showToast('Số tiền rút tối thiểu 50.000 VND.', 'error');
    return;
  }

  const simulateJam = document.getElementById('simulateDispenserJam').checked;
  setSessionStateBadge('Đang xử lý rút tiền...');
  updateHardwareStatus(simulateJam ? 'Đang nhả tiền (Lỗi kẹt)' : 'Đang đếm & nhả tiền', 'Đang giữ thẻ');

  const payload = {
    machineId: Number(document.getElementById('atmMachineSelect').value),
    cardNumber: atmSession.cardNumber,
    pin: atmSession.pin,
    amount: val,
    sessionCode: atmSession.sessionCode,
    idempotencyKey: currentWithdrawIdemKey,
    simulateDispenserJam: simulateJam
  };

  try {
    const res = await apiFetch('/api/atm/withdraw', {
      method: 'POST',
      skipAuthRedirect: true,
      body: JSON.stringify(payload)
    });

    lastWithdrawPayload = payload;
    atmSession.info.balance = res.data.balanceAfter;
    if (!res.data.reversed) {
      atmSession.info.remainingDailyLimit = Math.max(0, atmSession.info.remainingDailyLimit - val);
      showToast('Rút tiền thành công!');
    } else {
      showToast(res.data.message, 'error');
    }

    startSessionCountdown(120);
    renderAtmReceipt(res.data, true);
    await loadAtmMachines();
  } catch (err) {
    setSessionStateBadge('Chọn giao dịch');
    updateHardwareStatus('Sẵn sàng', 'Đang giữ thẻ');
    showToast(err.message, 'error');
  }
}

async function replayLastWithdraw() {
  if (!lastWithdrawPayload) return;
  try {
    const res = await apiFetch('/api/atm/withdraw', {
      method: 'POST',
      skipAuthRedirect: true,
      body: JSON.stringify(lastWithdrawPayload)
    });
    renderAtmReceipt(res.data, true);
    showToast(res.data.message, 'info');
  } catch (err) {
    showToast(err.message, 'error');
  }
}

function onAtmTransferScopeChange() {
  const scope = document.getElementById('atmTransferScope').value;
  document.getElementById('atmExternalBankGroup').classList.toggle('hidden', scope !== 'Interbank');
}

async function executeAtmTransfer() {
  if (!atmSession) return;
  const scope = document.getElementById('atmTransferScope').value;
  setSessionStateBadge('Đang chuyển khoản...');
  try {
    const res = await apiFetch('/api/atm/transfer', {
      method: 'POST',
      skipAuthRedirect: true,
      body: JSON.stringify({
        machineId: Number(document.getElementById('atmMachineSelect').value),
        cardNumber: atmSession.cardNumber,
        pin: atmSession.pin,
        transferScope: scope,
        externalBankCode: scope === 'Interbank' ? document.getElementById('atmExternalBankCode').value : null,
        toAccountNumber: document.getElementById('atmTransferToAccount').value.trim(),
        amount: Number(document.getElementById('atmTransferAmount').value),
        note: document.getElementById('atmTransferNote').value.trim(),
        sessionCode: atmSession.sessionCode,
        idempotencyKey: generateAtmIdemKey()
      })
    });

    atmSession.info.balance = res.data.balanceAfter;
    startSessionCountdown(120);
    renderAtmReceipt(res.data, false);
    showToast('Chuyển khoản tại ATM thành công!');
  } catch (err) {
    setSessionStateBadge('Chọn giao dịch');
    showToast(err.message, 'error');
  }
}

async function executeInquiry() {
  if (!atmSession) return;
  try {
    const res = await apiFetch('/api/atm/inquiry', {
      method: 'POST',
      skipAuthRedirect: true,
      body: JSON.stringify({
        machineId: Number(document.getElementById('atmMachineSelect').value),
        cardNumber: atmSession.cardNumber,
        pin: atmSession.pin,
        sessionCode: atmSession.sessionCode
      })
    });
    atmSession.info.balance = res.data.balanceAfter;
    startSessionCountdown(120);
    renderAtmReceipt(res.data, false);
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function executeAtmDeposit() {
  if (!atmSession) return;
  const val = Number(document.getElementById('atmDepositAmount').value);
  if (!val || val < 50000) {
    showToast('Số tiền nộp tối thiểu 50.000 VND.', 'error');
    return;
  }

  try {
    const res = await apiFetch('/api/atm/deposit', {
      method: 'POST',
      skipAuthRedirect: true,
      body: JSON.stringify({
        machineId: Number(document.getElementById('atmMachineSelect').value),
        cardNumber: atmSession.cardNumber,
        pin: atmSession.pin,
        amount: val,
        sessionCode: atmSession.sessionCode,
        idempotencyKey: generateAtmIdemKey()
      })
    });

    atmSession.info.balance = res.data.balanceAfter;
    startSessionCountdown(120);
    renderAtmReceipt(res.data, false);
    await loadAtmMachines();
    showToast('Nộp tiền thành công!');
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function executeChangePin() {
  if (!atmSession) return;
  const newPin = document.getElementById('atmNewPin').value.trim();
  const confirmPin = document.getElementById('atmConfirmPin').value.trim();

  if (!/^\d{6}$/.test(newPin)) {
    showToast('Mã PIN mới phải gồm đúng 6 chữ số.', 'error');
    return;
  }
  if (newPin !== confirmPin) {
    showToast('Xác nhận mã PIN không khớp.', 'error');
    return;
  }

  try {
    await apiFetch('/api/atm/change-pin', {
      method: 'POST',
      skipAuthRedirect: true,
      body: JSON.stringify({
        cardNumber: atmSession.cardNumber,
        currentPin: atmSession.pin,
        newPin
      })
    });

    atmSession.pin = newPin;
    document.getElementById('atmNewPin').value = '';
    document.getElementById('atmConfirmPin').value = '';
    startSessionCountdown(120);
    showAtmPanel('menu');
    showToast('Đổi mã PIN thẻ ATM thành công!');
  } catch (err) {
    showToast(err.message, 'error');
  }
}

function renderAtmReceipt(r, allowReplay = false) {
  showAtmPanel('receipt');
  setSessionStateBadge(r.reversed ? 'Đã đảo giao dịch (Reversal)' : 'Hoàn tất · In biên lai');
  updateHardwareStatus(r.reversed ? 'Lỗi kẹt khay (Đã hoàn tiền)' : 'Sẵn sàng', 'Đang giữ thẻ');
  if (r.machineStatus) setMachineStateBadge(r.machineStatus);

  document.getElementById('replayWithdrawBtn')?.classList.toggle('hidden', !allowReplay);

  const titleEl = document.getElementById('atmReceiptTitle');
  const badgeEl = document.getElementById('atmReceiptBadge');
  if (r.idempotentReplay) {
    titleEl.textContent = 'BIÊN LAI TRUY VẤN LẠI (IDEMPOTENT REPLAY)';
    titleEl.style.color = '#7dd3fc';
    badgeEl.className = 'badge badge-info';
    badgeEl.textContent = 'Không trừ lần 2';
  } else if (r.reversed) {
    titleEl.textContent = 'BIÊN LAI ĐẢO GIAO DỊCH (REVERSAL)';
    titleEl.style.color = '#fcd34d';
    badgeEl.className = 'badge badge-warn';
    badgeEl.textContent = 'Đã hoàn tiền';
  } else {
    titleEl.textContent = 'BIÊN LAI GIAO DỊCH ATM (ReceiptPrinter)';
    titleEl.style.color = '#34d399';
    badgeEl.className = 'badge badge-success';
    badgeEl.textContent = 'Thành công';
  }

  const notesHtml = (r.dispensedNotes && r.dispensedNotes.length)
    ? `<div style="display:flex;justify-content:space-between;"><span>Tiền nhả ra</span><span class="mono">${r.dispensedNotes.map(n => `${n.quantity}×${n.denomination / 1000}k`).join(', ')}</span></div>`
    : '';

  const revHtml = r.reversalReferenceCode
    ? `<div style="display:flex;justify-content:space-between;"><span>Mã lệnh đảo</span><strong class="mono" style="color:#fcd34d;">${r.reversalReferenceCode}</strong></div>`
    : '';

  document.getElementById('atmReceiptContent').innerHTML = `
    <div style="display:grid;gap:8px;font-size:13.5px;">
      <div style="display:flex;justify-content:space-between;"><span>Mã tham chiếu</span><strong class="mono">${r.referenceCode}</strong></div>
      ${revHtml}
      <div style="display:flex;justify-content:space-between;"><span>Máy ATM</span><strong class="mono">${r.machineCode}</strong></div>
      <div style="display:flex;justify-content:space-between;"><span>Loại GD</span><strong>${txTypeLabel(r.type)}</strong></div>
      <div style="display:flex;justify-content:space-between;"><span>Số thẻ</span><strong class="mono">${r.maskedCardNumber}</strong></div>
      ${r.relatedAccountNumber ? `<div style="display:flex;justify-content:space-between;"><span>TK thụ hưởng</span><strong class="mono">${r.relatedAccountNumber}</strong></div>` : ''}
      <div style="display:flex;justify-content:space-between;"><span>Số tiền</span><strong class="mono">${formatVND(r.amount)}</strong></div>
      ${notesHtml}
      <div style="display:flex;justify-content:space-between;"><span>Số dư hiện tại</span><strong class="mono" style="color:#34d399;">${formatVND(r.balanceAfter)}</strong></div>
      <div style="display:flex;justify-content:space-between;"><span>Thời gian</span><span>${formatDateTime(r.createdAt)}</span></div>
      <div style="margin-top:4px;font-size:12.5px;color:#bae6fd;">${r.message}</div>
    </div>
  `;
}
