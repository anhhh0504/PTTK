function requireAuth(allowedRoles = null) {
  const token = getToken();
  const user = getCurrentUser();
  if (!token || !user) {
    window.location.href = 'login.html';
    return null;
  }

  if (allowedRoles) {
    const roles = Array.isArray(allowedRoles) ? allowedRoles : [allowedRoles];
    if (!roles.includes(user.role)) {
      showToast('Bạn không có quyền truy cập trang quản trị.', 'error');
      window.location.href = 'dashboard.html';
      return null;
    }
  }

  renderSidebarUser(user);
  return user;
}

function renderSidebarUser(user) {
  const nameEl = document.getElementById('sidebarUserName');
  const roleEl = document.getElementById('sidebarUserRole');
  const adminLink = document.getElementById('adminNavLink');

  if (nameEl) nameEl.textContent = user.fullName || user.username;
  if (roleEl) {
    roleEl.textContent = user.role === 'Admin'
      ? 'Quản trị viên (Admin)'
      : user.role === 'Operator'
        ? 'Vận hành ATM (Operator)'
        : user.role === 'BankStaff'
          ? 'Nhân viên Ngân hàng'
          : 'Khách hàng';
  }
  if (adminLink && !['Admin', 'Operator', 'BankStaff'].includes(user.role)) {
    adminLink.classList.add('hidden');
  }
}

function logout() {
  clearSession();
  window.location.href = 'login.html';
}

document.addEventListener('DOMContentLoaded', () => {
  const loginForm = document.getElementById('loginForm');
  const registerForm = document.getElementById('registerForm');
  const tabLogin = document.getElementById('tabLogin');
  const tabRegister = document.getElementById('tabRegister');

  if (tabLogin && tabRegister && loginForm && registerForm) {
    tabLogin.addEventListener('click', () => {
      tabLogin.classList.add('active');
      tabRegister.classList.remove('active');
      loginForm.classList.remove('hidden');
      registerForm.classList.add('hidden');
    });

    tabRegister.addEventListener('click', () => {
      tabRegister.classList.add('active');
      tabLogin.classList.remove('active');
      registerForm.classList.remove('hidden');
      loginForm.classList.add('hidden');
    });
  }

  if (loginForm) {
    loginForm.addEventListener('submit', async (e) => {
      e.preventDefault();
      const btn = loginForm.querySelector('button[type="submit"]');
      btn.disabled = true;
      try {
        const username = document.getElementById('loginUsername').value.trim();
        const password = document.getElementById('loginPassword').value;
        const res = await apiFetch('/api/auth/login', {
          method: 'POST',
          skipAuthRedirect: true,
          body: JSON.stringify({ username, password })
        });
        saveSession(res.data.token, res.data.user);
        showToast('Đăng nhập thành công!');
        const role = res.data.user.role;
        window.location.href = ['Admin', 'Operator', 'BankStaff'].includes(role) ? 'admin.html' : 'dashboard.html';
      } catch (err) {
        showToast(err.message, 'error');
      } finally {
        btn.disabled = false;
      }
    });
  }

  if (registerForm) {
    registerForm.addEventListener('submit', async (e) => {
      e.preventDefault();
      const btn = registerForm.querySelector('button[type="submit"]');
      btn.disabled = true;
      try {
        const payload = {
          username: document.getElementById('regUsername').value.trim(),
          password: document.getElementById('regPassword').value,
          fullName: document.getElementById('regFullName').value.trim(),
          email: document.getElementById('regEmail').value.trim(),
          phone: document.getElementById('regPhone').value.trim(),
          identityNumber: document.getElementById('regIdentity').value.trim(),
          pin: document.getElementById('regPin').value.trim()
        };
        const res = await apiFetch('/api/auth/register', {
          method: 'POST',
          skipAuthRedirect: true,
          body: JSON.stringify(payload)
        });
        saveSession(res.data.token, res.data.user);
        showToast('Đăng ký & cấp thẻ ATM thành công! Tặng 1.000.000 VND khởi tạo.');
        window.location.href = 'dashboard.html';
      } catch (err) {
        showToast(err.message, 'error');
      } finally {
        btn.disabled = false;
      }
    });
  }
});

function fillDemoLogin(username, password) {
  const u = document.getElementById('loginUsername');
  const p = document.getElementById('loginPassword');
  if (u && p) {
    u.value = username;
    p.value = password;
  }
}
