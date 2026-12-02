-- ============================================================================
-- ATMOnlineBanking Database Script (SQL Server / T-SQL)
-- Đồ án 9: Hệ thống ATM và Ngân hàng Trực tuyến
-- Bao gồm: 14 Bảng (IdempotencyKey, QĐ 2345 Devices, OTP, Hóa đơn, Đối soát ATM),
--          Append-only Triggers, Views, Stored Procedures & Dữ liệu mẫu
-- ============================================================================

IF DB_ID(N'ATMOnlineBanking') IS NULL
BEGIN
    CREATE DATABASE ATMOnlineBanking;
END
GO

USE ATMOnlineBanking;
GO

-- Xóa các đối tượng cũ nếu chạy lại script
IF OBJECT_ID(N'dbo.sp_ReconcileAtm', N'P') IS NOT NULL DROP PROCEDURE dbo.sp_ReconcileAtm;
IF OBJECT_ID(N'dbo.sp_GetAccountStatement', N'P') IS NOT NULL DROP PROCEDURE dbo.sp_GetAccountStatement;
IF OBJECT_ID(N'dbo.sp_ReplenishAtm', N'P') IS NOT NULL DROP PROCEDURE dbo.sp_ReplenishAtm;
IF OBJECT_ID(N'dbo.sp_AtmWithdraw', N'P') IS NOT NULL DROP PROCEDURE dbo.sp_AtmWithdraw;
IF OBJECT_ID(N'dbo.sp_TransferMoney', N'P') IS NOT NULL DROP PROCEDURE dbo.sp_TransferMoney;

IF OBJECT_ID(N'dbo.vw_TransactionHistoryDetail', N'V') IS NOT NULL DROP VIEW dbo.vw_TransactionHistoryDetail;
IF OBJECT_ID(N'dbo.vw_AtmMachineInventory', N'V') IS NOT NULL DROP VIEW dbo.vw_AtmMachineInventory;
IF OBJECT_ID(N'dbo.vw_CustomerAccountsOverview', N'V') IS NOT NULL DROP VIEW dbo.vw_CustomerAccountsOverview;

IF OBJECT_ID(N'dbo.AuditLogs', N'U') IS NOT NULL DROP TABLE dbo.AuditLogs;
IF OBJECT_ID(N'dbo.AtmReconciliations', N'U') IS NOT NULL DROP TABLE dbo.AtmReconciliations;
IF OBJECT_ID(N'dbo.AtmSessions', N'U') IS NOT NULL DROP TABLE dbo.AtmSessions;
IF OBJECT_ID(N'dbo.BillPayments', N'U') IS NOT NULL DROP TABLE dbo.BillPayments;
IF OBJECT_ID(N'dbo.OtpCodes', N'U') IS NOT NULL DROP TABLE dbo.OtpCodes;
IF OBJECT_ID(N'dbo.UserDevices', N'U') IS NOT NULL DROP TABLE dbo.UserDevices;
IF OBJECT_ID(N'dbo.SavingsDeposits', N'U') IS NOT NULL DROP TABLE dbo.SavingsDeposits;
IF OBJECT_ID(N'dbo.Beneficiaries', N'U') IS NOT NULL DROP TABLE dbo.Beneficiaries;
IF OBJECT_ID(N'dbo.Transfers', N'U') IS NOT NULL DROP TABLE dbo.Transfers;
IF OBJECT_ID(N'dbo.Transactions', N'U') IS NOT NULL DROP TABLE dbo.Transactions;
IF OBJECT_ID(N'dbo.AtmCashDenominations', N'U') IS NOT NULL DROP TABLE dbo.AtmCashDenominations;
IF OBJECT_ID(N'dbo.AtmCards', N'U') IS NOT NULL DROP TABLE dbo.AtmCards;
IF OBJECT_ID(N'dbo.AtmMachines', N'U') IS NOT NULL DROP TABLE dbo.AtmMachines;
IF OBJECT_ID(N'dbo.BankAccounts', N'U') IS NOT NULL DROP TABLE dbo.BankAccounts;
IF OBJECT_ID(N'dbo.Users', N'U') IS NOT NULL DROP TABLE dbo.Users;
GO

-- ============================================================================
-- PHẦN 1: TẠO CẤU TRÚC 14 BẢNG
-- ============================================================================

-- 1. Người dùng (Khách hàng, Nhân viên vận hành ATM / Nhân viên ngân hàng)
CREATE TABLE dbo.Users (
    Id             INT IDENTITY(1,1) PRIMARY KEY,
    Username       VARCHAR(50)   NOT NULL UNIQUE,
    PasswordHash   VARCHAR(256)  NOT NULL,
    FullName       NVARCHAR(120) NOT NULL,
    Email          VARCHAR(120)  NOT NULL UNIQUE,
    Phone          VARCHAR(20)   NOT NULL,
    IdentityNumber VARCHAR(20)   NOT NULL UNIQUE,
    Role           VARCHAR(20)   NOT NULL DEFAULT 'Customer' CHECK (Role IN ('Customer', 'Operator', 'BankStaff', 'Admin')),
    Status         VARCHAR(20)   NOT NULL DEFAULT 'Active' CHECK (Status IN ('Active', 'Locked')),
    BiometricEnrolled BIT        NOT NULL DEFAULT 1,
    CreatedAt      DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

-- 2. Thiết bị đăng nhập (Phục vụ quy tắc thiết bị mới theo QĐ 2345/QĐ-NHNN)
CREATE TABLE dbo.UserDevices (
    Id           INT IDENTITY(1,1) PRIMARY KEY,
    UserId       INT           NOT NULL,
    DeviceId     VARCHAR(100)  NOT NULL,
    DeviceName   NVARCHAR(150) NOT NULL,
    IsTrusted    BIT           NOT NULL DEFAULT 0,
    FirstSeenAt  DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    LastSeenAt   DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_User_Device UNIQUE (UserId, DeviceId),
    CONSTRAINT FK_UserDevices_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(Id) ON DELETE CASCADE
);
GO

-- 3. Tài khoản ngân hàng
CREATE TABLE dbo.BankAccounts (
    Id                   INT IDENTITY(1,1) PRIMARY KEY,
    UserId               INT            NOT NULL,
    AccountNumber        VARCHAR(20)    NOT NULL UNIQUE,
    AccountType          VARCHAR(20)    NOT NULL DEFAULT 'Checking' CHECK (AccountType IN ('Checking', 'Savings')),
    Balance              DECIMAL(18, 2) NOT NULL DEFAULT 0 CHECK (Balance >= 0),
    Currency             VARCHAR(10)    NOT NULL DEFAULT 'VND',
    DailyTransferLimit   DECIMAL(18, 2) NOT NULL DEFAULT 100000000,
    DailyWithdrawalLimit DECIMAL(18, 2) NOT NULL DEFAULT 20000000,
    Status               VARCHAR(20)    NOT NULL DEFAULT 'Active' CHECK (Status IN ('Active', 'Frozen', 'Closed')),
    CreatedAt            DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_BankAccounts_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(Id)
);
GO

-- 4. Thẻ ATM (Bổ sung trạng thái Retained = Bị máy ATM giữ thẻ)
CREATE TABLE dbo.AtmCards (
    Id                INT IDENTITY(1,1) PRIMARY KEY,
    AccountId         INT          NOT NULL,
    CardNumber        VARCHAR(19)  NOT NULL UNIQUE,
    PinHash           VARCHAR(256) NOT NULL,
    FailedPinAttempts INT          NOT NULL DEFAULT 0,
    Status            VARCHAR(20)  NOT NULL DEFAULT 'Active' CHECK (Status IN ('Active', 'Locked', 'Retained', 'Expired')),
    IssuedAt          DATETIME2    NOT NULL DEFAULT SYSUTCDATETIME(),
    ExpiresAt         DATETIME2    NOT NULL,
    CONSTRAINT FK_AtmCards_BankAccounts FOREIGN KEY (AccountId) REFERENCES dbo.BankAccounts(Id)
);
GO

-- 5. Máy ATM (Trạng thái: Off, Online, Serving, OutOfCash, Maintenance)
CREATE TABLE dbo.AtmMachines (
    Id            INT IDENTITY(1,1) PRIMARY KEY,
    MachineCode   VARCHAR(30)    NOT NULL UNIQUE,
    Location      NVARCHAR(200)  NOT NULL,
    CashAvailable DECIMAL(18, 2) NOT NULL DEFAULT 0 CHECK (CashAvailable >= 0),
    Status        VARCHAR(20)    NOT NULL DEFAULT 'Online' CHECK (Status IN ('Off', 'Online', 'Serving', 'Maintenance', 'OutOfCash')),
    UpdatedAt     DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

-- 6. Cơ cấu mệnh giá tiền mặt trong máy ATM (50k, 100k, 200k, 500k)
CREATE TABLE dbo.AtmCashDenominations (
    Id           INT IDENTITY(1,1) PRIMARY KEY,
    AtmMachineId INT       NOT NULL,
    Denomination INT       NOT NULL CHECK (Denomination IN (50000, 100000, 200000, 500000)),
    Quantity     INT       NOT NULL DEFAULT 0 CHECK (Quantity >= 0),
    UpdatedAt    DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_AtmMachine_Denomination UNIQUE (AtmMachineId, Denomination),
    CONSTRAINT FK_AtmCashDenominations_AtmMachines FOREIGN KEY (AtmMachineId) REFERENCES dbo.AtmMachines(Id) ON DELETE CASCADE
);
GO

-- 6b. Phiên giao dịch ATM (Sơ đồ trạng thái Session - Đồ án 9)
CREATE TABLE dbo.AtmSessions (
    Id             INT IDENTITY(1,1) PRIMARY KEY,
    SessionCode    VARCHAR(40)   NOT NULL UNIQUE,
    AtmMachineId   INT           NOT NULL,
    AtmCardId      INT           NULL,
    State          VARCHAR(30)   NOT NULL DEFAULT 'WaitingCard' CHECK (State IN ('WaitingCard', 'WaitingPin', 'SelectingTransaction', 'Processing', 'EjectingCard', 'CardRetained', 'TimedOut', 'Closed')),
    StartedAt      DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    LastActivityAt DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    ExpiresAt      DATETIME2     NOT NULL,
    EndedAt        DATETIME2     NULL,
    CloseReason    NVARCHAR(200) NULL,
    CONSTRAINT FK_AtmSessions_Machine FOREIGN KEY (AtmMachineId) REFERENCES dbo.AtmMachines(Id) ON DELETE CASCADE,
    CONSTRAINT FK_AtmSessions_Card FOREIGN KEY (AtmCardId) REFERENCES dbo.AtmCards(Id) ON DELETE SET NULL
);
GO

-- 7. Nhật ký giao dịch (Chỉ ghi thêm - Append-Only, có IdempotencyKey chống trừ tiền 2 lần)
CREATE TABLE dbo.Transactions (
    Id                   INT IDENTITY(1,1) PRIMARY KEY,
    ReferenceCode        VARCHAR(40)    NOT NULL UNIQUE,
    IdempotencyKey       VARCHAR(80)    NULL,
    AccountId            INT            NOT NULL,
    RelatedAccountNumber VARCHAR(30)    NULL,
    AtmMachineId         INT            NULL,
    Type                 VARCHAR(30)    NOT NULL CHECK (Type IN ('Deposit', 'Withdraw', 'TransferOut', 'TransferIn', 'InterbankOut', 'AtmWithdraw', 'AtmDeposit', 'AtmTransferOut', 'AtmInquiry', 'BillPayment', 'Reversal')),
    Amount               DECIMAL(18, 2) NOT NULL CHECK (Amount >= 0),
    BalanceAfter         DECIMAL(18, 2) NOT NULL,
    Channel              VARCHAR(20)    NOT NULL CHECK (Channel IN ('Online', 'Mobile', 'ATM', 'Admin')),
    AuthMethod           VARCHAR(30)    NULL CHECK (AuthMethod IN ('PIN', 'OTP', 'Biometric', 'System', NULL)),
    Description          NVARCHAR(300)  NOT NULL,
    Status               VARCHAR(20)    NOT NULL DEFAULT 'Success' CHECK (Status IN ('Success', 'Failed', 'Reversed', 'Timeout')),
    CreatedAt            DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_Transactions_BankAccounts FOREIGN KEY (AccountId) REFERENCES dbo.BankAccounts(Id),
    CONSTRAINT FK_Transactions_AtmMachines FOREIGN KEY (AtmMachineId) REFERENCES dbo.AtmMachines(Id)
);
GO

CREATE UNIQUE INDEX UX_Transactions_IdempotencyKey
    ON dbo.Transactions(AccountId, IdempotencyKey)
    WHERE IdempotencyKey IS NOT NULL;
GO

-- 8. Chuyển khoản (Trong và ngoài ngân hàng)
CREATE TABLE dbo.Transfers (
    Id              INT IDENTITY(1,1) PRIMARY KEY,
    TransferCode    VARCHAR(40)    NOT NULL UNIQUE,
    IdempotencyKey  VARCHAR(80)    NULL,
    FromAccountId   INT            NOT NULL,
    ToAccountId     INT            NULL,
    ExternalBankCode VARCHAR(30)   NULL,
    ExternalAccountNumber VARCHAR(30) NULL,
    ExternalOwnerName NVARCHAR(120) NULL,
    TransferScope   VARCHAR(20)    NOT NULL DEFAULT 'Internal' CHECK (TransferScope IN ('Internal', 'Interbank')),
    Amount          DECIMAL(18, 2) NOT NULL CHECK (Amount > 0),
    Fee             DECIMAL(18, 2) NOT NULL DEFAULT 0,
    AuthMethod      VARCHAR(20)    NOT NULL DEFAULT 'OTP' CHECK (AuthMethod IN ('PIN', 'OTP', 'Biometric')),
    DeviceId        VARCHAR(100)   NULL,
    Note            NVARCHAR(300)  NOT NULL,
    Status          VARCHAR(20)    NOT NULL DEFAULT 'Completed' CHECK (Status IN ('Completed', 'Failed', 'Timeout', 'Reversed')),
    CreatedAt       DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_Transfers_FromAccount FOREIGN KEY (FromAccountId) REFERENCES dbo.BankAccounts(Id),
    CONSTRAINT FK_Transfers_ToAccount FOREIGN KEY (ToAccountId) REFERENCES dbo.BankAccounts(Id)
);
GO

-- 9. Thanh toán hóa đơn (Điện, Nước, Internet, Học phí)
CREATE TABLE dbo.BillPayments (
    Id             INT IDENTITY(1,1) PRIMARY KEY,
    BillCode       VARCHAR(40)    NOT NULL UNIQUE,
    AccountId      INT            NOT NULL,
    ProviderCode   VARCHAR(30)    NOT NULL,
    ProviderName   NVARCHAR(120)  NOT NULL,
    CustomerRef    VARCHAR(50)    NOT NULL,
    Amount         DECIMAL(18, 2) NOT NULL CHECK (Amount > 0),
    AuthMethod     VARCHAR(20)    NOT NULL DEFAULT 'OTP',
    ReferenceCode  VARCHAR(40)    NOT NULL,
    Status         VARCHAR(20)    NOT NULL DEFAULT 'Paid',
    PaidAt         DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_BillPayments_BankAccounts FOREIGN KEY (AccountId) REFERENCES dbo.BankAccounts(Id)
);
GO

-- 10. Danh bạ người thụ hưởng
CREATE TABLE dbo.Beneficiaries (
    Id                       INT IDENTITY(1,1) PRIMARY KEY,
    UserId                   INT           NOT NULL,
    Nickname                 NVARCHAR(100) NOT NULL,
    BeneficiaryAccountNumber VARCHAR(30)   NOT NULL,
    BeneficiaryName          NVARCHAR(120) NOT NULL,
    BankName                 NVARCHAR(80)  NOT NULL DEFAULT N'NovaBank',
    CreatedAt                DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_User_BeneficiaryAccount UNIQUE (UserId, BeneficiaryAccountNumber, BankName),
    CONSTRAINT FK_Beneficiaries_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(Id) ON DELETE CASCADE
);
GO

-- 11. Sổ tiết kiệm trực tuyến có kỳ hạn
CREATE TABLE dbo.SavingsDeposits (
    Id              INT IDENTITY(1,1) PRIMARY KEY,
    UserId          INT            NOT NULL,
    SourceAccountId INT            NOT NULL,
    SavingsCode     VARCHAR(40)    NOT NULL UNIQUE,
    PrincipalAmount DECIMAL(18, 2) NOT NULL CHECK (PrincipalAmount >= 1000000),
    InterestRate    DECIMAL(5, 2)  NOT NULL CHECK (InterestRate > 0),
    TermMonths      INT            NOT NULL CHECK (TermMonths IN (1, 3, 6, 12)),
    OpenedAt        DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
    MaturityDate    DATETIME2      NOT NULL,
    SettledAmount   DECIMAL(18, 2) NULL,
    SettledAt       DATETIME2      NULL,
    Status          VARCHAR(20)    NOT NULL DEFAULT 'Active' CHECK (Status IN ('Active', 'Settled')),
    CONSTRAINT FK_SavingsDeposits_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(Id),
    CONSTRAINT FK_SavingsDeposits_BankAccounts FOREIGN KEY (SourceAccountId) REFERENCES dbo.BankAccounts(Id)
);
GO

-- 12. Mã xác thực OTP giao dịch
CREATE TABLE dbo.OtpCodes (
    Id             INT IDENTITY(1,1) PRIMARY KEY,
    UserId         INT         NOT NULL,
    Code           VARCHAR(10) NOT NULL,
    Purpose        VARCHAR(40) NOT NULL,
    ExpiresAt      DATETIME2   NOT NULL,
    FailedAttempts INT         NOT NULL DEFAULT 0,
    IsUsed         BIT         NOT NULL DEFAULT 0,
    CreatedAt      DATETIME2   NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_OtpCodes_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(Id) ON DELETE CASCADE
);
GO

-- 13. Đối soát cuối ngày giữa ATM và Ngân hàng lõi
CREATE TABLE dbo.AtmReconciliations (
    Id                   INT IDENTITY(1,1) PRIMARY KEY,
    ReconciliationCode   VARCHAR(40)    NOT NULL UNIQUE,
    AtmMachineId         INT            NOT NULL,
    ReconciliationDate   DATE           NOT NULL,
    CoreTotalWithdrawn   DECIMAL(18, 2) NOT NULL,
    CoreTotalDeposited   DECIMAL(18, 2) NOT NULL,
    CoreTotalReversed    DECIMAL(18, 2) NOT NULL,
    AtmReportedCash      DECIMAL(18, 2) NOT NULL,
    ExpectedMachineCash  DECIMAL(18, 2) NOT NULL,
    DiscrepancyAmount    DECIMAL(18, 2) NOT NULL,
    Status               VARCHAR(20)    NOT NULL CHECK (Status IN ('Matched', 'Discrepancy')),
    OperatorUserId       INT            NOT NULL,
    Note                 NVARCHAR(300)  NULL,
    CreatedAt            DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_AtmReconciliations_Machine FOREIGN KEY (AtmMachineId) REFERENCES dbo.AtmMachines(Id),
    CONSTRAINT FK_AtmReconciliations_Operator FOREIGN KEY (OperatorUserId) REFERENCES dbo.Users(Id)
);
GO

-- 14. Nhật ký kiểm toán hệ thống (Append-Only Audit Logs)
CREATE TABLE dbo.AuditLogs (
    Id            INT IDENTITY(1,1) PRIMARY KEY,
    UserId        INT           NULL,
    Action        VARCHAR(100)  NOT NULL,
    Detail        NVARCHAR(500) NOT NULL,
    IpAddress     VARCHAR(50)   NULL,
    IntegrityHash VARCHAR(128)  NULL,
    CreatedAt     DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_AuditLogs_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(Id)
);
GO

-- ============================================================================
-- PHẦN 2: CHỈ MỤC TỐI ƯU
-- ============================================================================
CREATE INDEX IX_BankAccounts_UserId ON dbo.BankAccounts(UserId);
CREATE INDEX IX_AtmCards_AccountId ON dbo.AtmCards(AccountId);
CREATE INDEX IX_Transactions_AccountId_CreatedAt ON dbo.Transactions(AccountId, CreatedAt DESC);
CREATE INDEX IX_Transfers_FromAccountId ON dbo.Transfers(FromAccountId, CreatedAt DESC);
CREATE INDEX IX_BillPayments_AccountId ON dbo.BillPayments(AccountId, PaidAt DESC);
CREATE INDEX IX_AtmReconciliations_Machine_Date ON dbo.AtmReconciliations(AtmMachineId, ReconciliationDate DESC);
GO

-- ============================================================================
-- PHẦN 3: APPEND-ONLY TRIGGERS (CHẶN SỬA/XÓA LỊCH SỬ GIAO DỊCH & AUDIT LOG)
-- ============================================================================
CREATE TRIGGER dbo.trg_Transactions_AppendOnly
ON dbo.Transactions
INSTEAD OF UPDATE, DELETE
AS
BEGIN
    RAISERROR(N'Bảng Transactions là nhật ký chỉ ghi thêm (Append-Only), không được phép sửa hoặc xóa bản ghi.', 16, 1);
END;
GO

CREATE TRIGGER dbo.trg_AuditLogs_AppendOnly
ON dbo.AuditLogs
INSTEAD OF UPDATE, DELETE
AS
BEGIN
    RAISERROR(N'Bảng AuditLogs là nhật ký kiểm toán chỉ ghi thêm (Append-Only), không được phép sửa hoặc xóa.', 16, 1);
END;
GO

CREATE TRIGGER dbo.trg_AtmMachines_AutoStatus
ON dbo.AtmMachines
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE m
    SET Status = CASE
            WHEN m.Status IN ('Maintenance', 'Off') THEN m.Status
            WHEN m.CashAvailable < 50000 THEN 'OutOfCash'
            ELSE 'Online'
        END,
        UpdatedAt = SYSUTCDATETIME()
    FROM dbo.AtmMachines m
    INNER JOIN inserted i ON m.Id = i.Id;
END;
GO

CREATE TRIGGER dbo.trg_AtmCards_LogLock
ON dbo.AtmCards
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.AuditLogs (UserId, Action, Detail, IpAddress)
    SELECT
        a.UserId,
        'TRIGGER_CARD_STATUS_CHANGE',
        N'Thẻ ' + i.CardNumber + N' chuyển trạng thái từ ' + d.Status + N' sang ' + i.Status,
        'SQL-TRIGGER'
    FROM inserted i
    INNER JOIN deleted d ON i.Id = d.Id
    INNER JOIN dbo.BankAccounts a ON i.AccountId = a.Id
    WHERE i.Status IN ('Locked', 'Retained') AND d.Status <> i.Status;
END;
GO

-- ============================================================================
-- PHẦN 4: VIEWS BÁO CÁO
-- ============================================================================
CREATE VIEW dbo.vw_CustomerAccountsOverview AS
SELECT
    u.Id AS UserId, u.Username, u.FullName, u.Phone, u.Status AS UserStatus,
    a.Id AS AccountId, a.AccountNumber, a.AccountType, a.Balance, a.Status AS AccountStatus,
    c.CardNumber, c.Status AS CardStatus
FROM dbo.Users u
INNER JOIN dbo.BankAccounts a ON u.Id = a.UserId
LEFT JOIN dbo.AtmCards c ON a.Id = c.AccountId;
GO

CREATE VIEW dbo.vw_AtmMachineInventory AS
SELECT
    m.Id AS MachineId, m.MachineCode, m.Location, m.CashAvailable, m.Status,
    SUM(CAST(d.Denomination AS BIGINT) * d.Quantity) AS CassetteTotalValue,
    MAX(CASE WHEN d.Denomination = 500000 THEN d.Quantity ELSE 0 END) AS Notes500k,
    MAX(CASE WHEN d.Denomination = 200000 THEN d.Quantity ELSE 0 END) AS Notes200k,
    MAX(CASE WHEN d.Denomination = 100000 THEN d.Quantity ELSE 0 END) AS Notes100k,
    MAX(CASE WHEN d.Denomination = 50000  THEN d.Quantity ELSE 0 END) AS Notes50k
FROM dbo.AtmMachines m
LEFT JOIN dbo.AtmCashDenominations d ON m.Id = d.AtmMachineId
GROUP BY m.Id, m.MachineCode, m.Location, m.CashAvailable, m.Status;
GO

CREATE VIEW dbo.vw_TransactionHistoryDetail AS
SELECT
    t.Id, t.ReferenceCode, t.IdempotencyKey, u.FullName AS OwnerName,
    a.AccountNumber, t.RelatedAccountNumber, m.MachineCode,
    t.Type, t.Amount, t.BalanceAfter, t.Channel, t.AuthMethod,
    t.Description, t.Status, t.CreatedAt
FROM dbo.Transactions t
INNER JOIN dbo.BankAccounts a ON t.AccountId = a.Id
INNER JOIN dbo.Users u ON a.UserId = u.Id
LEFT JOIN dbo.AtmMachines m ON t.AtmMachineId = m.Id;
GO

-- ============================================================================
-- PHẦN 5: STORED PROCEDURES NGHIỆP VỤ (CHỐNG TRÙNG LẶP IDEMPOTENCY & ĐỐI SOÁT)
-- ============================================================================
CREATE PROCEDURE dbo.sp_TransferMoney
    @FromAccountNumber VARCHAR(20),
    @ToAccountNumber   VARCHAR(20),
    @Amount            DECIMAL(18, 2),
    @AuthMethod        VARCHAR(20),
    @IdempotencyKey    VARCHAR(80),
    @Note              NVARCHAR(300)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF EXISTS (SELECT 1 FROM dbo.Transfers WHERE IdempotencyKey = @IdempotencyKey AND Status = 'Completed')
    BEGIN
        SELECT TOP 1 * FROM dbo.Transfers WHERE IdempotencyKey = @IdempotencyKey;
        RETURN;
    END

    IF @FromAccountNumber = @ToAccountNumber
        THROW 50001, N'Không thể chuyển khoản cho chính tài khoản nguồn.', 1;
    IF @Amount <= 0
        THROW 50002, N'Số tiền chuyển phải lớn hơn 0.', 1;

    BEGIN TRANSACTION;
        DECLARE @FromId INT, @ToId INT, @FromBalance DECIMAL(18,2), @FromLimit DECIMAL(18,2), @FromStatus VARCHAR(20), @ToStatus VARCHAR(20);
        SELECT @FromId = Id, @FromBalance = Balance, @FromLimit = DailyTransferLimit, @FromStatus = Status
        FROM dbo.BankAccounts WITH (UPDLOCK, ROWLOCK) WHERE AccountNumber = @FromAccountNumber;

        SELECT @ToId = Id, @ToStatus = Status
        FROM dbo.BankAccounts WITH (UPDLOCK, ROWLOCK) WHERE AccountNumber = @ToAccountNumber;

        IF @FromId IS NULL OR @ToId IS NULL THROW 50003, N'Tài khoản không tồn tại.', 1;
        IF @FromStatus <> 'Active' OR @ToStatus <> 'Active' THROW 50004, N'Tài khoản không hoạt động.', 1;
        IF @FromBalance < @Amount THROW 50005, N'Số dư không đủ.', 1;

        UPDATE dbo.BankAccounts SET Balance = Balance - @Amount WHERE Id = @FromId;
        UPDATE dbo.BankAccounts SET Balance = Balance + @Amount WHERE Id = @ToId;

        DECLARE @NewFromBal DECIMAL(18,2) = @FromBalance - @Amount;
        DECLARE @NewToBal DECIMAL(18,2);
        SELECT @NewToBal = Balance FROM dbo.BankAccounts WHERE Id = @ToId;

        DECLARE @Code VARCHAR(40) = 'TRF' + RIGHT(REPLACE(CONVERT(VARCHAR(36), NEWID()), '-', ''), 12);
        INSERT INTO dbo.Transfers (TransferCode, IdempotencyKey, FromAccountId, ToAccountId, TransferScope, Amount, Fee, AuthMethod, Note, Status)
        VALUES (@Code, @IdempotencyKey, @FromId, @ToId, 'Internal', @Amount, 0, @AuthMethod, @Note, 'Completed');

        INSERT INTO dbo.Transactions (ReferenceCode, IdempotencyKey, AccountId, RelatedAccountNumber, Type, Amount, BalanceAfter, Channel, AuthMethod, Description, Status)
        VALUES
            ('OUT' + RIGHT(@Code, 12), @IdempotencyKey, @FromId, @ToAccountNumber, 'TransferOut', @Amount, @NewFromBal, 'Mobile', @AuthMethod, @Note, 'Success'),
            ('INC' + RIGHT(@Code, 12), NULL,            @ToId,   @FromAccountNumber, 'TransferIn',  @Amount, @NewToBal,   'Mobile', @AuthMethod, @Note, 'Success');
    COMMIT TRANSACTION;
END;
GO

CREATE PROCEDURE dbo.sp_AtmWithdraw
    @MachineCode    VARCHAR(30),
    @CardNumber     VARCHAR(19),
    @Amount         DECIMAL(18, 2),
    @IdempotencyKey VARCHAR(80)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF (@Amount <= 0) OR (CAST(@Amount AS BIGINT) % 50000 <> 0)
        THROW 50010, N'Số tiền rút ATM phải là bội số 50.000 VND.', 1;

    BEGIN TRANSACTION;
        DECLARE @AccountId INT, @CardStatus VARCHAR(20), @AccBalance DECIMAL(18,2);
        SELECT @AccountId = c.AccountId, @CardStatus = c.Status, @AccBalance = a.Balance
        FROM dbo.AtmCards c INNER JOIN dbo.BankAccounts a WITH (UPDLOCK, ROWLOCK) ON c.AccountId = a.Id
        WHERE c.CardNumber = @CardNumber;

        IF @AccountId IS NULL OR @CardStatus <> 'Active' THROW 50011, N'Thẻ ATM không khả dụng.', 1;

        DECLARE @MachineId INT, @MachineCash DECIMAL(18,2), @MachineStatus VARCHAR(20);
        SELECT @MachineId = Id, @MachineCash = CashAvailable, @MachineStatus = Status
        FROM dbo.AtmMachines WITH (UPDLOCK, ROWLOCK) WHERE MachineCode = @MachineCode;

        IF @MachineId IS NULL OR @MachineStatus <> 'Online' THROW 50012, N'Máy ATM không sẵn sàng.', 1;
        IF @MachineCash < @Amount THROW 50013, N'Máy ATM không đủ tiền mặt.', 1;
        IF @AccBalance < @Amount THROW 50014, N'Số dư tài khoản không đủ.', 1;

        UPDATE dbo.BankAccounts SET Balance = Balance - @Amount WHERE Id = @AccountId;
        UPDATE dbo.AtmMachines SET CashAvailable = CashAvailable - @Amount WHERE Id = @MachineId;

        DECLARE @Ref VARCHAR(40) = 'ATM' + RIGHT(REPLACE(CONVERT(VARCHAR(36), NEWID()), '-', ''), 12);
        INSERT INTO dbo.Transactions (ReferenceCode, IdempotencyKey, AccountId, AtmMachineId, Type, Amount, BalanceAfter, Channel, AuthMethod, Description, Status)
        VALUES (@Ref, @IdempotencyKey, @AccountId, @MachineId, 'AtmWithdraw', @Amount, @AccBalance - @Amount, 'ATM', 'PIN', N'Rút tiền tại ' + @MachineCode, 'Success');
    COMMIT TRANSACTION;
END;
GO

CREATE PROCEDURE dbo.sp_ReplenishAtm
    @MachineCode VARCHAR(30),
    @Add500k INT = 0, @Add200k INT = 0, @Add100k INT = 0, @Add50k INT = 0
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRANSACTION;
        DECLARE @MachineId INT;
        SELECT @MachineId = Id FROM dbo.AtmMachines WHERE MachineCode = @MachineCode;
        IF @MachineId IS NULL THROW 50020, N'Không tìm thấy máy ATM.', 1;

        UPDATE dbo.AtmCashDenominations SET Quantity = Quantity + @Add500k, UpdatedAt = SYSUTCDATETIME() WHERE AtmMachineId = @MachineId AND Denomination = 500000;
        UPDATE dbo.AtmCashDenominations SET Quantity = Quantity + @Add200k, UpdatedAt = SYSUTCDATETIME() WHERE AtmMachineId = @MachineId AND Denomination = 200000;
        UPDATE dbo.AtmCashDenominations SET Quantity = Quantity + @Add100k, UpdatedAt = SYSUTCDATETIME() WHERE AtmMachineId = @MachineId AND Denomination = 100000;
        UPDATE dbo.AtmCashDenominations SET Quantity = Quantity + @Add50k,  UpdatedAt = SYSUTCDATETIME() WHERE AtmMachineId = @MachineId AND Denomination = 50000;

        DECLARE @AddedTotal DECIMAL(18,2) = (@Add500k * 500000.0) + (@Add200k * 200000.0) + (@Add100k * 100000.0) + (@Add50k * 50000.0);
        UPDATE dbo.AtmMachines SET CashAvailable = CashAvailable + @AddedTotal, Status = 'Online', UpdatedAt = SYSUTCDATETIME() WHERE Id = @MachineId;
    COMMIT TRANSACTION;
END;
GO

CREATE PROCEDURE dbo.sp_ReconcileAtm
    @MachineId      INT,
    @OperatorUserId INT,
    @ReconcileDate  DATE
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Withdrawn DECIMAL(18,2) = 0, @Deposited DECIMAL(18,2) = 0, @Reversed DECIMAL(18,2) = 0;
    DECLARE @AtmCash DECIMAL(18,2) = 0, @CassetteCash DECIMAL(18,2) = 0;

    SELECT @Withdrawn = ISNULL(SUM(Amount), 0) FROM dbo.Transactions WHERE AtmMachineId = @MachineId AND Type = 'AtmWithdraw' AND CAST(CreatedAt AS DATE) = @ReconcileDate;
    SELECT @Deposited = ISNULL(SUM(Amount), 0) FROM dbo.Transactions WHERE AtmMachineId = @MachineId AND Type = 'AtmDeposit'  AND CAST(CreatedAt AS DATE) = @ReconcileDate;
    SELECT @Reversed  = ISNULL(SUM(Amount), 0) FROM dbo.Transactions WHERE AtmMachineId = @MachineId AND Type = 'Reversal'    AND CAST(CreatedAt AS DATE) = @ReconcileDate;

    SELECT @AtmCash = CashAvailable FROM dbo.AtmMachines WHERE Id = @MachineId;
    SELECT @CassetteCash = ISNULL(SUM(CAST(Denomination AS DECIMAL(18,2)) * Quantity), 0) FROM dbo.AtmCashDenominations WHERE AtmMachineId = @MachineId;

    DECLARE @Diff DECIMAL(18,2) = @AtmCash - @CassetteCash;
    DECLARE @Code VARCHAR(40) = 'REC' + CONVERT(VARCHAR(8), @ReconcileDate, 112) + CAST(@MachineId AS VARCHAR(10));

    INSERT INTO dbo.AtmReconciliations
        (ReconciliationCode, AtmMachineId, ReconciliationDate, CoreTotalWithdrawn, CoreTotalDeposited, CoreTotalReversed, AtmReportedCash, ExpectedMachineCash, DiscrepancyAmount, Status, OperatorUserId, Note)
    VALUES
        (@Code, @MachineId, @ReconcileDate, @Withdrawn, @Deposited, @Reversed, @AtmCash, @CassetteCash, @Diff,
         CASE WHEN @Diff = 0 THEN 'Matched' ELSE 'Discrepancy' END, @OperatorUserId, N'Đối soát cuối ngày ATM & Ngân hàng lõi');
END;
GO

CREATE PROCEDURE dbo.sp_GetAccountStatement
    @AccountNumber VARCHAR(20),
    @FromDate      DATETIME2 = NULL,
    @ToDate        DATETIME2 = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT * FROM dbo.vw_TransactionHistoryDetail
    WHERE AccountNumber = @AccountNumber
      AND (@FromDate IS NULL OR CreatedAt >= @FromDate)
      AND (@ToDate IS NULL OR CreatedAt <= @ToDate)
    ORDER BY CreatedAt DESC;
END;
GO

-- ============================================================================
-- PHẦN 6: DỮ LIỆU MẪU ĐẦY ĐỦ
-- ============================================================================
INSERT INTO dbo.Users (Username, PasswordHash, FullName, Email, Phone, IdentityNumber, Role, Status, BiometricEnrolled)
VALUES
    ('admin',      'DEMO_HASH_ADMIN',    N'Quản trị viên Hệ thống', 'admin@atmbank.vn',     '0901000001', '001090000001', 'Admin',     'Active', 1),
    ('operator',   'DEMO_HASH_OPERATOR', N'Nhân viên Vận hành ATM', 'operator@atmbank.vn',  '0901000002', '001091000002', 'Operator',  'Active', 1),
    ('staff',      'DEMO_HASH_STAFF',    N'Nhân viên Ngân hàng',    'staff@atmbank.vn',     '0901000003', '001092000003', 'BankStaff', 'Active', 1),
    ('nguyenvana', 'DEMO_HASH_USER1',    N'Nguyễn Văn An',          'nguyenvana@gmail.com', '0912345678', '001095012345', 'Customer',  'Active', 1),
    ('tranthib',   'DEMO_HASH_USER2',    N'Trần Thị Bình',          'tranthib@gmail.com',   '0987654321', '079196054321', 'Customer',  'Active', 1);

INSERT INTO dbo.UserDevices (UserId, DeviceId, DeviceName, IsTrusted)
VALUES
    (3, 'DEVICE-AN-IPHONE15', N'iPhone 15 Pro - Nguyễn Văn An', 1),
    (4, 'DEVICE-BINH-S24',    N'Samsung S24 - Trần Thị Bình',   1);

INSERT INTO dbo.BankAccounts (UserId, AccountNumber, AccountType, Balance, DailyTransferLimit, DailyWithdrawalLimit, Status)
VALUES
    (3, '1000100001', 'Checking', 55000000,  100000000, 20000000, 'Active'),
    (3, '1000100011', 'Savings',  120000000, 50000000,  10000000, 'Active'),
    (4, '1000100002', 'Checking', 32500000,  100000000, 20000000, 'Active');

INSERT INTO dbo.AtmCards (AccountId, CardNumber, PinHash, Status, ExpiresAt)
VALUES
    (1, '9704000010000001', 'DEMO_PIN_123456', 'Active', DATEADD(YEAR, 4, SYSUTCDATETIME())),
    (3, '9704000010000002', 'DEMO_PIN_654321', 'Active', DATEADD(YEAR, 5, SYSUTCDATETIME()));

INSERT INTO dbo.AtmMachines (MachineCode, Location, CashAvailable, Status)
VALUES
    ('ATM-HN-01',  N'Chi nhánh Hoàn Kiếm - 15 Lý Thái Tổ, Hà Nội', 250000000, 'Online'),
    ('ATM-HN-02',  N'ĐH Bách Khoa - Số 1 Đại Cồ Việt, Hà Nội',      120000000, 'Online'),
    ('ATM-HCM-01', N'Chi nhánh Quận 1 - 72 Lê Thánh Tôn, TP.HCM',   300000000, 'Online'),
    ('ATM-DN-01',  N'Chi nhánh Hải Châu - 110 Bạch Đằng, Đà Nẵng',    5000000, 'Maintenance');

INSERT INTO dbo.AtmCashDenominations (AtmMachineId, Denomination, Quantity)
VALUES
    (1, 500000, 300), (1, 200000, 300), (1, 100000, 300), (1, 50000, 200),
    (2, 500000, 140), (2, 200000, 150), (2, 100000, 150), (2, 50000, 100),
    (3, 500000, 400), (3, 200000, 300), (3, 100000, 300), (3, 50000, 200),
    (4, 500000, 5),   (4, 200000, 5),   (4, 100000, 10),  (4, 50000, 10);

INSERT INTO dbo.Beneficiaries (UserId, Nickname, BeneficiaryAccountNumber, BeneficiaryName, BankName)
VALUES
    (3, N'Chị Bình (Tiền nhà)', '1000100002', N'Trần Thị Bình', N'NovaBank'),
    (4, N'Anh An (Đồng nghiệp)', '1000100001', N'Nguyễn Văn An', N'NovaBank');

INSERT INTO dbo.SavingsDeposits (UserId, SourceAccountId, SavingsCode, PrincipalAmount, InterestRate, TermMonths, MaturityDate, Status)
VALUES
    (3, 1, 'SAV202611010001', 20000000, 5.80, 6, DATEADD(MONTH, 6, SYSUTCDATETIME()), 'Active');

INSERT INTO dbo.Transfers (TransferCode, IdempotencyKey, FromAccountId, ToAccountId, TransferScope, Amount, Fee, AuthMethod, DeviceId, Note, Status)
VALUES
    ('TRF202612010001', 'SEED-TRF-001', 1, 3, 'Internal', 3000000, 0, 'OTP', 'DEVICE-AN-IPHONE15', N'Thanh toán hóa đơn', 'Completed');

INSERT INTO dbo.Transactions (ReferenceCode, IdempotencyKey, AccountId, RelatedAccountNumber, AtmMachineId, Type, Amount, BalanceAfter, Channel, AuthMethod, Description, Status)
VALUES
    ('TXN202612010001', 'SEED-001', 1, NULL,         NULL, 'Deposit',     60000000, 60000000, 'Online', 'System', N'Nạp tiền khởi tạo tài khoản', 'Success'),
    ('TXN202612010002', 'SEED-002', 1, NULL,         1,    'AtmWithdraw', 2000000,  58000000, 'ATM',    'PIN',    N'Rút tiền tại ATM-HN-01', 'Success'),
    ('TXN202612010003', 'SEED-003', 1, '1000100002', NULL, 'TransferOut', 3000000,  55000000, 'Mobile', 'OTP',    N'Chuyển khoản đến 1000100002 - Thanh toán hóa đơn', 'Success'),
    ('TXN202612010004', 'SEED-004', 3, '1000100001', NULL, 'TransferIn',  3000000,  32500000, 'Mobile', 'OTP',    N'Nhận chuyển khoản từ 1000100001 - Thanh toán hóa đơn', 'Success');

INSERT INTO dbo.AuditLogs (UserId, Action, Detail, IpAddress)
VALUES
    (1, 'SYSTEM_SEED', N'Khởi tạo CSDL chuẩn Đồ án 9 (14 bảng, Append-Only, QĐ 2345, Đối soát ATM)', '127.0.0.1');
GO
