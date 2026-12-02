
using ATMOnlineBanking.API.Models;
using ATMOnlineBanking.API.Services;
using Microsoft.EntityFrameworkCore;

namespace ATMOnlineBanking.API.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        // Tạo database và toàn bộ bảng nếu chưa tồn tại (DB mới)
        await db.Database.EnsureCreatedAsync();

        if (db.Database.IsSqlite())
        {
            await EnsureSqliteExtensionsAsync(db);
        }

        // Khởi tạo dữ liệu ATM
        if (!await db.AtmMachines.AnyAsync())
        {
            var m1 = new AtmMachine
            {
                MachineCode = "ATM-HN-01",
                Location = "Chi nhánh Hoàn Kiếm - 15 Lý Thái Tổ, Hà Nội",
                CashAvailable = 250_000_000m,
                Status = "Online"
            };

            var m2 = new AtmMachine
            {
                MachineCode = "ATM-HN-02",
                Location = "ĐH Bách Khoa - Số 1 Đại Cồ Việt, Hà Nội",
                CashAvailable = 120_000_000m,
                Status = "Online"
            };

            var m3 = new AtmMachine
            {
                MachineCode = "ATM-HCM-01",
                Location = "Chi nhánh Quận 1 - 72 Lê Thánh Tôn, TP.HCM",
                CashAvailable = 300_000_000m,
                Status = "Online"
            };

            var m4 = new AtmMachine
            {
                MachineCode = "ATM-DN-01",
                Location = "Chi nhánh Hải Châu - 110 Bạch Đằng, Đà Nẵng",
                CashAvailable = 5_000_000m,
                Status = "Maintenance"
            };

            db.AtmMachines.AddRange(m1, m2, m3, m4);
            await db.SaveChangesAsync();

            db.AtmCashDenominations.AddRange(
                new AtmCashDenomination { AtmMachineId = m1.Id, Denomination = 500_000, Quantity = 300 },
                new AtmCashDenomination { AtmMachineId = m1.Id, Denomination = 200_000, Quantity = 300 },
                new AtmCashDenomination { AtmMachineId = m1.Id, Denomination = 100_000, Quantity = 300 },
                new AtmCashDenomination { AtmMachineId = m1.Id, Denomination = 50_000, Quantity = 200 },

                new AtmCashDenomination { AtmMachineId = m2.Id, Denomination = 500_000, Quantity = 140 },
                new AtmCashDenomination { AtmMachineId = m2.Id, Denomination = 200_000, Quantity = 150 },
                new AtmCashDenomination { AtmMachineId = m2.Id, Denomination = 100_000, Quantity = 150 },
                new AtmCashDenomination { AtmMachineId = m2.Id, Denomination = 50_000, Quantity = 100 },

                new AtmCashDenomination { AtmMachineId = m3.Id, Denomination = 500_000, Quantity = 400 },
                new AtmCashDenomination { AtmMachineId = m3.Id, Denomination = 200_000, Quantity = 300 },
                new AtmCashDenomination { AtmMachineId = m3.Id, Denomination = 100_000, Quantity = 300 },
                new AtmCashDenomination { AtmMachineId = m3.Id, Denomination = 50_000, Quantity = 200 },

                new AtmCashDenomination { AtmMachineId = m4.Id, Denomination = 500_000, Quantity = 5 },
                new AtmCashDenomination { AtmMachineId = m4.Id, Denomination = 200_000, Quantity = 5 },
                new AtmCashDenomination { AtmMachineId = m4.Id, Denomination = 100_000, Quantity = 10 },
                new AtmCashDenomination { AtmMachineId = m4.Id, Denomination = 50_000, Quantity = 10 }
            );

            await db.SaveChangesAsync();
        }

        // Nếu đã có người dùng thì không tạo lại dữ liệu mẫu
        if (await db.Users.AnyAsync()) return;

        var admin = new User
        {
            Username = "admin",
            PasswordHash = SecurityHelper.HashSecret("Admin@123"),
            FullName = "Quản trị viên Hệ thống",
            Email = "admin@atmbank.vn",
            Phone = "0901000001",
            IdentityNumber = "001090000001",
            Role = "Admin",
            Status = "Active"
        };

        var atmOperator = new User
        {
            Username = "operator",
            PasswordHash = SecurityHelper.HashSecret("Operator@123"),
            FullName = "Nhân viên Vận hành ATM",
            Email = "operator@atmbank.vn",
            Phone = "0901000002",
            IdentityNumber = "001091000002",
            Role = "Operator",
            Status = "Active"
        };

        var bankStaff = new User
        {
            Username = "staff",
            PasswordHash = SecurityHelper.HashSecret("Staff@123"),
            FullName = "Nhân viên Ngân hàng",
            Email = "staff@atmbank.vn",
            Phone = "0901000003",
            IdentityNumber = "001092000003",
            Role = "BankStaff",
            Status = "Active"
        };

        var user1 = new User
        {
            Username = "nguyenvana",
            PasswordHash = SecurityHelper.HashSecret("User@123"),
            FullName = "Nguyễn Văn An",
            Email = "nguyenvana@gmail.com",
            Phone = "0912345678",
            IdentityNumber = "001095012345",
            Role = "Customer",
            Status = "Active"
        };

        var user2 = new User
        {
            Username = "tranthib",
            PasswordHash = SecurityHelper.HashSecret("User@123"),
            FullName = "Trần Thị Bình",
            Email = "tranthib@gmail.com",
            Phone = "0987654321",
            IdentityNumber = "079196054321",
            Role = "Customer",
            Status = "Active"
        };

        db.Users.AddRange(admin, atmOperator, bankStaff, user1, user2);
        await db.SaveChangesAsync();

        db.UserDevices.AddRange(
            new UserDevice
            {
                UserId = user1.Id,
                DeviceId = "DEVICE-AN-WEB-TRUSTED",
                DeviceName = "Thiết bị tin cậy - Nguyễn Văn An",
                IsTrusted = true
            },
            new UserDevice
            {
                UserId = user2.Id,
                DeviceId = "DEVICE-BINH-WEB-TRUSTED",
                DeviceName = "Thiết bị tin cậy - Trần Thị Bình",
                IsTrusted = true
            }
        );

        var acc1 = new BankAccount
        {
            UserId = user1.Id,
            AccountNumber = "1000100001",
            AccountType = "Checking",
            Balance = 55_000_000m,
            DailyTransferLimit = 100_000_000m,
            DailyWithdrawalLimit = 20_000_000m,
            Status = "Active"
        };

        var acc1Savings = new BankAccount
        {
            UserId = user1.Id,
            AccountNumber = "1000100011",
            AccountType = "Savings",
            Balance = 120_000_000m,
            DailyTransferLimit = 50_000_000m,
            DailyWithdrawalLimit = 10_000_000m,
            Status = "Active"
        };

        var acc2 = new BankAccount
        {
            UserId = user2.Id,
            AccountNumber = "1000100002",
            AccountType = "Checking",
            Balance = 32_500_000m,
            DailyTransferLimit = 100_000_000m,
            DailyWithdrawalLimit = 20_000_000m,
            Status = "Active"
        };

        db.BankAccounts.AddRange(acc1, acc1Savings, acc2);
        await db.SaveChangesAsync();

        db.AtmCards.AddRange(
            new AtmCard
            {
                AccountId = acc1.Id,
                CardNumber = "9704000010000001",
                PinHash = SecurityHelper.HashSecret("123456"),
                Status = "Active",
                IssuedAt = DateTime.UtcNow.AddMonths(-6),
                ExpiresAt = DateTime.UtcNow.AddYears(4)
            },
            new AtmCard
            {
                AccountId = acc2.Id,
                CardNumber = "9704000010000002",
                PinHash = SecurityHelper.HashSecret("654321"),
                Status = "Active",
                IssuedAt = DateTime.UtcNow.AddMonths(-3),
                ExpiresAt = DateTime.UtcNow.AddYears(5)
            }
        );

        db.Beneficiaries.AddRange(
            new Beneficiary
            {
                UserId = user1.Id,
                Nickname = "Chị Bình (Tiền nhà)",
                BeneficiaryAccountNumber = "1000100002",
                BeneficiaryName = "Trần Thị Bình",
                BankName = "NovaBank"
            },
            new Beneficiary
            {
                UserId = user1.Id,
                Nickname = "TK Vietcombank - An",
                BeneficiaryAccountNumber = "001100998877",
                BeneficiaryName = "NGUYEN VAN AN",
                BankName = "Vietcombank"
            },
            new Beneficiary
            {
                UserId = user2.Id,
                Nickname = "Anh An (Đồng nghiệp)",
                BeneficiaryAccountNumber = "1000100001",
                BeneficiaryName = "Nguyễn Văn An",
                BankName = "NovaBank"
            }
        );

        db.SavingsDeposits.Add(new SavingsDeposit
        {
            UserId = user1.Id,
            SourceAccountId = acc1.Id,
            SavingsCode = "SAV202611010001",
            PrincipalAmount = 20_000_000m,
            InterestRate = 5.80m,
            TermMonths = 6,
            OpenedAt = DateTime.UtcNow.AddDays(-30),
            MaturityDate = DateTime.UtcNow.AddMonths(5),
            Status = "Active"
        });

        var atm1 = await db.AtmMachines.FirstAsync(
            m => m.MachineCode == "ATM-HN-01"
        );

        db.Transactions.AddRange(
            new Transaction
            {
                ReferenceCode = "TXN202612010001",
                IdempotencyKey = "SEED-001",
                AccountId = acc1.Id,
                Type = "Deposit",
                Amount = 60_000_000m,
                BalanceAfter = 60_000_000m,
                Channel = "Online",
                AuthMethod = "System",
                Description = "Nạp tiền khởi tạo tài khoản",
                Status = "Success",
                CreatedAt = DateTime.UtcNow.AddDays(-2)
            },
            new Transaction
            {
                ReferenceCode = "TXN202612010002",
                IdempotencyKey = "SEED-002",
                AccountId = acc1.Id,
                AtmMachineId = atm1.Id,
                Type = "AtmWithdraw",
                Amount = 2_000_000m,
                BalanceAfter = 58_000_000m,
                Channel = "ATM",
                AuthMethod = "PIN",
                Description = "Rút tiền tại ATM-HN-01",
                Status = "Success",
                CreatedAt = DateTime.UtcNow.AddDays(-1)
            },
            new Transaction
            {
                ReferenceCode = "TXN202612010003",
                IdempotencyKey = "SEED-003",
                AccountId = acc1.Id,
                RelatedAccountNumber = acc2.AccountNumber,
                Type = "TransferOut",
                Amount = 3_000_000m,
                BalanceAfter = 55_000_000m,
                Channel = "Mobile",
                AuthMethod = "OTP",
                Description = "Chuyển khoản đến 1000100002 - Thanh toán hóa đơn",
                Status = "Success",
                CreatedAt = DateTime.UtcNow.AddHours(-12)
            },
            new Transaction
            {
                ReferenceCode = "TXN202612010004",
                IdempotencyKey = "SEED-004",
                AccountId = acc2.Id,
                RelatedAccountNumber = acc1.AccountNumber,
                Type = "TransferIn",
                Amount = 3_000_000m,
                BalanceAfter = 32_500_000m,
                Channel = "Mobile",
                AuthMethod = "OTP",
                Description = "Nhận chuyển khoản từ 1000100001 - Thanh toán hóa đơn",
                Status = "Success",
                CreatedAt = DateTime.UtcNow.AddHours(-12)
            }
        );

        db.Transfers.Add(new Transfer
        {
            TransferCode = "TRF202612010001",
            IdempotencyKey = "SEED-TRF-001",
            FromAccountId = acc1.Id,
            ToAccountId = acc2.Id,
            TransferScope = "Internal",
            Amount = 3_000_000m,
            Fee = 0m,
            AuthMethod = "OTP",
            DeviceId = "DEVICE-AN-WEB-TRUSTED",
            Note = "Thanh toán hóa đơn",
            Status = "Completed",
            CreatedAt = DateTime.UtcNow.AddHours(-12)
        });

        db.AuditLogs.Add(new AuditLog
        {
            UserId = admin.Id,
            Action = "SYSTEM_SEED",
            Detail = "Khởi tạo dữ liệu mẫu đầy đủ theo Đồ án 9 (14 bảng, QĐ 2345, ATM Mệnh giá)",
            IpAddress = "127.0.0.1"
        });

        await db.SaveChangesAsync();
    }

    private static async Task EnsureSqliteExtensionsAsync(AppDbContext db)
    {
        var conn = db.Database.GetDbConnection();

        if (conn.State != System.Data.ConnectionState.Open)
            await conn.OpenAsync();

        // 1. Tạo các bảng còn thiếu trước (theo đúng schema AppDbContext)
        if (!await TableExistsAsync(db, "UserDevices"))
        {
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE ""UserDevices"" (
                    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_UserDevices"" PRIMARY KEY AUTOINCREMENT,
                    ""UserId"" INTEGER NOT NULL,
                    ""DeviceId"" TEXT NOT NULL,
                    ""DeviceName"" TEXT NOT NULL,
                    ""IsTrusted"" INTEGER NOT NULL,
                    ""FirstSeenAt"" TEXT NOT NULL,
                    ""LastSeenAt"" TEXT NOT NULL,
                    CONSTRAINT ""FK_UserDevices_Users_UserId"" FOREIGN KEY (""UserId"") REFERENCES ""Users"" (""Id"") ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX IF NOT EXISTS ""IX_UserDevices_UserId_DeviceId"" ON ""UserDevices"" (""UserId"", ""DeviceId"");
            ");
        }

        if (!await TableExistsAsync(db, "AtmCashDenominations"))
        {
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE ""AtmCashDenominations"" (
                    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_AtmCashDenominations"" PRIMARY KEY AUTOINCREMENT,
                    ""AtmMachineId"" INTEGER NOT NULL,
                    ""Denomination"" INTEGER NOT NULL,
                    ""Quantity"" INTEGER NOT NULL,
                    ""UpdatedAt"" TEXT NOT NULL,
                    CONSTRAINT ""FK_AtmCashDenominations_AtmMachines_AtmMachineId"" FOREIGN KEY (""AtmMachineId"") REFERENCES ""AtmMachines"" (""Id"") ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX IF NOT EXISTS ""IX_AtmCashDenominations_AtmMachineId_Denomination"" ON ""AtmCashDenominations"" (""AtmMachineId"", ""Denomination"");
            ");
        }

        if (!await TableExistsAsync(db, "AtmSessions"))
        {
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE ""AtmSessions"" (
                    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_AtmSessions"" PRIMARY KEY AUTOINCREMENT,
                    ""SessionCode"" TEXT NOT NULL,
                    ""AtmMachineId"" INTEGER NOT NULL,
                    ""AtmCardId"" INTEGER NULL,
                    ""State"" TEXT NOT NULL,
                    ""StartedAt"" TEXT NOT NULL,
                    ""LastActivityAt"" TEXT NOT NULL,
                    ""ExpiresAt"" TEXT NOT NULL,
                    ""EndedAt"" TEXT NULL,
                    ""CloseReason"" TEXT NULL,
                    CONSTRAINT ""FK_AtmSessions_AtmMachines_AtmMachineId"" FOREIGN KEY (""AtmMachineId"") REFERENCES ""AtmMachines"" (""Id"") ON DELETE CASCADE,
                    CONSTRAINT ""FK_AtmSessions_AtmCards_AtmCardId"" FOREIGN KEY (""AtmCardId"") REFERENCES ""AtmCards"" (""Id"") ON DELETE SET NULL
                );
                CREATE UNIQUE INDEX IF NOT EXISTS ""IX_AtmSessions_SessionCode"" ON ""AtmSessions"" (""SessionCode"");
                CREATE INDEX IF NOT EXISTS ""IX_AtmSessions_AtmMachineId"" ON ""AtmSessions"" (""AtmMachineId"");
                CREATE INDEX IF NOT EXISTS ""IX_AtmSessions_AtmCardId"" ON ""AtmSessions"" (""AtmCardId"");
            ");
        }

        if (!await TableExistsAsync(db, "BillPayments"))
        {
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE ""BillPayments"" (
                    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_BillPayments"" PRIMARY KEY AUTOINCREMENT,
                    ""BillCode"" TEXT NOT NULL,
                    ""AccountId"" INTEGER NOT NULL,
                    ""ProviderCode"" TEXT NOT NULL,
                    ""ProviderName"" TEXT NOT NULL,
                    ""CustomerRef"" TEXT NOT NULL,
                    ""Amount"" TEXT NOT NULL,
                    ""AuthMethod"" TEXT NOT NULL,
                    ""ReferenceCode"" TEXT NOT NULL,
                    ""Status"" TEXT NOT NULL,
                    ""PaidAt"" TEXT NOT NULL,
                    CONSTRAINT ""FK_BillPayments_BankAccounts_AccountId"" FOREIGN KEY (""AccountId"") REFERENCES ""BankAccounts"" (""Id"") ON DELETE RESTRICT
                );
                CREATE UNIQUE INDEX IF NOT EXISTS ""IX_BillPayments_BillCode"" ON ""BillPayments"" (""BillCode"");
                CREATE INDEX IF NOT EXISTS ""IX_BillPayments_AccountId"" ON ""BillPayments"" (""AccountId"");
            ");
        }

        if (!await TableExistsAsync(db, "Beneficiaries"))
        {
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE ""Beneficiaries"" (
                    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_Beneficiaries"" PRIMARY KEY AUTOINCREMENT,
                    ""UserId"" INTEGER NOT NULL,
                    ""Nickname"" TEXT NOT NULL,
                    ""BeneficiaryAccountNumber"" TEXT NOT NULL,
                    ""BeneficiaryName"" TEXT NOT NULL,
                    ""BankName"" TEXT NOT NULL,
                    ""CreatedAt"" TEXT NOT NULL,
                    CONSTRAINT ""FK_Beneficiaries_Users_UserId"" FOREIGN KEY (""UserId"") REFERENCES ""Users"" (""Id"") ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Beneficiaries_UserId_BeneficiaryAccountNumber_BankName"" ON ""Beneficiaries"" (""UserId"", ""BeneficiaryAccountNumber"", ""BankName"");
            ");
        }

        if (!await TableExistsAsync(db, "SavingsDeposits"))
        {
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE ""SavingsDeposits"" (
                    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_SavingsDeposits"" PRIMARY KEY AUTOINCREMENT,
                    ""UserId"" INTEGER NOT NULL,
                    ""SourceAccountId"" INTEGER NOT NULL,
                    ""SavingsCode"" TEXT NOT NULL,
                    ""PrincipalAmount"" TEXT NOT NULL,
                    ""InterestRate"" TEXT NOT NULL,
                    ""TermMonths"" INTEGER NOT NULL,
                    ""OpenedAt"" TEXT NOT NULL,
                    ""MaturityDate"" TEXT NOT NULL,
                    ""SettledAmount"" TEXT NULL,
                    ""SettledAt"" TEXT NULL,
                    ""Status"" TEXT NOT NULL,
                    CONSTRAINT ""FK_SavingsDeposits_Users_UserId"" FOREIGN KEY (""UserId"") REFERENCES ""Users"" (""Id"") ON DELETE RESTRICT,
                    CONSTRAINT ""FK_SavingsDeposits_BankAccounts_SourceAccountId"" FOREIGN KEY (""SourceAccountId"") REFERENCES ""BankAccounts"" (""Id"") ON DELETE RESTRICT
                );
                CREATE UNIQUE INDEX IF NOT EXISTS ""IX_SavingsDeposits_SavingsCode"" ON ""SavingsDeposits"" (""SavingsCode"");
                CREATE INDEX IF NOT EXISTS ""IX_SavingsDeposits_UserId"" ON ""SavingsDeposits"" (""UserId"");
                CREATE INDEX IF NOT EXISTS ""IX_SavingsDeposits_SourceAccountId"" ON ""SavingsDeposits"" (""SourceAccountId"");
            ");
        }

        if (!await TableExistsAsync(db, "OtpCodes"))
        {
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE ""OtpCodes"" (
                    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_OtpCodes"" PRIMARY KEY AUTOINCREMENT,
                    ""UserId"" INTEGER NOT NULL,
                    ""Code"" TEXT NOT NULL,
                    ""Purpose"" TEXT NOT NULL,
                    ""ExpiresAt"" TEXT NOT NULL,
                    ""FailedAttempts"" INTEGER NOT NULL,
                    ""IsUsed"" INTEGER NOT NULL,
                    ""CreatedAt"" TEXT NOT NULL,
                    CONSTRAINT ""FK_OtpCodes_Users_UserId"" FOREIGN KEY (""UserId"") REFERENCES ""Users"" (""Id"") ON DELETE CASCADE
                );
                CREATE INDEX IF NOT EXISTS ""IX_OtpCodes_UserId"" ON ""OtpCodes"" (""UserId"");
            ");
        }

        if (!await TableExistsAsync(db, "AtmReconciliations"))
        {
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE ""AtmReconciliations"" (
                    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_AtmReconciliations"" PRIMARY KEY AUTOINCREMENT,
                    ""ReconciliationCode"" TEXT NOT NULL,
                    ""AtmMachineId"" INTEGER NOT NULL,
                    ""ReconciliationDate"" TEXT NOT NULL,
                    ""CoreTotalWithdrawn"" TEXT NOT NULL,
                    ""CoreTotalDeposited"" TEXT NOT NULL,
                    ""CoreTotalReversed"" TEXT NOT NULL,
                    ""AtmReportedCash"" TEXT NOT NULL,
                    ""ExpectedMachineCash"" TEXT NOT NULL,
                    ""DiscrepancyAmount"" TEXT NOT NULL,
                    ""Status"" TEXT NOT NULL,
                    ""OperatorUserId"" INTEGER NOT NULL,
                    ""Note"" TEXT NULL,
                    ""CreatedAt"" TEXT NOT NULL,
                    CONSTRAINT ""FK_AtmReconciliations_AtmMachines_AtmMachineId"" FOREIGN KEY (""AtmMachineId"") REFERENCES ""AtmMachines"" (""Id"") ON DELETE RESTRICT,
                    CONSTRAINT ""FK_AtmReconciliations_Users_OperatorUserId"" FOREIGN KEY (""OperatorUserId"") REFERENCES ""Users"" (""Id"") ON DELETE RESTRICT
                );
                CREATE UNIQUE INDEX IF NOT EXISTS ""IX_AtmReconciliations_ReconciliationCode"" ON ""AtmReconciliations"" (""ReconciliationCode"");
                CREATE INDEX IF NOT EXISTS ""IX_AtmReconciliations_AtmMachineId"" ON ""AtmReconciliations"" (""AtmMachineId"");
                CREATE INDEX IF NOT EXISTS ""IX_AtmReconciliations_OperatorUserId"" ON ""AtmReconciliations"" (""OperatorUserId"");
            ");
        }

        // 2. Bổ sung các cột còn thiếu trên các bảng hiện có trước khi truy vấn EF Core
        if (await TableExistsAsync(db, "Users") &&
            !await ColumnExistsAsync(db, "Users", "BiometricEnrolled"))
        {
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE \"Users\" ADD COLUMN \"BiometricEnrolled\" INTEGER NOT NULL DEFAULT 1;"
            );
        }

        if (await TableExistsAsync(db, "OtpCodes") &&
            !await ColumnExistsAsync(db, "OtpCodes", "FailedAttempts"))
        {
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE \"OtpCodes\" ADD COLUMN \"FailedAttempts\" INTEGER NOT NULL DEFAULT 0;"
            );
        }

        if (await TableExistsAsync(db, "AuditLogs") &&
            !await ColumnExistsAsync(db, "AuditLogs", "IntegrityHash"))
        {
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE \"AuditLogs\" ADD COLUMN \"IntegrityHash\" TEXT NULL;"
            );
        }

        if (await TableExistsAsync(db, "Transactions"))
        {
            if (!await ColumnExistsAsync(db, "Transactions", "IdempotencyKey"))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE \"Transactions\" ADD COLUMN \"IdempotencyKey\" TEXT NULL;"
                );
            }

            if (!await ColumnExistsAsync(db, "Transactions", "AuthMethod"))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE \"Transactions\" ADD COLUMN \"AuthMethod\" TEXT NULL;"
                );
            }

            await db.Database.ExecuteSqlRawAsync(
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Transactions_AccountId_IdempotencyKey\" ON \"Transactions\" (\"AccountId\", \"IdempotencyKey\");"
            );
        }

        if (await TableExistsAsync(db, "Transfers"))
        {
            await EnsureTransfersSchemaAsync(db);
        }

        // 3. Trigger bảo vệ Append-Only cho Transactions và AuditLogs
        if (await TableExistsAsync(db, "Transactions"))
        {
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TRIGGER IF NOT EXISTS trg_Transactions_NoUpdate
                BEFORE UPDATE ON Transactions
                BEGIN
                    SELECT RAISE(ABORT, 'Bảng Transactions là nhật ký chỉ ghi thêm (Append-Only), không được sửa.');
                END;
            ");

            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TRIGGER IF NOT EXISTS trg_Transactions_NoDelete
                BEFORE DELETE ON Transactions
                BEGIN
                    SELECT RAISE(ABORT, 'Bảng Transactions là nhật ký chỉ ghi thêm (Append-Only), không được xóa.');
                END;
            ");
        }

        if (await TableExistsAsync(db, "AuditLogs"))
        {
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TRIGGER IF NOT EXISTS trg_AuditLogs_NoUpdate
                BEFORE UPDATE ON AuditLogs
                BEGIN
                    SELECT RAISE(ABORT, 'Bảng AuditLogs là nhật ký chỉ ghi thêm (Append-Only), không được sửa.');
                END;
            ");

            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TRIGGER IF NOT EXISTS trg_AuditLogs_NoDelete
                BEFORE DELETE ON AuditLogs
                BEGIN
                    SELECT RAISE(ABORT, 'Bảng AuditLogs là nhật ký chỉ ghi thêm (Append-Only), không được xóa.');
                END;
            ");
        }

        // 4. Bổ sung dữ liệu còn thiếu cho DB nâng cấp từ phiên bản cũ
        if (await TableExistsAsync(db, "AtmMachines") &&
            await TableExistsAsync(db, "AtmCashDenominations"))
        {
            var machines = await db.AtmMachines
                .Include(m => m.CashDenominations)
                .ToListAsync();

            var addedDenominations = false;
            foreach (var machine in machines.Where(m => m.CashDenominations.Count == 0 && m.CashAvailable >= 50_000m))
            {
                var remaining = (long)machine.CashAvailable;
                var targets = new (int Denom, double Share)[]
                {
                    (500_000, 0.50),
                    (200_000, 0.25),
                    (100_000, 0.15),
                    (50_000, 0.10)
                };

                var counts = new Dictionary<int, int>();
                foreach (var (denom, share) in targets)
                {
                    var qty = denom == 50_000
                        ? (int)(remaining / denom)
                        : (int)((long)(machine.CashAvailable * (decimal)share) / denom);
                    qty = (int)Math.Min(qty, remaining / denom);
                    counts[denom] = qty;
                    remaining -= (long)qty * denom;
                }

                // Phân bổ phần dư (nếu có) theo thứ tự mệnh giá lớn -> nhỏ
                foreach (var (denom, _) in targets)
                {
                    var extra = (int)(remaining / denom);
                    if (extra <= 0) continue;
                    counts[denom] += extra;
                    remaining -= (long)extra * denom;
                }

                foreach (var (denom, qty) in counts)
                {
                    db.AtmCashDenominations.Add(new AtmCashDenomination
                    {
                        AtmMachineId = machine.Id,
                        Denomination = denom,
                        Quantity = qty
                    });
                }
                addedDenominations = true;
            }

            if (addedDenominations)
                await db.SaveChangesAsync();
        }

        if (await TableExistsAsync(db, "Users") &&
            await db.Users.AnyAsync())
        {
            var addedUsers = false;

            if (!await db.Users.AnyAsync(u => u.Username == "operator"))
            {
                db.Users.Add(new User
                {
                    Username = "operator",
                    PasswordHash = SecurityHelper.HashSecret("Operator@123"),
                    FullName = "Nhân viên Vận hành ATM",
                    Email = "operator@atmbank.vn",
                    Phone = "0901000002",
                    IdentityNumber = "001091000002",
                    Role = "Operator",
                    Status = "Active"
                });
                addedUsers = true;
            }

            if (!await db.Users.AnyAsync(u => u.Username == "staff"))
            {
                db.Users.Add(new User
                {
                    Username = "staff",
                    PasswordHash = SecurityHelper.HashSecret("Staff@123"),
                    FullName = "Nhân viên Ngân hàng",
                    Email = "staff@atmbank.vn",
                    Phone = "0901000003",
                    IdentityNumber = "001092000003",
                    Role = "BankStaff",
                    Status = "Active"
                });
                addedUsers = true;
            }

            if (addedUsers)
                await db.SaveChangesAsync();

            if (!await db.UserDevices.AnyAsync())
            {
                var an = await db.Users.FirstOrDefaultAsync(u => u.Username == "nguyenvana");
                if (an is not null)
                {
                    db.UserDevices.Add(new UserDevice
                    {
                        UserId = an.Id,
                        DeviceId = "DEVICE-AN-WEB-TRUSTED",
                        DeviceName = "Thiết bị tin cậy - Nguyễn Văn An",
                        IsTrusted = true
                    });
                }

                var binh = await db.Users.FirstOrDefaultAsync(u => u.Username == "tranthib");
                if (binh is not null)
                {
                    db.UserDevices.Add(new UserDevice
                    {
                        UserId = binh.Id,
                        DeviceId = "DEVICE-BINH-WEB-TRUSTED",
                        DeviceName = "Thiết bị tin cậy - Trần Thị Bình",
                        IsTrusted = true
                    });
                }

                if (an is not null || binh is not null)
                    await db.SaveChangesAsync();
            }
        }
    }

    private static async Task EnsureTransfersSchemaAsync(AppDbContext db)
    {
        var needsRebuild = await IsColumnNotNullAsync(db, "Transfers", "ToAccountId")
            || !await ColumnExistsAsync(db, "Transfers", "IdempotencyKey")
            || !await ColumnExistsAsync(db, "Transfers", "ExternalBankCode")
            || !await ColumnExistsAsync(db, "Transfers", "ExternalAccountNumber")
            || !await ColumnExistsAsync(db, "Transfers", "ExternalOwnerName")
            || !await ColumnExistsAsync(db, "Transfers", "TransferScope")
            || !await ColumnExistsAsync(db, "Transfers", "AuthMethod")
            || !await ColumnExistsAsync(db, "Transfers", "DeviceId");

        if (!needsRebuild)
        {
            await db.Database.ExecuteSqlRawAsync(
                "CREATE INDEX IF NOT EXISTS \"IX_Transfers_IdempotencyKey\" ON \"Transfers\" (\"IdempotencyKey\");"
            );
            return;
        }

        var selIdem = await ColumnExistsAsync(db, "Transfers", "IdempotencyKey") ? "\"IdempotencyKey\"" : "NULL";
        var selExtBank = await ColumnExistsAsync(db, "Transfers", "ExternalBankCode") ? "\"ExternalBankCode\"" : "NULL";
        var selExtAcc = await ColumnExistsAsync(db, "Transfers", "ExternalAccountNumber") ? "\"ExternalAccountNumber\"" : "NULL";
        var selExtOwner = await ColumnExistsAsync(db, "Transfers", "ExternalOwnerName") ? "\"ExternalOwnerName\"" : "NULL";
        var selScope = await ColumnExistsAsync(db, "Transfers", "TransferScope") ? "COALESCE(\"TransferScope\", 'Internal')" : "'Internal'";
        var selAuth = await ColumnExistsAsync(db, "Transfers", "AuthMethod") ? "COALESCE(\"AuthMethod\", 'OTP')" : "'OTP'";
        var selDevice = await ColumnExistsAsync(db, "Transfers", "DeviceId") ? "\"DeviceId\"" : "NULL";

        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();

            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE ""Transfers_new"" (
                    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_Transfers"" PRIMARY KEY AUTOINCREMENT,
                    ""TransferCode"" TEXT NOT NULL,
                    ""IdempotencyKey"" TEXT NULL,
                    ""FromAccountId"" INTEGER NOT NULL,
                    ""ToAccountId"" INTEGER NULL,
                    ""ExternalBankCode"" TEXT NULL,
                    ""ExternalAccountNumber"" TEXT NULL,
                    ""ExternalOwnerName"" TEXT NULL,
                    ""TransferScope"" TEXT NOT NULL,
                    ""Amount"" TEXT NOT NULL,
                    ""Fee"" TEXT NOT NULL,
                    ""AuthMethod"" TEXT NOT NULL,
                    ""DeviceId"" TEXT NULL,
                    ""Note"" TEXT NOT NULL,
                    ""Status"" TEXT NOT NULL,
                    ""CreatedAt"" TEXT NOT NULL,
                    CONSTRAINT ""FK_Transfers_BankAccounts_FromAccountId"" FOREIGN KEY (""FromAccountId"") REFERENCES ""BankAccounts"" (""Id"") ON DELETE RESTRICT,
                    CONSTRAINT ""FK_Transfers_BankAccounts_ToAccountId"" FOREIGN KEY (""ToAccountId"") REFERENCES ""BankAccounts"" (""Id"") ON DELETE RESTRICT
                );
            ");

            var copySql = string.Format(@"
                INSERT INTO ""Transfers_new"" (
                    ""Id"", ""TransferCode"", ""IdempotencyKey"", ""FromAccountId"", ""ToAccountId"",
                    ""ExternalBankCode"", ""ExternalAccountNumber"", ""ExternalOwnerName"",
                    ""TransferScope"", ""Amount"", ""Fee"", ""AuthMethod"", ""DeviceId"",
                    ""Note"", ""Status"", ""CreatedAt""
                )
                SELECT
                    ""Id"", ""TransferCode"", {0}, ""FromAccountId"", ""ToAccountId"",
                    {1}, {2}, {3},
                    {4}, ""Amount"", ""Fee"", {5}, {6},
                    ""Note"", ""Status"", ""CreatedAt""
                FROM ""Transfers"";",
                selIdem, selExtBank, selExtAcc, selExtOwner, selScope, selAuth, selDevice);
            await db.Database.ExecuteSqlRawAsync(copySql);

            await db.Database.ExecuteSqlRawAsync("DROP TABLE \"Transfers\";");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Transfers_new\" RENAME TO \"Transfers\";");
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE UNIQUE INDEX ""IX_Transfers_TransferCode"" ON ""Transfers"" (""TransferCode"");
                CREATE INDEX ""IX_Transfers_IdempotencyKey"" ON ""Transfers"" (""IdempotencyKey"");
                CREATE INDEX ""IX_Transfers_FromAccountId"" ON ""Transfers"" (""FromAccountId"");
                CREATE INDEX ""IX_Transfers_ToAccountId"" ON ""Transfers"" (""ToAccountId"");
            ");

            await tx.CommitAsync();
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON;");
        }
    }

    private static async Task<bool> TableExistsAsync(
        AppDbContext db,
        string table)
    {
        await using var cmd = db.Database.GetDbConnection().CreateCommand();

        cmd.CommandText = @"
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'table' AND name = $table;
        ";

        var parameter = cmd.CreateParameter();
        parameter.ParameterName = "$table";
        parameter.Value = table;
        cmd.Parameters.Add(parameter);

        var result = await cmd.ExecuteScalarAsync();

        return Convert.ToInt32(result) > 0;
    }

    private static async Task<bool> ColumnExistsAsync(
        AppDbContext db,
        string table,
        string column)
    {
        // Chỉ truyền tên bảng cố định trong code nội bộ
        await using var cmd = db.Database.GetDbConnection().CreateCommand();

        cmd.CommandText = $"PRAGMA table_info(\"{table}\");";

        await using var reader = await cmd.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            if (string.Equals(
                reader["name"]?.ToString(),
                column,
                StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<bool> IsColumnNotNullAsync(
        AppDbContext db,
        string table,
        string column)
    {
        await using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = $"PRAGMA table_info(\"{table}\");";

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            if (string.Equals(reader["name"]?.ToString(), column, StringComparison.OrdinalIgnoreCase))
            {
                return Convert.ToInt32(reader["notnull"]) != 0;
            }
        }

        return false;
    }
}
