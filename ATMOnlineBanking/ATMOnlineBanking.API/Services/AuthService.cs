using System.Security.Cryptography;
using ATMOnlineBanking.API.Data;
using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ATMOnlineBanking.API.Services;

public class AuthService
{
    private readonly AppDbContext _db;
    private readonly TokenService _tokenService;

    public AuthService(AppDbContext db, TokenService tokenService)
    {
        _db = db;
        _tokenService = tokenService;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest req, string? ipAddress)
    {
        var username = req.Username.Trim().ToLowerInvariant();
        var email = req.Email.Trim().ToLowerInvariant();
        var cccd = req.IdentityNumber.Trim();

        if (await _db.Users.AnyAsync(u => u.Username == username))
            throw new ApiException("Tên đăng nhập đã tồn tại.", StatusCodes.Status409Conflict);

        if (await _db.Users.AnyAsync(u => u.Email == email))
            throw new ApiException("Email đã được sử dụng.", StatusCodes.Status409Conflict);

        if (await _db.Users.AnyAsync(u => u.IdentityNumber == cccd))
            throw new ApiException("Số CCCD/CMND đã được đăng ký.", StatusCodes.Status409Conflict);

        await using var tx = await _db.Database.BeginTransactionAsync();

        var user = new User
        {
            Username = username,
            PasswordHash = SecurityHelper.HashSecret(req.Password),
            FullName = req.FullName.Trim(),
            Email = email,
            Phone = req.Phone.Trim(),
            IdentityNumber = cccd,
            Role = "Customer",
            Status = "Active"
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        var accountNumber = await GenerateUniqueAccountNumberAsync();
        var account = new BankAccount
        {
            UserId = user.Id,
            AccountNumber = accountNumber,
            AccountType = "Checking",
            Balance = 1_000_000m, // Quà chào mừng mở tài khoản demo 1.000.000đ
            DailyTransferLimit = 100_000_000m,
            DailyWithdrawalLimit = 20_000_000m,
            Status = "Active"
        };

        _db.BankAccounts.Add(account);
        await _db.SaveChangesAsync();

        var cardNumber = await GenerateUniqueCardNumberAsync();
        var card = new AtmCard
        {
            AccountId = account.Id,
            CardNumber = cardNumber,
            PinHash = SecurityHelper.HashSecret(req.Pin),
            Status = "Active",
            IssuedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddYears(5)
        };
        _db.AtmCards.Add(card);

        _db.Transactions.Add(new Transaction
        {
            ReferenceCode = SecurityHelper.GenerateCode("TXN"),
            AccountId = account.Id,
            Type = "Deposit",
            Amount = 1_000_000m,
            BalanceAfter = 1_000_000m,
            Channel = "Online",
            Description = "Thưởng mở tài khoản mới trực tuyến",
            Status = "Success"
        });

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = user.Id,
            Action = "REGISTER",
            Detail = $"Đăng ký tài khoản mới {user.Username} - STK {accountNumber}",
            IpAddress = ipAddress
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        var (token, expiresAt) = _tokenService.GenerateToken(user);
        return new AuthResponse
        {
            Token = token,
            ExpiresAt = expiresAt,
            User = MapProfile(user)
        };
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest req, string? ipAddress)
    {
        var username = req.Username.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == username);

        if (user is null || !SecurityHelper.VerifySecret(req.Password, user.PasswordHash))
            throw new ApiException("Tên đăng nhập hoặc mật khẩu không đúng.", StatusCodes.Status401Unauthorized);

        if (user.Status != "Active")
            throw new ApiException("Tài khoản của bạn đang bị khóa. Vui lòng liên hệ quản trị viên.", StatusCodes.Status403Forbidden);

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = user.Id,
            Action = "LOGIN",
            Detail = $"Đăng nhập thành công ({user.Username})",
            IpAddress = ipAddress
        });
        await _db.SaveChangesAsync();

        var (token, expiresAt) = _tokenService.GenerateToken(user);
        return new AuthResponse
        {
            Token = token,
            ExpiresAt = expiresAt,
            User = MapProfile(user)
        };
    }

    public async Task<UserProfileDto> GetProfileAsync(int userId)
    {
        var user = await _db.Users.FindAsync(userId)
            ?? throw new ApiException("Không tìm thấy người dùng.", StatusCodes.Status404NotFound);
        return MapProfile(user);
    }

    public async Task ChangePasswordAsync(int userId, ChangePasswordRequest req, string? ipAddress)
    {
        var user = await _db.Users.FindAsync(userId)
            ?? throw new ApiException("Không tìm thấy người dùng.", StatusCodes.Status404NotFound);

        if (!SecurityHelper.VerifySecret(req.CurrentPassword, user.PasswordHash))
            throw new ApiException("Mật khẩu hiện tại không chính xác.", StatusCodes.Status400BadRequest);

        user.PasswordHash = SecurityHelper.HashSecret(req.NewPassword);
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = user.Id,
            Action = "CHANGE_PASSWORD",
            Detail = "Đổi mật khẩu đăng nhập thành công",
            IpAddress = ipAddress
        });
        await _db.SaveChangesAsync();
    }

    public async Task<List<UserDeviceDto>> GetUserDevicesAsync(int userId)
    {
        return await _db.UserDevices
            .Where(d => d.UserId == userId)
            .OrderByDescending(d => d.LastSeenAt)
            .Select(d => new UserDeviceDto
            {
                Id = d.Id,
                DeviceId = d.DeviceId,
                DeviceName = d.DeviceName,
                IsTrusted = d.IsTrusted,
                FirstSeenAt = d.FirstSeenAt,
                LastSeenAt = d.LastSeenAt
            })
            .ToListAsync();
    }

    public async Task RevokeDeviceAsync(int userId, int deviceId, string? ipAddress)
    {
        var device = await _db.UserDevices.FirstOrDefaultAsync(d => d.Id == deviceId && d.UserId == userId)
            ?? throw new ApiException("Không tìm thấy thiết bị.", StatusCodes.Status404NotFound);

        device.IsTrusted = false;
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "REVOKE_TRUSTED_DEVICE",
            Detail = $"Thu hồi độ tin cậy thiết bị {device.DeviceName} ({device.DeviceId})",
            IpAddress = ipAddress
        });
        await _db.SaveChangesAsync();
    }

    internal async Task<string> GenerateUniqueAccountNumberAsync()
    {
        for (var i = 0; i < 20; i++)
        {
            var candidate = $"1000{RandomNumberGenerator.GetInt32(100000, 999999)}";
            if (!await _db.BankAccounts.AnyAsync(a => a.AccountNumber == candidate))
                return candidate;
        }
        throw new ApiException("Không thể cấp số tài khoản mới.", StatusCodes.Status500InternalServerError);
    }

    internal async Task<string> GenerateUniqueCardNumberAsync()
    {
        for (var i = 0; i < 20; i++)
        {
            var part1 = RandomNumberGenerator.GetInt32(100000, 999999);
            var part2 = RandomNumberGenerator.GetInt32(100000, 999999);
            var candidate = $"9704{part1}{part2}";
            if (!await _db.AtmCards.AnyAsync(c => c.CardNumber == candidate))
                return candidate;
        }
        throw new ApiException("Không thể cấp số thẻ ATM mới.", StatusCodes.Status500InternalServerError);
    }

    public static UserProfileDto MapProfile(User u) => new()
    {
        Id = u.Id,
        Username = u.Username,
        FullName = u.FullName,
        Email = u.Email,
        Phone = u.Phone,
        IdentityNumber = u.IdentityNumber,
        Role = u.Role,
        Status = u.Status,
        BiometricEnrolled = u.BiometricEnrolled,
        CreatedAt = u.CreatedAt
    };
}
