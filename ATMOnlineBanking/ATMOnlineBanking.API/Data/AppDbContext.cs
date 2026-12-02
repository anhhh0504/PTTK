using System.Security.Cryptography;
using System.Text;
using ATMOnlineBanking.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ATMOnlineBanking.API.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<UserDevice> UserDevices => Set<UserDevice>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<AtmCard> AtmCards => Set<AtmCard>();
    public DbSet<AtmMachine> AtmMachines => Set<AtmMachine>();
    public DbSet<AtmCashDenomination> AtmCashDenominations => Set<AtmCashDenomination>();
    public DbSet<AtmSession> AtmSessions => Set<AtmSession>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<Transfer> Transfers => Set<Transfer>();
    public DbSet<BillPayment> BillPayments => Set<BillPayment>();
    public DbSet<Beneficiary> Beneficiaries => Set<Beneficiary>();
    public DbSet<SavingsDeposit> SavingsDeposits => Set<SavingsDeposit>();
    public DbSet<OtpCode> OtpCodes => Set<OtpCode>();
    public DbSet<AtmReconciliation> AtmReconciliations => Set<AtmReconciliation>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Username).IsUnique();
            entity.HasIndex(u => u.Email).IsUnique();
            entity.HasIndex(u => u.IdentityNumber).IsUnique();
            entity.Property(u => u.Username).HasMaxLength(50).IsRequired();
            entity.Property(u => u.FullName).HasMaxLength(120).IsRequired();
            entity.Property(u => u.Email).HasMaxLength(120).IsRequired();
            entity.Property(u => u.Phone).HasMaxLength(20).IsRequired();
            entity.Property(u => u.IdentityNumber).HasMaxLength(20).IsRequired();
            entity.Property(u => u.Role).HasMaxLength(20).IsRequired();
            entity.Property(u => u.Status).HasMaxLength(20).IsRequired();
        });

        modelBuilder.Entity<UserDevice>(entity =>
        {
            entity.HasIndex(d => new { d.UserId, d.DeviceId }).IsUnique();
            entity.Property(d => d.DeviceId).HasMaxLength(100).IsRequired();
            entity.Property(d => d.DeviceName).HasMaxLength(150).IsRequired();
            entity.HasOne(d => d.User)
                  .WithMany(u => u.Devices)
                  .HasForeignKey(d => d.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BankAccount>(entity =>
        {
            entity.HasIndex(a => a.AccountNumber).IsUnique();
            entity.Property(a => a.AccountNumber).HasMaxLength(20).IsRequired();
            entity.Property(a => a.AccountType).HasMaxLength(20).IsRequired();
            entity.Property(a => a.Balance).HasPrecision(18, 2);
            entity.Property(a => a.DailyTransferLimit).HasPrecision(18, 2);
            entity.Property(a => a.DailyWithdrawalLimit).HasPrecision(18, 2);
            entity.Property(a => a.Currency).HasMaxLength(10).IsRequired();
            entity.Property(a => a.Status).HasMaxLength(20).IsRequired();

            entity.HasOne(a => a.User)
                  .WithMany(u => u.BankAccounts)
                  .HasForeignKey(a => a.UserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AtmCard>(entity =>
        {
            entity.HasIndex(c => c.CardNumber).IsUnique();
            entity.Property(c => c.CardNumber).HasMaxLength(19).IsRequired();
            entity.Property(c => c.Status).HasMaxLength(20).IsRequired();

            entity.HasOne(c => c.Account)
                  .WithMany(a => a.AtmCards)
                  .HasForeignKey(c => c.AccountId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AtmMachine>(entity =>
        {
            entity.HasIndex(m => m.MachineCode).IsUnique();
            entity.Property(m => m.MachineCode).HasMaxLength(30).IsRequired();
            entity.Property(m => m.Location).HasMaxLength(200).IsRequired();
            entity.Property(m => m.CashAvailable).HasPrecision(18, 2);
            entity.Property(m => m.Status).HasMaxLength(20).IsRequired();
        });

        modelBuilder.Entity<AtmCashDenomination>(entity =>
        {
            entity.HasIndex(d => new { d.AtmMachineId, d.Denomination }).IsUnique();
            entity.HasOne(d => d.AtmMachine)
                  .WithMany(m => m.CashDenominations)
                  .HasForeignKey(d => d.AtmMachineId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AtmSession>(entity =>
        {
            entity.HasIndex(s => s.SessionCode).IsUnique();
            entity.Property(s => s.SessionCode).HasMaxLength(40).IsRequired();
            entity.Property(s => s.State).HasMaxLength(30).IsRequired();
            entity.Property(s => s.CloseReason).HasMaxLength(200);
            entity.HasOne(s => s.AtmMachine)
                  .WithMany(m => m.Sessions)
                  .HasForeignKey(s => s.AtmMachineId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(s => s.AtmCard)
                  .WithMany()
                  .HasForeignKey(s => s.AtmCardId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Transaction>(entity =>
        {
            entity.HasIndex(t => t.ReferenceCode).IsUnique();
            entity.HasIndex(t => new { t.AccountId, t.IdempotencyKey }).IsUnique();
            entity.HasIndex(t => new { t.AccountId, t.CreatedAt });
            entity.Property(t => t.ReferenceCode).HasMaxLength(40).IsRequired();
            entity.Property(t => t.IdempotencyKey).HasMaxLength(80);
            entity.Property(t => t.Amount).HasPrecision(18, 2);
            entity.Property(t => t.BalanceAfter).HasPrecision(18, 2);
            entity.Property(t => t.Type).HasMaxLength(30).IsRequired();
            entity.Property(t => t.Channel).HasMaxLength(20).IsRequired();
            entity.Property(t => t.AuthMethod).HasMaxLength(30);
            entity.Property(t => t.Description).HasMaxLength(300).IsRequired();
            entity.Property(t => t.Status).HasMaxLength(20).IsRequired();

            entity.HasOne(t => t.Account)
                  .WithMany(a => a.Transactions)
                  .HasForeignKey(t => t.AccountId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(t => t.AtmMachine)
                  .WithMany(m => m.Transactions)
                  .HasForeignKey(t => t.AtmMachineId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Transfer>(entity =>
        {
            entity.HasIndex(t => t.TransferCode).IsUnique();
            entity.HasIndex(t => t.IdempotencyKey);
            entity.Property(t => t.TransferCode).HasMaxLength(40).IsRequired();
            entity.Property(t => t.IdempotencyKey).HasMaxLength(80);
            entity.Property(t => t.TransferScope).HasMaxLength(20).IsRequired();
            entity.Property(t => t.Amount).HasPrecision(18, 2);
            entity.Property(t => t.Fee).HasPrecision(18, 2);
            entity.Property(t => t.AuthMethod).HasMaxLength(20).IsRequired();
            entity.Property(t => t.Note).HasMaxLength(300).IsRequired();
            entity.Property(t => t.Status).HasMaxLength(20).IsRequired();

            entity.HasOne(t => t.FromAccount)
                  .WithMany()
                  .HasForeignKey(t => t.FromAccountId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(t => t.ToAccount)
                  .WithMany()
                  .HasForeignKey(t => t.ToAccountId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BillPayment>(entity =>
        {
            entity.HasIndex(b => b.BillCode).IsUnique();
            entity.Property(b => b.BillCode).HasMaxLength(40).IsRequired();
            entity.Property(b => b.ProviderCode).HasMaxLength(30).IsRequired();
            entity.Property(b => b.ProviderName).HasMaxLength(120).IsRequired();
            entity.Property(b => b.CustomerRef).HasMaxLength(50).IsRequired();
            entity.Property(b => b.Amount).HasPrecision(18, 2);
            entity.HasOne(b => b.Account)
                  .WithMany()
                  .HasForeignKey(b => b.AccountId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Beneficiary>(entity =>
        {
            entity.HasIndex(b => new { b.UserId, b.BeneficiaryAccountNumber, b.BankName }).IsUnique();
            entity.Property(b => b.Nickname).HasMaxLength(100).IsRequired();
            entity.Property(b => b.BeneficiaryAccountNumber).HasMaxLength(30).IsRequired();
            entity.Property(b => b.BeneficiaryName).HasMaxLength(120).IsRequired();
            entity.Property(b => b.BankName).HasMaxLength(80).IsRequired();
            entity.HasOne(b => b.User)
                  .WithMany(u => u.Beneficiaries)
                  .HasForeignKey(b => b.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SavingsDeposit>(entity =>
        {
            entity.HasIndex(s => s.SavingsCode).IsUnique();
            entity.Property(s => s.SavingsCode).HasMaxLength(40).IsRequired();
            entity.Property(s => s.PrincipalAmount).HasPrecision(18, 2);
            entity.Property(s => s.InterestRate).HasPrecision(5, 2);
            entity.Property(s => s.SettledAmount).HasPrecision(18, 2);
            entity.Property(s => s.Status).HasMaxLength(20).IsRequired();

            entity.HasOne(s => s.User)
                  .WithMany(u => u.SavingsDeposits)
                  .HasForeignKey(s => s.UserId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.SourceAccount)
                  .WithMany()
                  .HasForeignKey(s => s.SourceAccountId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OtpCode>(entity =>
        {
            entity.Property(o => o.Code).HasMaxLength(10).IsRequired();
            entity.Property(o => o.Purpose).HasMaxLength(40).IsRequired();
            entity.HasOne(o => o.User)
                  .WithMany(u => u.OtpCodes)
                  .HasForeignKey(o => o.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AtmReconciliation>(entity =>
        {
            entity.HasIndex(r => r.ReconciliationCode).IsUnique();
            entity.Property(r => r.CoreTotalWithdrawn).HasPrecision(18, 2);
            entity.Property(r => r.CoreTotalDeposited).HasPrecision(18, 2);
            entity.Property(r => r.CoreTotalReversed).HasPrecision(18, 2);
            entity.Property(r => r.AtmReportedCash).HasPrecision(18, 2);
            entity.Property(r => r.ExpectedMachineCash).HasPrecision(18, 2);
            entity.Property(r => r.DiscrepancyAmount).HasPrecision(18, 2);
            entity.Property(r => r.Status).HasMaxLength(20).IsRequired();

            entity.HasOne(r => r.AtmMachine)
                  .WithMany(m => m.Reconciliations)
                  .HasForeignKey(r => r.AtmMachineId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(r => r.OperatorUser)
                  .WithMany()
                  .HasForeignKey(r => r.OperatorUserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.Property(l => l.Action).HasMaxLength(100).IsRequired();
            entity.Property(l => l.Detail).HasMaxLength(500).IsRequired();
            entity.Property(l => l.IntegrityHash).HasMaxLength(128);

            entity.HasOne(l => l.User)
                  .WithMany(u => u.AuditLogs)
                  .HasForeignKey(l => l.UserId)
                  .OnDelete(DeleteBehavior.SetNull);
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        EnforceAppendOnlyAndSignAuditLogs();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        EnforceAppendOnlyAndSignAuditLogs();
        return base.SaveChanges();
    }

    private void EnforceAppendOnlyAndSignAuditLogs()
    {
        var immutableViolations = ChangeTracker.Entries()
            .Where(e => (e.Entity is Transaction || e.Entity is AuditLog)
                     && (e.State == EntityState.Modified || e.State == EntityState.Deleted))
            .ToList();

        if (immutableViolations.Count > 0)
        {
            throw new InvalidOperationException("Bảng Transactions và AuditLogs là nhật ký chỉ ghi thêm (Append-Only), không được phép sửa hoặc xóa bản ghi.");
        }

        foreach (var entry in ChangeTracker.Entries<AuditLog>().Where(e => e.State == EntityState.Added))
        {
            if (string.IsNullOrWhiteSpace(entry.Entity.IntegrityHash))
            {
                var raw = $"{entry.Entity.UserId}|{entry.Entity.Action}|{entry.Entity.Detail}|{entry.Entity.IpAddress}|{entry.Entity.CreatedAt:O}";
                var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
                entry.Entity.IntegrityHash = Convert.ToHexString(bytes);
            }
        }
    }
}
