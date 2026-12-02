using System.Security.Cryptography;
using System.Text;
using ATMOnlineBanking.API.Data;
using ATMOnlineBanking.API.DTOs;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ATMOnlineBanking.API.Services;

// ============================================================================
// Tác nhân ngoài & Thiết bị bảo mật (Đồ án 9):
// 1. HsmSecurityService: Thiết bị bảo mật khóa (HSM)
// 2. OtpSmsGatewayService: Dịch vụ OTP/SMS (TTL 180s, tối đa 5 lần sai)
// 3. EkycBiometricService: Hệ thống định danh điện tử (CCCD gắn chip / FaceID)
// 4. InterbankSwitchService: Mạng chuyển mạch thẻ liên ngân hàng (NAPAS 24/7)
// ============================================================================

public class HsmSecurityService
{
    private readonly byte[] _hsmMasterKey;

    public HsmSecurityService(IConfiguration config)
    {
        var rawKey = config["Jwt:Key"] ?? "ATMOnlineBanking_HSM_MasterKey_2026_Default!";
        _hsmMasterKey = SHA256.HashData(Encoding.UTF8.GetBytes($"HSM::{rawKey}"));
    }

    public string SignBiometricToken(int userId, string identityNumber, double matchScore)
    {
        var expUnix = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds();
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
        var payload = $"{userId}:{identityNumber}:{matchScore:F1}:{expUnix}:{nonce}";
        var payloadB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload));
        var sig = ComputeHmacHex(payloadB64);
        return $"BIO.{payloadB64}.{sig}";
    }

    public bool VerifyBiometricToken(string? token, int expectedUserId, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(token))
        {
            error = "Thiếu chứng thực sinh trắc học từ Hệ thống định danh điện tử (eKYC).";
            return false;
        }

        var parts = token.Split('.');
        if (parts.Length != 3 || parts[0] != "BIO")
        {
            error = "Token sinh trắc học eKYC không đúng định dạng.";
            return false;
        }

        var expectedSig = ComputeHmacHex(parts[1]);
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedSig),
                Encoding.UTF8.GetBytes(parts[2])))
        {
            error = "Chữ ký HSM của token sinh trắc học không hợp lệ.";
            return false;
        }

        string payload;
        try
        {
            payload = Encoding.UTF8.GetString(Convert.FromBase64String(parts[1]));
        }
        catch
        {
            error = "Dữ liệu token sinh trắc học bị hỏng.";
            return false;
        }

        var fields = payload.Split(':');
        if (fields.Length != 5
            || !int.TryParse(fields[0], out var tokenUserId)
            || !long.TryParse(fields[3], out var expUnix))
        {
            error = "Nội dung token sinh trắc học không hợp lệ.";
            return false;
        }

        if (tokenUserId != expectedUserId)
        {
            error = "Token sinh trắc học không khớp với chủ tài khoản đang thực hiện giao dịch.";
            return false;
        }

        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expUnix)
        {
            error = "Phiên xác thực sinh trắc học đã hết hạn (quá 5 phút). Vui lòng quét lại khuôn mặt.";
            return false;
        }

        return true;
    }

    public string EncryptPinBlock(string cardNumber, string pin)
    {
        var input = $"{cardNumber[^4..]}|{pin}";
        return ComputeHmacHex(input);
    }

    private string ComputeHmacHex(string data)
    {
        using var hmac = new HMACSHA256(_hsmMasterKey);
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(data)));
    }
}

public class OtpSmsGatewayService
{
    private readonly AppDbContext _db;
    public const int OtpTtlSeconds = 180;
    public const int MaxOtpFailedAttempts = 5;

    public OtpSmsGatewayService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<string> DispatchOtpAsync(int userId, string purpose, string? phone = null)
    {
        // Vô hiệu hóa các mã OTP cũ chưa dùng cùng mục đích
        var oldOtps = await _db.OtpCodes
            .Where(o => o.UserId == userId && o.Purpose == purpose && !o.IsUsed)
            .ToListAsync();
        foreach (var old in oldOtps)
        {
            old.IsUsed = true;
        }

        var code = RandomNumberGenerator.GetInt32(100000, 999999).ToString();
        _db.OtpCodes.Add(new OtpCode
        {
            UserId = userId,
            Code = code,
            Purpose = purpose,
            ExpiresAt = DateTime.UtcNow.AddSeconds(OtpTtlSeconds),
            FailedAttempts = 0,
            IsUsed = false
        });

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "OTP_SMS_DISPATCHED",
            Detail = $"Cổng OTP/SMS phát hành mã cho mục đích {purpose} (hiệu lực {OtpTtlSeconds}s)" + (string.IsNullOrWhiteSpace(phone) ? "" : $" tới {phone}"),
            IpAddress = "SMS-GATEWAY"
        });

        await _db.SaveChangesAsync();
        return code;
    }

    public async Task VerifyOtpAsync(int userId, string purpose, string rawCode)
    {
        var code = (rawCode ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(code))
            throw new ApiException("Giao dịch yêu cầu mã xác thực OTP/SMS.", StatusCodes.Status400BadRequest);

        var otp = await _db.OtpCodes
            .Where(o => o.UserId == userId && !o.IsUsed && o.Purpose == purpose)
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefaultAsync();

        if (otp is null)
            throw new ApiException("Chưa có mã OTP hợp lệ cho giao dịch này. Vui lòng bấm lấy mã OTP mới.", StatusCodes.Status401Unauthorized);

        if (otp.ExpiresAt <= DateTime.UtcNow)
        {
            otp.IsUsed = true;
            await _db.SaveChangesAsync();
            throw new ApiException("Mã OTP đã hết hiệu lực (quá 180 giây). Vui lòng yêu cầu mã OTP mới.", StatusCodes.Status401Unauthorized);
        }

        if (otp.Code != code)
        {
            otp.FailedAttempts += 1;
            var remaining = MaxOtpFailedAttempts - otp.FailedAttempts;
            if (otp.FailedAttempts >= MaxOtpFailedAttempts)
            {
                otp.IsUsed = true;
                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "OTP_LOCKED",
                    Detail = $"Hủy mã OTP mục đích {purpose} do nhập sai quá {MaxOtpFailedAttempts} lần",
                    IpAddress = "SMS-GATEWAY"
                });
            }
            await _db.SaveChangesAsync();

            if (remaining <= 0)
                throw new ApiException($"Bạn đã nhập sai OTP quá {MaxOtpFailedAttempts} lần. Mã OTP đã bị hủy, vui lòng yêu cầu mã mới.", StatusCodes.Status401Unauthorized);

            throw new ApiException($"Mã OTP không chính xác. Còn {remaining} lần thử.", StatusCodes.Status401Unauthorized);
        }

        otp.IsUsed = true;
        await _db.SaveChangesAsync();
    }
}

public class EkycBiometricService
{
    private readonly AppDbContext _db;
    private readonly HsmSecurityService _hsm;

    public EkycBiometricService(AppDbContext db, HsmSecurityService hsm)
    {
        _db = db;
        _hsm = hsm;
    }

    public async Task<BiometricVerifyResponse> VerifyFaceAgainstCccdAsync(int userId, string? livenessCheckCode, string? ipAddress)
    {
        var user = await _db.Users.FindAsync(userId)
            ?? throw new ApiException("Không tìm thấy thông tin khách hàng.", StatusCodes.Status404NotFound);

        if (!user.BiometricEnrolled)
            throw new ApiException("Khách hàng chưa đối chiếu sinh trắc học với CCCD gắn chip (Bộ Công an C06).", StatusCodes.Status403Forbidden);

        // Mô phỏng điểm khớp sinh trắc học từ 96.2% đến 99.7% (ngưỡng đạt >= 95%)
        var matchScore = Math.Round(96.2 + (RandomNumberGenerator.GetInt32(0, 35) / 10.0), 1);
        var token = _hsm.SignBiometricToken(user.Id, user.IdentityNumber, matchScore);
        var expiresAt = DateTime.UtcNow.AddMinutes(5);

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = user.Id,
            Action = "EKYC_BIOMETRIC_MATCH",
            Detail = $"Đối chiếu khuôn mặt CCCD {user.IdentityNumber} thành công (độ khớp {matchScore}%, liveness={livenessCheckCode ?? "PASS"})",
            IpAddress = ipAddress ?? "EKYC-GATEWAY"
        });
        await _db.SaveChangesAsync();

        return new BiometricVerifyResponse
        {
            Verified = true,
            MatchScore = matchScore,
            BiometricToken = token,
            Provider = "Hệ thống định danh điện tử (eKYC / CCCD gắn chip)",
            ExpiresAt = expiresAt
        };
    }
}

public class InterbankSwitchService
{
    private static readonly Dictionary<string, (string BankName, Dictionary<string, string> KnownAccounts)> Directory =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Vietcombank"] = ("Ngân hàng TMCP Ngoại thương Việt Nam (VCB)", new Dictionary<string, string>
            {
                ["001100998877"] = "NGUYEN VAN AN",
                ["002100445566"] = "LE MINH TUAN",
                ["0451000223344"] = "PHAM THU HA"
            }),
            ["BIDV"] = ("Ngân hàng TMCP Đầu tư và Phát triển Việt Nam", new Dictionary<string, string>
            {
                ["1201000889900"] = "TRAN QUOC BAO",
                ["2151000334455"] = "NGUYEN THI LAN"
            }),
            ["Techcombank"] = ("Ngân hàng TMCP Kỹ thương Việt Nam (TCB)", new Dictionary<string, string>
            {
                ["19033445566778"] = "HOANG DUC MANH",
                ["19022110099887"] = "VU NGOC ANH"
            }),
            ["MB"] = ("Ngân hàng TMCP Quân đội (MBBank)", new Dictionary<string, string>
            {
                ["090123456789"] = "DOAN HAI NAM"
            }),
            ["ACB"] = ("Ngân hàng TMCP Á Châu (ACB)", new Dictionary<string, string>
            {
                ["88997766"] = "BUI THANH THAO"
            })
        };

    public InterbankLookupDto LookupAccount(string bankCode, string accountNumber)
    {
        var cleanBank = (bankCode ?? string.Empty).Trim();
        var cleanAcc = (accountNumber ?? string.Empty).Trim();

        if (!Directory.TryGetValue(cleanBank, out var bankInfo))
            throw new ApiException($"Ngân hàng '{cleanBank}' chưa kết nối qua mạng chuyển mạch thẻ liên ngân hàng NAPAS.");

        if (cleanAcc.Length < 6 || cleanAcc.Length > 20)
            throw new ApiException("Số tài khoản liên ngân hàng không hợp lệ (6-20 ký tự).");

        var ownerName = bankInfo.KnownAccounts.TryGetValue(cleanAcc, out var found)
            ? found
            : $"KHACH HANG {cleanBank.ToUpperInvariant()} ({cleanAcc[^4..]})";

        return new InterbankLookupDto
        {
            BankCode = cleanBank,
            BankName = bankInfo.BankName,
            AccountNumber = cleanAcc,
            OwnerFullName = ownerName,
            SwitchNetwork = "NAPAS 24/7"
        };
    }

    public (string SwitchTraceId, decimal Fee, string ResolvedOwnerName) RouteTransfer(
        string bankCode,
        string accountNumber,
        string? suppliedOwnerName,
        decimal amount)
    {
        var lookup = LookupAccount(bankCode, accountNumber);
        var owner = string.IsNullOrWhiteSpace(suppliedOwnerName) ? lookup.OwnerFullName : suppliedOwnerName.Trim();
        var fee = amount >= 500_000m ? 0m : 1_100m;
        var traceId = SecurityHelper.GenerateCode("NPS");
        return (traceId, fee, owner);
    }
}
