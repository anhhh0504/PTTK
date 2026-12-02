let dashboardAccounts = [];
let revealedCards = new Set();

document.addEventListener('DOMContentLoaded', async () => {
  const user = requireAuth();
  if (!user) return;

  await loadDashboardData();

  document.getElementById('openAccountForm')?.addEventListener('submit', handleCreateAccount);
  document.getElementById('openSavingsForm')?.addEventListener('submit', handleOpenSavings);
  document.getElementById('depositForm')?.addEventListener('submit', handleDeposit);
  document.getElementById('limitsForm')?.addEventListener('submit', handleUpdateLimits);
});

async function loadDashboardData() {
  try {
    const [accRes, txRes, savRes, devRes] = await Promise.all([
      apiFetch('/api/accounts'),
      apiFetch('/api/transactions?page=1&pageSize=6'),
      apiFetch('/api/accounts/savings'),
      apiFetch('/api/auth/devices')
    ]);

    dashboardAccounts = accRes.data || [];
    renderDashboardSummary(dashboardAccounts);
    renderAccountCards(dashboardAccounts);
    renderSavingsTable(savRes.data || []);
    renderDevicesTable(devRes.data || []);
    renderRecentTransactions(txRes.data?.items || []);
  } catch (err) {
    showToast(err.message, 'error');
  }
}

function renderDashboardSummary(accounts) {
  const totalBalance = accounts.reduce((sum, a) => sum + Number(a.balance || 0), 0);
  const activeAccounts = accounts.filter(a => a.status === 'Active').length;
  const totalCards = accounts.reduce((sum, a) => sum + (a.cards?.length || 0), 0);

  document.getElementById('totalBalanceEl').textContent = formatVND(totalBalance);
  document.getElementById('totalAccountsEl').textContent = `${activeAccounts} / ${accounts.length}`;
  document.getElementById('totalCardsEl').textContent = totalCards;
}

function renderAccountCards(accounts) {
  const container = document.getElementById('accountsContainer');
  if (!accounts.length) {
    container.innerHTML = '<div class="card"><p>Bạn chưa có tài khoản ngân hàng nào.</p></div>';
    return;
  }

  container.innerHTML = accounts.map(acc => {
    const isSavings = acc.accountType === 'Savings';
    const card = acc.cards?.[0];
    const isRevealed = card && revealedCards.has(card.id);
    const cardDisplay = card
      ? (isRevealed ? card.cardNumber.replace(/(\d{4})(?=\d)/g, '$1 ') : card.maskedCardNumber)
      : 'Không phát hành thẻ ATM';

    return `
      <div class="bank-card ${isSavings ? 'savings' : ''}">
        <div style="display:flex;justify-content:space-between;align-items:center;">
          <div style="display:flex;align-items:center;gap:10px;">
            <div class="chip"></div>
            <div>
              <div style="font-size:12px;color:#cbd5e1;">${isSavings ? 'Tài khoản Tiết kiệm' : 'Tài khoản Thanh toán'}</div>
              <div class="mono" style="font-weight:700;font-size:15px;">STK: ${acc.accountNumber}</div>
            </div>
          </div>
          ${statusBadgeHtml(acc.status)}
        </div>

        <div style="margin:14px 0 6px;">
          <div style="font-size:12px;color:#cbd5e1;">Số dư khả dụng</div>
          <div class="mono" style="font-size:24px;font-weight:800;">${formatVND(acc.balance)}</div>
        </div>

        <div style="border-top:1px solid rgba(255,255,255,0.14);padding-top:10px;display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;gap:8px;">
          <div>
            <div style="font-size:11px;color:#94a3b8;">Thẻ ATM liên kết ${card ? statusBadgeHtml(card.status) : ''}</div>
            <div class="mono" style="font-size:13.5px;margin-top:2px;">${cardDisplay}</div>
          </div>
          <div style="display:flex;gap:6px;flex-wrap:wrap;">
            ${card ? `<button class="btn btn-secondary btn-sm" onclick="toggleRevealCard(${card.id})">${isRevealed ? 'Ẩn thẻ' : 'Hiện thẻ'}</button>` : ''}
            ${card && card.status === 'Active' ? `<button class="btn btn-danger btn-sm" onclick="emergencyLockCard(${card.id})">Khóa thẻ khẩn cấp</button>` : ''}
            <button class="btn btn-primary btn-sm" onclick="openDepositModal(${acc.id}, '${acc.accountNumber}')">+ Nạp tiền</button>
            <button class="btn btn-secondary btn-sm" onclick="openLimitsModal(${acc.id}, ${acc.dailyTransferLimit}, ${acc.dailyWithdrawalLimit})">Hạn mức</button>
          </div>
        </div>
      </div>
    `;
  }).join('');
}

function toggleRevealCard(cardId) {
  if (revealedCards.has(cardId)) revealedCards.delete(cardId);
  else revealedCards.add(cardId);
  renderAccountCards(dashboardAccounts);
}

async function emergencyLockCard(cardId) {
  if (!confirm('Xác nhận KHÓA THẺ KHẨN CẤP ngay lập tức? Thẻ sẽ bị chặn mọi giao dịch ATM.')) return;
  try {
    await apiFetch(`/api/accounts/cards/${cardId}/emergency-lock`, { method: 'POST' });
    showToast('Đã khóa thẻ khẩn cấp thành công!');
    await loadDashboardData();
  } catch (err) {
    showToast(err.message, 'error');
  }
}

function renderSavingsTable(list) {
  const tbody = document.getElementById('savingsBody');
  if (!list.length) {
    tbody.innerHTML = '<tr><td colspan="7" style="text-align:center;color:var(--text-muted);">Chưa có sổ tiết kiệm nào.</td></tr>';
    return;
  }
  tbody.innerHTML = list.map(s => `
    <tr>
      <td class="mono">${s.savingsCode}</td>
      <td class="mono">${s.sourceAccountNumber}</td>
      <td class="mono" style="font-weight:700;">${formatVND(s.principalAmount)}</td>
      <td>${s.termMonths} tháng · ${s.interestRate}%/năm</td>
      <td style="font-size:12.5px;">${formatDateTime(s.maturityDate)}</td>
      <td>${statusBadgeHtml(s.status)}</td>
      <td>
        ${s.status === 'Active'
          ? `<button class="btn btn-secondary btn-sm" onclick="settleSavings(${s.id})">Tất toán</button>`
          : `<span class="mono" style="color:#34d399;font-size:12px;">Đã nhận ${formatVND(s.settledAmount)}</span>`}
      </td>
    </tr>
  `).join('');
}

function renderDevicesTable(list) {
  const tbody = document.getElementById('devicesBody');
  if (!tbody) return;
  if (!list.length) {
    tbody.innerHTML = '<tr><td colspan="5" style="text-align:center;color:var(--text-muted);">Chưa có thiết bị tin cậy nào. Giao dịch đầu tiên sẽ yêu cầu Sinh trắc học.</td></tr>';
    return;
  }
  tbody.innerHTML = list.map(d => `
    <tr>
      <td class="mono">${d.deviceId}</td>
      <td>${d.deviceName}</td>
      <td>${d.isTrusted ? '<span class="badge badge-success">Tin cậy</span>' : '<span class="badge badge-warn">Chưa tin cậy</span>'}</td>
      <td style="font-size:12.5px;color:var(--text-muted);">${formatDateTime(d.lastSeenAt)}</td>
      <td>
        ${d.isTrusted ? `<button class="btn btn-danger btn-sm" onclick="revokeDevice(${d.id})">Thu hồi tin cậy</button>` : '<span style="font-size:12px;color:var(--text-muted);">Đã thu hồi</span>'}
      </td>
    </tr>
  `).join('');
}

async function revokeDevice(id) {
  if (!confirm('Thu hồi độ tin cậy thiết bị này? Giao dịch tiếp theo sẽ bắt buộc xác thực Sinh trắc học theo QĐ 2345.')) return;
  try {
    await apiFetch(`/api/auth/devices/${id}/revoke`, { method: 'POST' });
    showToast('Đã thu hồi độ tin cậy thiết bị!');
    await loadDashboardData();
  } catch (err) {
    showToast(err.message, 'error');
  }
}

function renderRecentTransactions(items) {
  const tbody = document.getElementById('recentTxBody');
  if (!items.length) {
    tbody.innerHTML = '<tr><td colspan="7" style="text-align:center;color:var(--text-muted);">Chưa có giao dịch nào.</td></tr>';
    return;
  }

  tbody.innerHTML = items.map(t => {
    const credit = isCreditType(t.type);
    return `
      <tr>
        <td class="mono">${t.referenceCode}</td>
        <td>${txTypeLabel(t.type)}</td>
        <td><span class="badge badge-info">${t.channel}</span></td>
        <td><span class="mono" style="font-size:12px;">${t.authMethod || '-'}</span></td>
        <td class="mono ${credit ? 'amount-plus' : 'amount-minus'}">${credit ? '+' : '-'}${formatVND(t.amount)}</td>
        <td class="mono">${formatVND(t.balanceAfter)}</td>
        <td style="color:var(--text-muted);font-size:12.5px;">${formatDateTime(t.createdAt)}</td>
      </tr>
    `;
  }).join('');
}

function openModal(id) {
  document.getElementById(id)?.classList.add('open');
}

function closeModal(id) {
  document.getElementById(id)?.classList.remove('open');
}

function openSavingsModal() {
  const sel = document.getElementById('savingsSourceAccount');
  const active = dashboardAccounts.filter(a => a.status === 'Active');
  sel.innerHTML = active.map(a => `<option value="${a.id}">${a.accountNumber} — ${formatVND(a.balance)}</option>`).join('');
  openModal('openSavingsModal');
}

function openDepositModal(accountId, accountNumber) {
  document.getElementById('depositAccountId').value = accountId;
  document.getElementById('depositAccountLabel').textContent = accountNumber;
  document.getElementById('depositAmount').value = '2000000';
  openModal('depositModal');
}

function openLimitsModal(accountId, transferLimit, withdrawLimit) {
  document.getElementById('limitsAccountId').value = accountId;
  document.getElementById('limitTransferInput').value = transferLimit;
  document.getElementById('limitWithdrawInput').value = withdrawLimit;
  openModal('limitsModal');
}

async function handleCreateAccount(e) {
  e.preventDefault();
  try {
    const accountType = document.getElementById('newAccountType').value;
    const pin = document.getElementById('newAccountPin').value.trim();
    await apiFetch('/api/accounts', {
      method: 'POST',
      body: JSON.stringify({ accountType, pin })
    });
    showToast('Mở tài khoản mới thành công!');
    closeModal('openAccountModal');
    await loadDashboardData();
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function handleOpenSavings(e) {
  e.preventDefault();
  try {
    await apiFetch('/api/accounts/savings', {
      method: 'POST',
      body: JSON.stringify({
        sourceAccountId: Number(document.getElementById('savingsSourceAccount').value),
        principalAmount: Number(document.getElementById('savingsAmount').value),
        termMonths: Number(document.getElementById('savingsTerm').value)
      })
    });
    showToast('Mở sổ tiết kiệm thành công!');
    closeModal('openSavingsModal');
    await loadDashboardData();
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function settleSavings(id) {
  if (!confirm('Xác nhận tất toán sổ tiết kiệm này về tài khoản nguồn?')) return;
  try {
    const res = await apiFetch(`/api/accounts/savings/${id}/settle`, { method: 'POST' });
    showToast(`Tất toán thành công! Nhận ${formatVND(res.data.settledAmount)}`);
    await loadDashboardData();
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function handleDeposit(e) {
  e.preventDefault();
  try {
    const id = document.getElementById('depositAccountId').value;
    const amount = Number(document.getElementById('depositAmount').value);
    const description = document.getElementById('depositDesc').value.trim();
    await apiFetch(`/api/accounts/${id}/deposit`, {
      method: 'POST',
      body: JSON.stringify({ amount, description })
    });
    showToast(`Nạp ${formatVND(amount)} thành công!`);
    closeModal('depositModal');
    await loadDashboardData();
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function handleUpdateLimits(e) {
  e.preventDefault();
  try {
    const id = document.getElementById('limitsAccountId').value;
    const dailyTransferLimit = Number(document.getElementById('limitTransferInput').value);
    const dailyWithdrawalLimit = Number(document.getElementById('limitWithdrawInput').value);
    await apiFetch(`/api/accounts/${id}/limits`, {
      method: 'PATCH',
      body: JSON.stringify({ dailyTransferLimit, dailyWithdrawalLimit })
    });
    showToast('Cập nhật hạn mức giao dịch thành công!');
    closeModal('limitsModal');
    await loadDashboardData();
  } catch (err) {
    showToast(err.message, 'error');
  }
}
