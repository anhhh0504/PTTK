const API_BASE = (() => {
  const custom = localStorage.getItem('api_base');
  if (custom) return custom.replace(/\/$/, '');
  if (window.location.protocol === 'file:' || (window.location.port && !['5000', '5001', '5123', '7000', '7001'].includes(window.location.port) && window.location.hostname === 'localhost')) {
    return 'http://localhost:5000';
  }
  return '';
})();

function getDeviceId() {
  const user = getCurrentUser();
  const key = user?.username ? `novabank_device_id_${user.username}` : 'novabank_device_id';
  let id = localStorage.getItem(key);
  if (!id) {
    if (user?.username === 'nguyenvana') id = 'DEVICE-AN-WEB-TRUSTED';
    else if (user?.username === 'tranthib') id = 'DEVICE-BINH-WEB-TRUSTED';
    else id = 'DEVICE-WEB-' + (user?.username || 'GUEST').toUpperCase();
    localStorage.setItem(key, id);
  }
  return id;
}

function getToken() {
  return localStorage.getItem('auth_token');
}

function getCurrentUser() {
  try {
    const raw = localStorage.getItem('auth_user');
    return raw ? JSON.parse(raw) : null;
  } catch {
    return null;
  }
}

function saveSession(token, user) {
  localStorage.setItem('auth_token', token);
  localStorage.setItem('auth_user', JSON.stringify(user));
}

function clearSession() {
  localStorage.removeItem('auth_token');
  localStorage.removeItem('auth_user');
}

async function apiFetch(path, options = {}) {
  const headers = {
    'Content-Type': 'application/json',
    ...(options.headers || {})
  };

  const token = getToken();
  if (token) {
    headers['Authorization'] = `Bearer ${token}`;
  }

  const response = await fetch(`${API_BASE}${path}`, {
    ...options,
    headers
  });

  let payload = null;
  try {
    payload = await response.json();
  } catch {
    payload = null;
  }

  if (response.status === 401 && !options.skipAuthRedirect) {
    clearSession();
    if (!window.location.pathname.endsWith('login.html')) {
      window.location.href = 'login.html';
    }
  }

  if (!response.ok || (payload && payload.success === false)) {
    throw new Error(payload?.message || `Lỗi kết nối (${response.status})`);
  }

  return payload;
}

function formatVND(amount) {
  const num = Number(amount || 0);
  return new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' }).format(num);
}

function formatDateTime(iso) {
  if (!iso) return '';
  const d = new Date(iso);
  return d.toLocaleString('vi-VN', {
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit'
  });
}

function txTypeLabel(type) {
  const map = {
    Deposit: 'Nạp tiền / Tất toán',
    Withdraw: 'Rút / Mở tiết kiệm',
    TransferOut: 'Chuyển tiền nội bộ',
    TransferIn: 'Nhận tiền đến',
    InterbankOut: 'Chuyển liên ngân hàng',
    AtmWithdraw: 'Rút tiền ATM',
    AtmDeposit: 'Nộp tiền ATM',
    AtmTransferOut: 'Chuyển khoản tại ATM',
    AtmInquiry: 'Vấn tin số dư ATM',
    BillPayment: 'Thanh toán hóa đơn',
    Reversal: 'Đảo giao dịch (Hoàn tiền)'
  };
  return map[type] || type;
}

function isCreditType(type) {
  return type === 'Deposit' || type === 'TransferIn' || type === 'AtmDeposit' || type === 'Reversal';
}

function statusBadgeHtml(status) {
  const map = {
    Active: 'badge-success',
    Online: 'badge-success',
    Success: 'badge-success',
    Completed: 'badge-success',
    Matched: 'badge-success',
    Paid: 'badge-success',
    Settled: 'badge-info',
    Serving: 'badge-info',
    Maintenance: 'badge-warn',
    Frozen: 'badge-warn',
    Reversed: 'badge-warn',
    Off: 'badge-danger',
    OutOfCash: 'badge-danger',
    Locked: 'badge-danger',
    Retained: 'badge-danger',
    Discrepancy: 'badge-danger',
    Closed: 'badge-danger',
    Expired: 'badge-danger',
    Failed: 'badge-danger'
  };
  const cls = map[status] || 'badge-info';
  return `<span class="badge ${cls}">${status}</span>`;
}

function showToast(message, type = 'success') {
  let container = document.getElementById('toastContainer');
  if (!container) {
    container = document.createElement('div');
    container.id = 'toastContainer';
    container.className = 'toast-container';
    document.body.appendChild(container);
  }

  const toast = document.createElement('div');
  toast.className = `toast ${type}`;
  toast.textContent = message;
  container.appendChild(toast);
  setTimeout(() => toast.remove(), 4500);
}
