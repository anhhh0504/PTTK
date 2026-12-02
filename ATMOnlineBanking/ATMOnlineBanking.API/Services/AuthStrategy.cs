using System.Security.Cryptography;
using ATMOnlineBanking.API.Data;
using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ATMOnlineBanking.API.Services;

// ============================================================================
// Mẫu thiết kế STRATEGY (Chương 5 - Đồ án 9): IAuthenticator
// Các lớp chiến lược: PinAuthenticator, OtpAuthenticator, BiometricAuthenticator
// ============================================================================
public class AuthVerificationContext
{
    public int UserId { get; set; }
    public AtmCard? Card { get; set; }
    public string? Pin { get; set; }
    public string? OtpCode { get; set; }
    public string? Purpose { get; set; }
    public bool BiometricVerified { get; set; }
    public string? BiometricToken { get; set; }
    public string? IpAddress { get; set; }
}

public interface IAuthenticator
{
    string MethodName { get; }
    Task VerifyAsync(AuthVerificationContext ctx);
}

public class PinAuthenticator : IAuthenticator
{
    private readonly AppDbContext _db;
    private const int MaxPinAttempts = 3;

    public PinAuthenticator(AppDbContext db) => _db = db;
    public string MethodName => "PIN";

    public async Task VerifyAsync(AuthVerificationContext ctx)
    {
        var card = ctx.Card ?? throw new ApiException("Không tìm thấy thẻ ATM.", StatusCodes.Status404NotFound);
        var pin = ctx.Pin ?? string.Empty;

        if (card.ExpiresAt <= DateTime.UtcNow)
        {
            card.Status = "Expired";
            await _db.SaveChangesAsync();
            throw new ApiException("Thẻ ATM đã hết hạn sử dụng.", StatusCodes.Status403Forbidden);
        }

        if (card.Status == "Retained")
            throw new ApiException("Thẻ ATM đã bị máy ATM giữ (Retained) do nhập sai PIN quá số lần quy định. Vui lòng liên hệ nhân viên ngân hàng.", StatusCodes.Status403Forbidden);

        if (card.Status == "Locked")
            throw new ApiException("Thẻ ATM đang bị khóa. Vui lòng liên hệ quản trị viên để mở khóa.", StatusCodes.Status403Forbidden);

        if (card.Status != "Active")
            throw new ApiException("Thẻ ATM hiện không khả dụng.", StatusCodes.Status403Forbidden);

        if (!SecurityHelper.VerifySecret(pin, card.PinHash))
        {
            card.FailedPinAttempts += 1;
            var remaining = MaxPinAttempts - card.FailedPinAttempts;
            if (card.FailedPinAttempts >= MaxPinAttempts)
            {
                card.Status = "Retained"; // Nhánh <<extend>> Giữ thẻ theo Đồ án 9
                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = card.Account.UserId,
                    Action = "ATM_CARD_RETAINED",
                    Detail = $"Máy ATM giữ thẻ {SecurityHelper.MaskCardNumber(card.CardNumber)} do nhập sai PIN {MaxPinAttempts} lần",
                    IpAddress = ctx.IpAddress
                });
            }

            await _db.SaveChangesAsync();

            if (card.Status == "Retained")
                throw new ApiException("Bạn đã nhập sai PIN 3 lần. Máy ATM đã GIỮ THẺ để đảm bảo an toàn!", StatusCodes.Status403Forbidden);

            throw new ApiException($"Mã PIN không chính xác. Bạn còn {remaining} lần thử trước khi máy giữ thẻ.", StatusCodes.Status401Unauthorized);
        }

        if (card.FailedPinAttempts > 0)
        {
            card.FailedPinAttempts = 0;
            await _db.SaveChangesAsync();
        }
    }
}

public class OtpAuthenticator : IAuthenticator
{
    private readonly OtpSmsGatewayService _otpGateway;

    public OtpAuthenticator(AppDbContext db) => _otpGateway = new OtpSmsGatewayService(db);
    public string MethodName => "OTP";

    public Task VerifyAsync(AuthVerificationContext ctx)
    {
        var purpose = string.IsNullOrWhiteSpace(ctx.Purpose) ? "Transfer" : ctx.Purpose;
        return _otpGateway.VerifyOtpAsync(ctx.UserId, purpose, ctx.OtpCode ?? string.Empty);
    }
}

public class BiometricAuthenticator : IAuthenticator
{
    private readonly AppDbContext _db;
    private readonly HsmSecurityService _hsm;

    public BiometricAuthenticator(AppDbContext db, HsmSecurityService hsm)
    {
        _db = db;
        _hsm = hsm;
    }

    public string MethodName => "Biometric";

    public async Task VerifyAsync(AuthVerificationContext ctx)
    {
        var user = await _db.Users.FindAsync(ctx.UserId)
            ?? throw new ApiException("Không tìm thấy người dùng.", StatusCodes.Status404NotFound);

        if (!user.BiometricEnrolled)
            throw new ApiException("Khách hàng chưa đăng ký sinh trắc học CCCD gắn chip.", StatusCodes.Status403Forbidden);

        if (!string.IsNullOrWhiteSpace(ctx.BiometricToken))
        {
            if (!_hsm.VerifyBiometricToken(ctx.BiometricToken, ctx.UserId, out var error))
                throw new ApiException(error, StatusCodes.Status401Unauthorized);
            return;
        }

        if (!ctx.BiometricVerified)
            throw new ApiException("Giao dịch vượt ngưỡng QĐ 2345/QĐ-NHNN hoặc trên thiết bị mới: bắt buộc xác thực Sinh trắc học (FaceID/eKYC).", StatusCodes.Status400BadRequest);
    }
}

// ============================================================================
// Quy tắc chọn phương thức xác thực theo Quyết định 2345/QĐ-NHNN
// ============================================================================
public class AuthPolicyService
{
    private readonly AppDbContext _db;
    private readonly HsmSecurityService _hsm;
    private readonly OtpSmsGatewayService _otpGateway;

    public const decimal SingleTxBiometricThreshold = 10_000_000m;
    public const decimal DailyTotalBiometricThreshold = 20_000_000m;

    public AuthPolicyService(AppDbContext db, HsmSecurityService hsm, OtpSmsGatewayService otpGateway)
    {
        _db = db;
        _hsm = hsm;
        _otpGateway = otpGateway;
    }

    public async Task<AuthMethodEvaluationResponse> EvaluateAsync(
        int userId,
        int accountId,
        decimal amount,
        string deviceId,
        string deviceName,
        string purpose,
        bool generateOtpIfOtpRequired)
    {
        var cleanDevice = string.IsNullOrWhiteSpace(deviceId) ? "WEB-DEFAULT" : deviceId.Trim();
        var device = await _db.UserDevices
            .FirstOrDefaultAsync(d => d.UserId == userId && d.DeviceId == cleanDevice);

        var isNewDevice = device is null || !device.IsTrusted;

        var todayStart = DateTime.UtcNow.Date;
        var todayOutAmounts = await _db.Transactions
            .Where(t => t.AccountId == accountId
                && t.Status == "Success"
                && t.CreatedAt >= todayStart
                && (t.Type == "TransferOut" || t.Type == "InterbankOut" || t.Type == "BillPayment" || t.Type == "AtmTransferOut"))
            .Select(t => t.Amount)
            .ToListAsync();

        var todayTotalBefore = todayOutAmounts.Sum();
        var todayTotalAfter = todayTotalBefore + amount;
        var exceedsSingleLimit = amount > SingleTxBiometricThreshold;
        var exceedsDailyLimit = todayTotalAfter > DailyTotalBiometricThreshold;

        string requiredMethod;
        string reason;

        if (exceedsSingleLimit)
        {
            requiredMethod = "Biometric";
            reason = "QĐ 2345/QĐ-NHNN: Giao dịch đơn lẻ trên 10.000.000 VND bắt buộc xác thực Sinh trắc học.";
        }
        else if (exceedsDailyLimit)
        {
            requiredMethod = "Biometric";
            reason = $"QĐ 2345/QĐ-NHNN: Tổng giá trị giao dịch trong ngày ({todayTotalAfter:N0} VND) vượt 20.000.000 VND, bắt buộc Sinh trắc học.";
        }
        else if (isNewDevice)
        {
            requiredMethod = "Biometric";
            reason = "QĐ 2345/QĐ-NHNN: Giao dịch lần đầu trên thiết bị mới/chưa tin cậy, bắt buộc xác thực Sinh trắc học.";
        }
        else
        {
            requiredMethod = "OTP";
            reason = "Giao dịch <= 10.000.000 VND/lần và tổng ngày <= 20.000.000 VND trên thiết bị tin cậy: dùng mã OTP/SMS (hiệu lực 180s).";
        }

        string? demoOtp = null;
        if (requiredMethod == "OTP" && generateOtpIfOtpRequired)
        {
            var userPhone = await _db.Users
                .Where(u => u.Id == userId)
                .Select(u => u.Phone)
                .FirstOrDefaultAsync();
            demoOtp = await _otpGateway.DispatchOtpAsync(userId, purpose, userPhone);
        }

        return new AuthMethodEvaluationResponse
        {
            RequiredMethod = requiredMethod,
            Reason = reason,
            IsNewDevice = isNewDevice,
            ExceedsSingleLimit = exceedsSingleLimit,
            ExceedsDailyLimit = exceedsDailyLimit,
            SingleTxThreshold = SingleTxBiometricThreshold,
            DailyTotalThreshold = DailyTotalBiometricThreshold,
            TodayTotalBefore = todayTotalBefore,
            TodayTotalAfter = todayTotalAfter,
            OtpTtlSeconds = OtpSmsGatewayService.OtpTtlSeconds,
            DemoOtpCode = demoOtp
        };
    }

    public async Task RegisterTrustedDeviceIfVerifiedAsync(int userId, string deviceId, string deviceName)
    {
        var cleanDevice = string.IsNullOrWhiteSpace(deviceId) ? "WEB-DEFAULT" : deviceId.Trim();
        var device = await _db.UserDevices
            .FirstOrDefaultAsync(d => d.UserId == userId && d.DeviceId == cleanDevice);

        if (device is null)
        {
            _db.UserDevices.Add(new UserDevice
            {
                UserId = userId,
                DeviceId = cleanDevice,
                DeviceName = string.IsNullOrWhiteSpace(deviceName) ? "Thiết bị mới đã xác thực eKYC" : deviceName.Trim(),
                IsTrusted = true,
                FirstSeenAt = DateTime.UtcNow,
                LastSeenAt = DateTime.UtcNow
            });
        }
        else
        {
            device.IsTrusted = true;
            device.LastSeenAt = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync();
    }

    public IAuthenticator ResolveStrategy(string method) => method switch
    {
        "PIN" => new PinAuthenticator(_db),
        "Biometric" => new BiometricAuthenticator(_db, _hsm),
        _ => new OtpAuthenticator(_db)
    };
}
