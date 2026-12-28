using System.Text.Json;
using LineAssist.Domain.Entities;
using LineAssist.Domain.Enums;
using LineAssist.Domain.ValueObjects;
using Microsoft.Data.Sqlite;

namespace LineAssist.Data;

/// <summary>
/// İkili SQLite Kalıcı Veritabanı Katmanı (Repository Pattern):
/// 1) lineassist.db : Müşteriler, Yöneticiler, Çekici İstekleri, Sistem İşlem Logları (AuditLogs) ve Ayarlar
/// 2) drivers.db    : Çekici Sürücüleri (Drivers) ve Çekici Araç Envanteri (TowVehicles) için ayrılmış özel veritabanı
/// </summary>
public class LineAssistSqliteRepository
{
    private readonly string _mainConnStr;
    private readonly string _driversConnStr;

    public string MainDatabasePath { get; }
    public string DriversDatabasePath { get; }

    public LineAssistSqliteRepository(IWebHostEnvironment env)
    {
        string dataDir = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDir);

        MainDatabasePath = Path.Combine(dataDir, "lineassist.db");
        DriversDatabasePath = Path.Combine(dataDir, "drivers.db");

        _mainConnStr = $"Data Source={MainDatabasePath}";
        _driversConnStr = $"Data Source={DriversDatabasePath}";

        InitializeMainSchema();
        InitializeDriversSchema();
        MigrateAndNormalizeDatabases();
    }

    private SqliteConnection OpenMainConnection()
    {
        var conn = new SqliteConnection(_mainConnStr);
        conn.Open();
        return conn;
    }

    private SqliteConnection OpenDriversConnection()
    {
        var conn = new SqliteConnection(_driversConnStr);
        conn.Open();
        return conn;
    }

    private void InitializeMainSchema()
    {
        using var conn = OpenMainConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS AppSettings (
                Key TEXT PRIMARY KEY,
                Value TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Users (
                Id TEXT PRIMARY KEY,
                UserType TEXT NOT NULL,
                FullName TEXT NOT NULL,
                PhoneNumber TEXT NOT NULL,
                Email TEXT NOT NULL UNIQUE,
                PasswordHash TEXT NOT NULL,
                IsGuest INTEGER NOT NULL DEFAULT 0,
                HasInsurance INTEGER NOT NULL DEFAULT 0,
                InsurancePolicyNumber TEXT,
                CompletedRidesCount INTEGER NOT NULL DEFAULT 0,
                AdminTitle TEXT,
                ProfilePhotoUrl TEXT,
                NationalId TEXT,
                BirthDate TEXT,
                City TEXT,
                AddressDetail TEXT,
                EmergencyContact TEXT,
                BloodGroup TEXT,
                Bio TEXT,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS CustomerVehicles (
                Id TEXT PRIMARY KEY,
                CustomerId TEXT NOT NULL,
                PlateNumber TEXT NOT NULL,
                BrandAndModel TEXT NOT NULL,
                VehicleType INTEGER NOT NULL,
                Color TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS TowRequests (
                Id TEXT PRIMARY KEY,
                RequestCode TEXT NOT NULL,
                CustomerId TEXT NOT NULL,
                AssignedDriverId TEXT,
                CustomerVehiclePlate TEXT NOT NULL,
                CustomerVehicleModel TEXT NOT NULL,
                CustomerVehicleType INTEGER NOT NULL,
                RequestedTruckCategory INTEGER NOT NULL,
                BreakdownType INTEGER NOT NULL,
                CustomerNotes TEXT NOT NULL,
                PickupLat REAL NOT NULL,
                PickupLng REAL NOT NULL,
                PickupAddress TEXT NOT NULL,
                PickupSelectionMode TEXT NOT NULL,
                DropoffLat REAL NOT NULL,
                DropoffLng REAL NOT NULL,
                DropoffAddress TEXT NOT NULL,
                DropoffSelectionMode TEXT NOT NULL,
                TowingDistanceKm REAL NOT NULL,
                DriverApproachDistanceKm REAL,
                EstimatedPrice REAL NOT NULL,
                FinalPrice REAL,
                AppliedPricingStrategy TEXT NOT NULL,
                PaymentMethod INTEGER NOT NULL,
                IsPaid INTEGER NOT NULL,
                PaymentTransactionId TEXT,
                Status INTEGER NOT NULL,
                DriverRatingScore INTEGER,
                DriverReviewComment TEXT,
                TimelineJson TEXT NOT NULL,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS AuditLogs (
                Id TEXT PRIMARY KEY,
                ActionType TEXT NOT NULL,
                EntityName TEXT NOT NULL,
                EntityId TEXT NOT NULL,
                ActorEmail TEXT NOT NULL,
                Summary TEXT NOT NULL,
                Details TEXT NOT NULL,
                CreatedAt TEXT NOT NULL
            );
        ";
        cmd.ExecuteNonQuery();
    }

    private void InitializeDriversSchema()
    {
        using var conn = OpenDriversConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS TowVehicles (
                Id TEXT PRIMARY KEY,
                PlateNumber TEXT NOT NULL UNIQUE,
                BrandModel TEXT NOT NULL,
                Category INTEGER NOT NULL,
                MaxTonnage REAL NOT NULL,
                HasHydraulicWinch INTEGER NOT NULL,
                BaseOpeningFare REAL NOT NULL DEFAULT 850,
                PerKilometerRate REAL NOT NULL DEFAULT 45,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Drivers (
                Id TEXT PRIMARY KEY,
                FullName TEXT NOT NULL,
                PhoneNumber TEXT NOT NULL,
                Email TEXT NOT NULL UNIQUE,
                PasswordHash TEXT NOT NULL,
                LicenseCode TEXT NOT NULL,
                AssignedTruckId TEXT NOT NULL,
                IsOnDuty INTEGER NOT NULL DEFAULT 1,
                IsAvailable INTEGER NOT NULL DEFAULT 1,
                WalletBalance REAL NOT NULL DEFAULT 0,
                CompletedJobsCount INTEGER NOT NULL DEFAULT 0,
                RatingSum REAL NOT NULL DEFAULT 15,
                RatingCount INTEGER NOT NULL DEFAULT 3,
                CurrentLat REAL NOT NULL,
                CurrentLng REAL NOT NULL,
                CurrentAddress TEXT NOT NULL,
                ProfilePhotoUrl TEXT,
                NationalId TEXT,
                BirthDate TEXT,
                City TEXT,
                AddressDetail TEXT,
                EmergencyContact TEXT,
                BloodGroup TEXT,
                Bio TEXT,
                IbanNumber TEXT,
                ExperienceYears INTEGER NOT NULL DEFAULT 5,
                CreatedAt TEXT NOT NULL
            );
        ";
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Eski tek veritabanından sürücü ve araçları drivers.db'ye taşır ve admin e-postasını info@lineassist.com.tr yapar.
    /// </summary>
    private void MigrateAndNormalizeDatabases()
    {
        using var mainConn = OpenMainConnection();

        // Users tablosunda eksik sütun varsa tamamla
        var mainCols = GetColumns(mainConn, "Users");
        (string Name, string Def)[] userReqCols =
        [
            ("ProfilePhotoUrl", "TEXT"), ("NationalId", "TEXT"), ("BirthDate", "TEXT"),
            ("City", "TEXT"), ("AddressDetail", "TEXT"), ("EmergencyContact", "TEXT"),
            ("BloodGroup", "TEXT"), ("Bio", "TEXT"), ("AdminTitle", "TEXT")
        ];
        foreach (var (cName, cDef) in userReqCols)
        {
            if (!mainCols.Contains(cName))
            {
                using var alt = mainConn.CreateCommand();
                alt.CommandText = $"ALTER TABLE Users ADD COLUMN {cName} {cDef};";
                alt.ExecuteNonQuery();
            }
        }

        // Tüm eski @lineassist.com e-postalarını kurumsal @lineassist.com.tr domainine yükselt
        using (var admUpdate = mainConn.CreateCommand())
        {
            admUpdate.CommandText = @"
                UPDATE Users SET Email = 'info@lineassist.com.tr' WHERE UserType = 'Admin' AND (Email = 'admin@lineassist.com' OR Email = 'admin@lineassist.com.tr');
                UPDATE Users SET Email = REPLACE(Email, '@lineassist.com', '@lineassist.com.tr') WHERE Email LIKE '%@lineassist.com';";
            admUpdate.ExecuteNonQuery();
        }

        // Eğer drivers.db boşsa ve eski lineassist.db içinde TowVehicles / Driver kayıtları varsa otomatik drivers.db'ye aktar
        using var drvConn = OpenDriversConnection();
        using (var drvDomainFix = drvConn.CreateCommand())
        {
            drvDomainFix.CommandText = "UPDATE Drivers SET Email = REPLACE(Email, '@lineassist.com', '@lineassist.com.tr') WHERE Email LIKE '%@lineassist.com';";
            drvDomainFix.ExecuteNonQuery();
        }
        var tvCols = GetColumns(drvConn, "TowVehicles");
        if (!tvCols.Contains("BaseOpeningFare"))
        {
            using var a1 = drvConn.CreateCommand();
            a1.CommandText = "ALTER TABLE TowVehicles ADD COLUMN BaseOpeningFare REAL NOT NULL DEFAULT 850;";
            a1.ExecuteNonQuery();
        }
        if (!tvCols.Contains("PerKilometerRate"))
        {
            using var a2 = drvConn.CreateCommand();
            a2.CommandText = "ALTER TABLE TowVehicles ADD COLUMN PerKilometerRate REAL NOT NULL DEFAULT 45;";
            a2.ExecuteNonQuery();
        }

        long drvCount;
        using (var cntCmd = drvConn.CreateCommand())
        {
            cntCmd.CommandText = "SELECT COUNT(1) FROM Drivers;";
            drvCount = (long)(cntCmd.ExecuteScalar() ?? 0L);
        }

        if (drvCount == 0 && TableExists(mainConn, "TowVehicles") && mainCols.Contains("AssignedTruckId"))
        {
            // Eski TowVehicles aktar
            using (var oldV = mainConn.CreateCommand())
            {
                oldV.CommandText = "SELECT Id, PlateNumber, BrandModel, Category, MaxTonnage, HasHydraulicWinch, CreatedAt FROM TowVehicles;";
                using var vr = oldV.ExecuteReader();
                while (vr.Read())
                {
                    var cat = (TowTruckCategory)vr.GetInt32(3);
                    var proto = TowVehicle.CreateFromCategory(cat, vr.GetString(1), vr.GetString(2), vr.GetDouble(4), Guid.Parse(vr.GetString(0)), vr.GetInt32(5) == 1);
                    UpsertTowVehicle(proto);
                }
            }

            // Eski Driver kullanıcılarını drivers.db'ye aktar ve ana Users tablosundan temizle
            using (var oldD = mainConn.CreateCommand())
            {
                oldD.CommandText = @"
                    SELECT Id, FullName, PhoneNumber, Email, PasswordHash, LicenseCode, AssignedTruckId,
                           IsOnDuty, IsAvailable, WalletBalance, CompletedRidesCount, RatingSum, RatingCount,
                           CurrentLat, CurrentLng, CurrentAddress, CreatedAt,
                           ProfilePhotoUrl, NationalId, BirthDate, City, AddressDetail, EmergencyContact, BloodGroup, Bio
                    FROM Users WHERE UserType = 'Driver';";
                using var dr = oldD.ExecuteReader();
                while (dr.Read())
                {
                    using var ins = drvConn.CreateCommand();
                    ins.CommandText = @"
                        INSERT OR IGNORE INTO Drivers (
                            Id, FullName, PhoneNumber, Email, PasswordHash, LicenseCode, AssignedTruckId,
                            IsOnDuty, IsAvailable, WalletBalance, CompletedJobsCount, RatingSum, RatingCount,
                            CurrentLat, CurrentLng, CurrentAddress, CreatedAt,
                            ProfilePhotoUrl, NationalId, BirthDate, City, AddressDetail, EmergencyContact, BloodGroup, Bio,
                            ExperienceYears
                        ) VALUES (
                            $id, $name, $phone, $email, $pwd, $lic, $tid,
                            $duty, $avail, $wallet, $jobs, $rsum, $rcnt,
                            $lat, $lng, $addr, $created,
                            $photo, $nat, $bdate, $city, $adet, $emg, $blood, $bio, 6
                        );";
                    ins.Parameters.AddWithValue("$id", dr.GetString(0));
                    ins.Parameters.AddWithValue("$name", dr.GetString(1));
                    ins.Parameters.AddWithValue("$phone", dr.GetString(2));
                    ins.Parameters.AddWithValue("$email", dr.GetString(3));
                    ins.Parameters.AddWithValue("$pwd", dr.GetString(4));
                    ins.Parameters.AddWithValue("$lic", dr.IsDBNull(5) ? "SRC-4" : dr.GetString(5));
                    ins.Parameters.AddWithValue("$tid", dr.GetString(6));
                    ins.Parameters.AddWithValue("$duty", dr.GetInt32(7));
                    ins.Parameters.AddWithValue("$avail", dr.GetInt32(8));
                    ins.Parameters.AddWithValue("$wallet", dr.GetDouble(9));
                    ins.Parameters.AddWithValue("$jobs", dr.GetInt32(10));
                    ins.Parameters.AddWithValue("$rsum", dr.GetDouble(11));
                    ins.Parameters.AddWithValue("$rcnt", dr.GetInt32(12));
                    ins.Parameters.AddWithValue("$lat", dr.IsDBNull(13) ? 41.0422 : dr.GetDouble(13));
                    ins.Parameters.AddWithValue("$lng", dr.IsDBNull(14) ? 29.0083 : dr.GetDouble(14));
                    ins.Parameters.AddWithValue("$addr", dr.IsDBNull(15) ? "İstanbul" : dr.GetString(15));
                    ins.Parameters.AddWithValue("$created", dr.GetString(16));
                    ins.Parameters.AddWithValue("$photo", dr.IsDBNull(17) ? DBNull.Value : dr.GetString(17));
                    ins.Parameters.AddWithValue("$nat", dr.IsDBNull(18) ? DBNull.Value : dr.GetString(18));
                    ins.Parameters.AddWithValue("$bdate", dr.IsDBNull(19) ? DBNull.Value : dr.GetString(19));
                    ins.Parameters.AddWithValue("$city", dr.IsDBNull(20) ? DBNull.Value : dr.GetString(20));
                    ins.Parameters.AddWithValue("$adet", dr.IsDBNull(21) ? DBNull.Value : dr.GetString(21));
                    ins.Parameters.AddWithValue("$emg", dr.IsDBNull(22) ? DBNull.Value : dr.GetString(22));
                    ins.Parameters.AddWithValue("$blood", dr.IsDBNull(23) ? DBNull.Value : dr.GetString(23));
                    ins.Parameters.AddWithValue("$bio", dr.IsDBNull(24) ? DBNull.Value : dr.GetString(24));
                    ins.ExecuteNonQuery();
                }
            }

            using var cleanMain = mainConn.CreateCommand();
            cleanMain.CommandText = "DELETE FROM Users WHERE UserType = 'Driver'; DROP TABLE IF EXISTS TowVehicles;";
            cleanMain.ExecuteNonQuery();
        }
    }

    private static HashSet<string> GetColumns(SqliteConnection conn, string table)
    {
        var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({table});";
        using var r = cmd.ExecuteReader();
        while (r.Read()) cols.Add(r.GetString(1));
        return cols;
    }

    private static bool TableExists(SqliteConnection conn, string table)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM sqlite_master WHERE type='table' AND name=$n;";
        cmd.Parameters.AddWithValue("$n", table);
        return (long)(cmd.ExecuteScalar() ?? 0L) > 0;
    }

    public bool HasAnySeedData()
    {
        using var mainConn = OpenMainConnection();
        using var cmd = mainConn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM Users WHERE UserType = 'Admin';";
        return (long)(cmd.ExecuteScalar() ?? 0L) > 0;
    }

    // ==================== AYARLAR & AUDIT LOG ====================

    public string? GetSetting(string key)
    {
        using var conn = OpenMainConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Value FROM AppSettings WHERE Key = $k;";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() as string;
    }

    public void SetSetting(string key, string value)
    {
        using var conn = OpenMainConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO AppSettings (Key, Value, UpdatedAt)
            VALUES ($k, $v, $t)
            ON CONFLICT(Key) DO UPDATE SET Value = $v, UpdatedAt = $t;";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        cmd.Parameters.AddWithValue("$t", DateTime.Now.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void InsertAuditLog(AuditLogEntry log)
    {
        using var conn = OpenMainConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO AuditLogs (Id, ActionType, EntityName, EntityId, ActorEmail, Summary, Details, CreatedAt)
            VALUES ($id, $act, $ent, $eid, $actor, $sum, $det, $created);";
        cmd.Parameters.AddWithValue("$id", log.Id.ToString());
        cmd.Parameters.AddWithValue("$act", log.ActionType);
        cmd.Parameters.AddWithValue("$ent", log.EntityName);
        cmd.Parameters.AddWithValue("$eid", log.EntityId);
        cmd.Parameters.AddWithValue("$actor", log.ActorEmail);
        cmd.Parameters.AddWithValue("$sum", log.Summary);
        cmd.Parameters.AddWithValue("$det", log.Details);
        cmd.Parameters.AddWithValue("$created", log.CreatedAt.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public List<AuditLogEntry> GetRecentAuditLogs(int limit = 200)
    {
        var list = new List<AuditLogEntry>();
        using var conn = OpenMainConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, ActionType, EntityName, EntityId, ActorEmail, Summary, Details, CreatedAt FROM AuditLogs ORDER BY CreatedAt DESC LIMIT $lim;";
        cmd.Parameters.AddWithValue("$lim", limit);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new AuditLogEntry(
                actionType: r.GetString(1),
                entityName: r.GetString(2),
                entityId: r.GetString(3),
                actorEmail: r.GetString(4),
                summary: r.GetString(5),
                details: r.GetString(6),
                id: Guid.Parse(r.GetString(0)),
                createdAt: DateTime.Parse(r.GetString(7))));
        }
        return list;
    }

    // ==================== SÜRÜCÜ & ÇEKİCİ VERİTABANI (drivers.db) ====================

    public void UpsertTowVehicle(TowVehicle v)
    {
        using var conn = OpenDriversConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO TowVehicles (Id, PlateNumber, BrandModel, Category, MaxTonnage, HasHydraulicWinch, BaseOpeningFare, PerKilometerRate, CreatedAt)
            VALUES ($id, $plate, $brand, $cat, $ton, $winch, $base, $km, $created)
            ON CONFLICT(Id) DO UPDATE SET
                PlateNumber = $plate, BrandModel = $brand, Category = $cat, MaxTonnage = $ton,
                HasHydraulicWinch = $winch, BaseOpeningFare = $base, PerKilometerRate = $km;";
        cmd.Parameters.AddWithValue("$id", v.Id.ToString());
        cmd.Parameters.AddWithValue("$plate", v.PlateNumber);
        cmd.Parameters.AddWithValue("$brand", v.BrandModel);
        cmd.Parameters.AddWithValue("$cat", (int)v.Category);
        cmd.Parameters.AddWithValue("$ton", v.MaxTonnage);
        cmd.Parameters.AddWithValue("$winch", v.HasHydraulicWinch ? 1 : 0);
        cmd.Parameters.AddWithValue("$base", (double)v.BaseOpeningFare);
        cmd.Parameters.AddWithValue("$km", (double)v.PerKilometerRate);
        cmd.Parameters.AddWithValue("$created", v.CreatedAt.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void DeleteTowVehicle(Guid vehicleId)
    {
        using var conn = OpenDriversConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM TowVehicles WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", vehicleId.ToString());
        cmd.ExecuteNonQuery();
    }

    public void UpsertDriver(Driver d)
    {
        UpsertTowVehicle(d.AssignedTruck);

        using var conn = OpenDriversConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO Drivers (
                Id, FullName, PhoneNumber, Email, PasswordHash,
                LicenseCode, AssignedTruckId, IsOnDuty, IsAvailable, WalletBalance,
                CompletedJobsCount, RatingSum, RatingCount, CurrentLat, CurrentLng, CurrentAddress,
                ProfilePhotoUrl, NationalId, BirthDate, City, AddressDetail, EmergencyContact, BloodGroup, Bio,
                IbanNumber, ExperienceYears, CreatedAt
            ) VALUES (
                $id, $name, $phone, $email, $pwd,
                $lic, $tid, $duty, $avail, $wallet,
                $jobs, $rsum, $rcnt, $lat, $lng, $addr,
                $photo, $natid, $bdate, $city, $addrdet, $emg, $blood, $bio,
                $iban, $exp, $created
            )
            ON CONFLICT(Id) DO UPDATE SET
                FullName = $name, PhoneNumber = $phone, Email = $email, PasswordHash = $pwd,
                LicenseCode = $lic, AssignedTruckId = $tid, IsOnDuty = $duty, IsAvailable = $avail,
                WalletBalance = $wallet, CompletedJobsCount = $jobs, RatingSum = $rsum, RatingCount = $rcnt,
                CurrentLat = $lat, CurrentLng = $lng, CurrentAddress = $addr,
                ProfilePhotoUrl = $photo, NationalId = $natid, BirthDate = $bdate, City = $city,
                AddressDetail = $addrdet, EmergencyContact = $emg, BloodGroup = $blood, Bio = $bio,
                IbanNumber = $iban, ExperienceYears = $exp;";

        cmd.Parameters.AddWithValue("$id", d.Id.ToString());
        cmd.Parameters.AddWithValue("$name", d.FullName);
        cmd.Parameters.AddWithValue("$phone", d.PhoneNumber);
        cmd.Parameters.AddWithValue("$email", d.Email);
        cmd.Parameters.AddWithValue("$pwd", d.PasswordHash);
        cmd.Parameters.AddWithValue("$lic", d.LicenseCode);
        cmd.Parameters.AddWithValue("$tid", d.AssignedTruck.Id.ToString());
        cmd.Parameters.AddWithValue("$duty", d.IsOnDuty ? 1 : 0);
        cmd.Parameters.AddWithValue("$avail", d.IsAvailable ? 1 : 0);
        cmd.Parameters.AddWithValue("$wallet", (double)d.WalletBalance);
        cmd.Parameters.AddWithValue("$jobs", d.TotalCompletedJobs);
        cmd.Parameters.AddWithValue("$rsum", d.RatingSum);
        cmd.Parameters.AddWithValue("$rcnt", d.RatingCount);
        cmd.Parameters.AddWithValue("$lat", d.CurrentLocation.Latitude);
        cmd.Parameters.AddWithValue("$lng", d.CurrentLocation.Longitude);
        cmd.Parameters.AddWithValue("$addr", d.CurrentLocation.Address);
        BindPersonalParams(cmd, d);
        cmd.Parameters.AddWithValue("$iban", (object?)d.IbanNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$exp", d.ExperienceYears);
        cmd.Parameters.AddWithValue("$created", d.CreatedAt.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void DeleteDriver(Guid driverId)
    {
        using var conn = OpenDriversConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Drivers WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", driverId.ToString());
        cmd.ExecuteNonQuery();
    }

    // ==================== ANA VERİTABANI (lineassist.db) ====================

    private static void BindPersonalParams(SqliteCommand cmd, User u)
    {
        cmd.Parameters.AddWithValue("$photo", (object?)u.ProfilePhotoUrl ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$natid", (object?)u.NationalId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$bdate", (object?)u.BirthDate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$city", (object?)u.City ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$addrdet", (object?)u.AddressDetail ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$emg", (object?)u.EmergencyContact ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$blood", (object?)u.BloodGroup ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$bio", (object?)u.Bio ?? DBNull.Value);
    }

    public void UpsertCustomer(Customer c)
    {
        using var conn = OpenMainConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO Users (
                Id, UserType, FullName, PhoneNumber, Email, PasswordHash,
                IsGuest, HasInsurance, InsurancePolicyNumber, CompletedRidesCount,
                ProfilePhotoUrl, NationalId, BirthDate, City, AddressDetail, EmergencyContact, BloodGroup, Bio,
                CreatedAt
            ) VALUES (
                $id, 'Customer', $name, $phone, $email, $pwd,
                $guest, $ins, $pol, $rides,
                $photo, $natid, $bdate, $city, $addrdet, $emg, $blood, $bio,
                $created
            )
            ON CONFLICT(Id) DO UPDATE SET
                FullName = $name, PhoneNumber = $phone, Email = $email, PasswordHash = $pwd,
                IsGuest = $guest, HasInsurance = $ins, InsurancePolicyNumber = $pol, CompletedRidesCount = $rides,
                ProfilePhotoUrl = $photo, NationalId = $natid, BirthDate = $bdate, City = $city,
                AddressDetail = $addrdet, EmergencyContact = $emg, BloodGroup = $blood, Bio = $bio;";

        cmd.Parameters.AddWithValue("$id", c.Id.ToString());
        cmd.Parameters.AddWithValue("$name", c.FullName);
        cmd.Parameters.AddWithValue("$phone", c.PhoneNumber);
        cmd.Parameters.AddWithValue("$email", c.Email);
        cmd.Parameters.AddWithValue("$pwd", c.PasswordHash);
        cmd.Parameters.AddWithValue("$guest", c.IsGuest ? 1 : 0);
        cmd.Parameters.AddWithValue("$ins", c.HasInsuranceCoverage ? 1 : 0);
        cmd.Parameters.AddWithValue("$pol", (object?)c.InsurancePolicyNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$rides", c.CompletedRidesCount);
        BindPersonalParams(cmd, c);
        cmd.Parameters.AddWithValue("$created", c.CreatedAt.ToString("O"));
        cmd.ExecuteNonQuery();

        using var delCmd = conn.CreateCommand();
        delCmd.CommandText = "DELETE FROM CustomerVehicles WHERE CustomerId = $cid;";
        delCmd.Parameters.AddWithValue("$cid", c.Id.ToString());
        delCmd.ExecuteNonQuery();

        foreach (var v in c.RegisteredVehicles)
        {
            using var vCmd = conn.CreateCommand();
            vCmd.CommandText = @"
                INSERT INTO CustomerVehicles (Id, CustomerId, PlateNumber, BrandAndModel, VehicleType, Color)
                VALUES ($id, $cid, $plate, $brand, $vtype, $color);";
            vCmd.Parameters.AddWithValue("$id", v.Id.ToString());
            vCmd.Parameters.AddWithValue("$cid", c.Id.ToString());
            vCmd.Parameters.AddWithValue("$plate", v.PlateNumber);
            vCmd.Parameters.AddWithValue("$brand", v.BrandAndModel);
            vCmd.Parameters.AddWithValue("$vtype", (int)v.VehicleType);
            vCmd.Parameters.AddWithValue("$color", v.Color);
            vCmd.ExecuteNonQuery();
        }
    }

    public void DeleteCustomer(Guid customerId)
    {
        using var conn = OpenMainConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            DELETE FROM CustomerVehicles WHERE CustomerId = $id;
            DELETE FROM Users WHERE Id = $id AND UserType = 'Customer';";
        cmd.Parameters.AddWithValue("$id", customerId.ToString());
        cmd.ExecuteNonQuery();
    }

    public void UpsertAdmin(AdminUser a)
    {
        using var conn = OpenMainConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO Users (
                Id, UserType, FullName, PhoneNumber, Email, PasswordHash, AdminTitle,
                ProfilePhotoUrl, NationalId, BirthDate, City, AddressDetail, EmergencyContact, BloodGroup, Bio,
                CreatedAt
            ) VALUES (
                $id, 'Admin', $name, $phone, $email, $pwd, $title,
                $photo, $natid, $bdate, $city, $addrdet, $emg, $blood, $bio,
                $created
            )
            ON CONFLICT(Id) DO UPDATE SET
                FullName = $name, PhoneNumber = $phone, Email = $email, PasswordHash = $pwd, AdminTitle = $title,
                ProfilePhotoUrl = $photo, NationalId = $natid, BirthDate = $bdate, City = $city,
                AddressDetail = $addrdet, EmergencyContact = $emg, BloodGroup = $blood, Bio = $bio;";
        cmd.Parameters.AddWithValue("$id", a.Id.ToString());
        cmd.Parameters.AddWithValue("$name", a.FullName);
        cmd.Parameters.AddWithValue("$phone", a.PhoneNumber);
        cmd.Parameters.AddWithValue("$email", a.Email);
        cmd.Parameters.AddWithValue("$pwd", a.PasswordHash);
        cmd.Parameters.AddWithValue("$title", a.Title);
        BindPersonalParams(cmd, a);
        cmd.Parameters.AddWithValue("$created", a.CreatedAt.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void UpsertTowRequest(TowRequest r)
    {
        using var conn = OpenMainConnection();
        using var cmd = conn.CreateCommand();
        string timelineJson = JsonSerializer.Serialize(r.Timeline);

        cmd.CommandText = @"
            INSERT INTO TowRequests (
                Id, RequestCode, CustomerId, AssignedDriverId,
                CustomerVehiclePlate, CustomerVehicleModel, CustomerVehicleType,
                RequestedTruckCategory, BreakdownType, CustomerNotes,
                PickupLat, PickupLng, PickupAddress, PickupSelectionMode,
                DropoffLat, DropoffLng, DropoffAddress, DropoffSelectionMode,
                TowingDistanceKm, DriverApproachDistanceKm,
                EstimatedPrice, FinalPrice, AppliedPricingStrategy,
                PaymentMethod, IsPaid, PaymentTransactionId,
                Status, DriverRatingScore, DriverReviewComment, TimelineJson, CreatedAt
            ) VALUES (
                $id, $code, $cid, $did,
                $vplate, $vmodel, $vtype,
                $tcat, $btype, $notes,
                $plat, $plng, $paddr, $pmode,
                $dlat, $dlng, $daddr, $dmode,
                $dist, $appdist,
                $est, $fin, $strat,
                $paym, $paid, $paytx,
                $status, $rscore, $rcomm, $tjson, $created
            )
            ON CONFLICT(Id) DO UPDATE SET
                AssignedDriverId = $did,
                CustomerVehiclePlate = $vplate,
                CustomerVehicleModel = $vmodel,
                CustomerNotes = $notes,
                PickupAddress = $paddr,
                DropoffAddress = $daddr,
                DriverApproachDistanceKm = $appdist,
                EstimatedPrice = $est,
                FinalPrice = $fin,
                IsPaid = $paid,
                PaymentTransactionId = $paytx,
                Status = $status,
                DriverRatingScore = $rscore,
                DriverReviewComment = $rcomm,
                TimelineJson = $tjson;";

        cmd.Parameters.AddWithValue("$id", r.Id.ToString());
        cmd.Parameters.AddWithValue("$code", r.RequestCode);
        cmd.Parameters.AddWithValue("$cid", r.Customer.Id.ToString());
        cmd.Parameters.AddWithValue("$did", (object?)r.AssignedDriver?.Id.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$vplate", r.CustomerVehiclePlate);
        cmd.Parameters.AddWithValue("$vmodel", r.CustomerVehicleModel);
        cmd.Parameters.AddWithValue("$vtype", (int)r.CustomerVehicleType);
        cmd.Parameters.AddWithValue("$tcat", (int)r.RequestedTruckCategory);
        cmd.Parameters.AddWithValue("$btype", (int)r.BreakdownType);
        cmd.Parameters.AddWithValue("$notes", r.CustomerNotes);
        cmd.Parameters.AddWithValue("$plat", r.PickupLocation.Latitude);
        cmd.Parameters.AddWithValue("$plng", r.PickupLocation.Longitude);
        cmd.Parameters.AddWithValue("$paddr", r.PickupLocation.Address);
        cmd.Parameters.AddWithValue("$pmode", r.PickupSelectionMode);
        cmd.Parameters.AddWithValue("$dlat", r.DropoffLocation.Latitude);
        cmd.Parameters.AddWithValue("$dlng", r.DropoffLocation.Longitude);
        cmd.Parameters.AddWithValue("$daddr", r.DropoffLocation.Address);
        cmd.Parameters.AddWithValue("$dmode", r.DropoffSelectionMode);
        cmd.Parameters.AddWithValue("$dist", r.TowingDistanceKm);
        cmd.Parameters.AddWithValue("$appdist", (object?)r.DriverApproachDistanceKm ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$est", (double)r.EstimatedPrice);
        cmd.Parameters.AddWithValue("$fin", r.FinalPrice.HasValue ? (double)r.FinalPrice.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("$strat", r.AppliedPricingStrategy);
        cmd.Parameters.AddWithValue("$paym", (int)r.PaymentMethod);
        cmd.Parameters.AddWithValue("$paid", r.IsPaid ? 1 : 0);
        cmd.Parameters.AddWithValue("$paytx", (object?)r.PaymentTransactionId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$status", (int)r.Status);
        cmd.Parameters.AddWithValue("$rscore", (object?)r.DriverRatingScore ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$rcomm", (object?)r.DriverReviewComment ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$tjson", timelineJson);
        cmd.Parameters.AddWithValue("$created", r.CreatedAt.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void DeleteTowRequest(Guid requestId)
    {
        using var conn = OpenMainConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM TowRequests WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", requestId.ToString());
        cmd.ExecuteNonQuery();
    }

    // ==================== TÜM DURUMU YÜKLEME ====================

    public (List<Customer> Customers, List<Driver> Drivers, List<AdminUser> Admins, List<TowVehicle> Vehicles, List<TowRequest> Requests) LoadAllState()
    {
        var vehiclesDict = new Dictionary<Guid, TowVehicle>();
        var customers = new List<Customer>();
        var drivers = new List<Driver>();
        var admins = new List<AdminUser>();
        var requests = new List<TowRequest>();

        // 1. Sürücü veritabanından (drivers.db) TowVehicles ve Drivers yükle
        using (var drvConn = OpenDriversConnection())
        {
            using (var cmd = drvConn.CreateCommand())
            {
                cmd.CommandText = "SELECT Id, PlateNumber, BrandModel, Category, MaxTonnage, HasHydraulicWinch, BaseOpeningFare, PerKilometerRate FROM TowVehicles;";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    Guid id = Guid.Parse(reader.GetString(0));
                    string plate = reader.GetString(1);
                    string brand = reader.GetString(2);
                    var cat = (TowTruckCategory)reader.GetInt32(3);
                    double ton = reader.GetDouble(4);
                    bool winch = reader.GetInt32(5) == 1;
                    decimal baseFare = (decimal)reader.GetDouble(6);
                    decimal kmRate = (decimal)reader.GetDouble(7);
                    vehiclesDict[id] = TowVehicle.CreateFromCategory(cat, plate, brand, ton, id, winch, baseFare, kmRate);
                }
            }

            using (var cmd = drvConn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT Id, FullName, PhoneNumber, Email, PasswordHash, LicenseCode, AssignedTruckId,
                           IsOnDuty, IsAvailable, WalletBalance, CompletedJobsCount, RatingSum, RatingCount,
                           CurrentLat, CurrentLng, CurrentAddress, CreatedAt,
                           ProfilePhotoUrl, NationalId, BirthDate, City, AddressDetail, EmergencyContact, BloodGroup, Bio,
                           IbanNumber, ExperienceYears
                    FROM Drivers;";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    Guid id = Guid.Parse(r.GetString(0));
                    Guid tid = Guid.Parse(r.GetString(6));
                    if (!vehiclesDict.TryGetValue(tid, out var truck))
                    {
                        truck = new StandardFlatbedTruck("34 LA 000", "Yedek Kurtarıcı");
                        vehiclesDict[truck.Id] = truck;
                    }

                    var drv = new Driver(
                        fullName: r.GetString(1),
                        phoneNumber: r.GetString(2),
                        email: r.GetString(3),
                        passwordOrHash: r.GetString(4),
                        licenseCode: r.GetString(5),
                        assignedTruck: truck,
                        initialLocation: new GeoLocation(r.GetDouble(13), r.GetDouble(14), r.GetString(15)),
                        ratingSum: r.GetDouble(11),
                        ratingCount: r.GetInt32(12),
                        completedJobs: r.GetInt32(10),
                        initialBalance: (decimal)r.GetDouble(9),
                        isOnDuty: r.GetInt32(7) == 1,
                        isAvailable: r.GetInt32(8) == 1,
                        ibanNumber: r.IsDBNull(25) ? null : r.GetString(25),
                        experienceYears: r.IsDBNull(26) ? 5 : r.GetInt32(26),
                        isAlreadyHashed: true,
                        id: id,
                        createdAt: DateTime.Parse(r.GetString(16)));

                    drv.HydratePersonalProfile(
                        r.IsDBNull(17) ? null : r.GetString(17),
                        r.IsDBNull(18) ? null : r.GetString(18),
                        r.IsDBNull(19) ? null : r.GetString(19),
                        r.IsDBNull(20) ? null : r.GetString(20),
                        r.IsDBNull(21) ? null : r.GetString(21),
                        r.IsDBNull(22) ? null : r.GetString(22),
                        r.IsDBNull(23) ? null : r.GetString(23),
                        r.IsDBNull(24) ? null : r.GetString(24));

                    drivers.Add(drv);
                }
            }
        }

        // 2. Ana veritabanından (lineassist.db) Müşteriler, Adminler ve Çekici İstekleri yükle
        using (var mainConn = OpenMainConnection())
        {
            var custVehiclesLookup = new Dictionary<Guid, List<CustomerVehicle>>();
            using (var cmd = mainConn.CreateCommand())
            {
                cmd.CommandText = "SELECT Id, CustomerId, PlateNumber, BrandAndModel, VehicleType, Color FROM CustomerVehicles;";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    Guid vid = Guid.Parse(reader.GetString(0));
                    Guid cid = Guid.Parse(reader.GetString(1));
                    var cv = new CustomerVehicle(reader.GetString(2), reader.GetString(3), (CustomerVehicleType)reader.GetInt32(4), reader.GetString(5), vid);
                    if (!custVehiclesLookup.ContainsKey(cid)) custVehiclesLookup[cid] = new List<CustomerVehicle>();
                    custVehiclesLookup[cid].Add(cv);
                }
            }

            using (var cmd = mainConn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT Id, UserType, FullName, PhoneNumber, Email, PasswordHash, IsGuest, HasInsurance,
                           InsurancePolicyNumber, CompletedRidesCount, AdminTitle, CreatedAt,
                           ProfilePhotoUrl, NationalId, BirthDate, City, AddressDetail, EmergencyContact, BloodGroup, Bio
                    FROM Users;";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    Guid id = Guid.Parse(r.GetString(0));
                    string uType = r.GetString(1);
                    string name = r.GetString(2);
                    string phone = r.GetString(3);
                    string email = r.GetString(4);
                    string pwdHash = r.GetString(5);
                    DateTime created = DateTime.Parse(r.GetString(11));

                    string? photo = r.IsDBNull(12) ? null : r.GetString(12);
                    string? natId = r.IsDBNull(13) ? null : r.GetString(13);
                    string? bDate = r.IsDBNull(14) ? null : r.GetString(14);
                    string? city = r.IsDBNull(15) ? null : r.GetString(15);
                    string? addrDet = r.IsDBNull(16) ? null : r.GetString(16);
                    string? emg = r.IsDBNull(17) ? null : r.GetString(17);
                    string? blood = r.IsDBNull(18) ? null : r.GetString(18);
                    string? bio = r.IsDBNull(19) ? null : r.GetString(19);

                    if (uType == "Customer")
                    {
                        var cust = new Customer(
                            name, phone, email, pwdHash,
                            isGuest: r.GetInt32(6) == 1,
                            hasInsuranceCoverage: r.GetInt32(7) == 1,
                            policyNumber: r.IsDBNull(8) ? null : r.GetString(8),
                            completedRidesCount: r.GetInt32(9),
                            isAlreadyHashed: true, id: id, createdAt: created);
                        cust.HydratePersonalProfile(photo, natId, bDate, city, addrDet, emg, blood, bio);
                        if (custVehiclesLookup.TryGetValue(id, out var vlist))
                        {
                            foreach (var v in vlist) cust.AddVehicle(v);
                        }
                        customers.Add(cust);
                    }
                    else if (uType == "Admin")
                    {
                        string title = r.IsDBNull(10) ? "Sistem Yöneticisi" : r.GetString(10);
                        var adm = new AdminUser(name, phone, email, pwdHash, title, isAlreadyHashed: true, id: id, createdAt: created);
                        adm.HydratePersonalProfile(photo, natId, bDate, city, addrDet, emg, blood, bio);
                        admins.Add(adm);
                    }
                }
            }

            var custMap = customers.ToDictionary(c => c.Id);
            var drvMap = drivers.ToDictionary(d => d.Id);

            using (var cmd = mainConn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT Id, RequestCode, CustomerId, AssignedDriverId,
                           CustomerVehiclePlate, CustomerVehicleModel, CustomerVehicleType,
                           RequestedTruckCategory, BreakdownType, CustomerNotes,
                           PickupLat, PickupLng, PickupAddress, PickupSelectionMode,
                           DropoffLat, DropoffLng, DropoffAddress, DropoffSelectionMode,
                           DriverApproachDistanceKm, EstimatedPrice, FinalPrice, AppliedPricingStrategy,
                           PaymentMethod, IsPaid, PaymentTransactionId,
                           Status, DriverRatingScore, DriverReviewComment, TimelineJson, CreatedAt
                    FROM TowRequests
                    ORDER BY CreatedAt DESC;";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    Guid id = Guid.Parse(r.GetString(0));
                    string code = r.GetString(1);
                    Guid cid = Guid.Parse(r.GetString(2));
                    if (!custMap.TryGetValue(cid, out var customer)) continue;

                    Driver? driver = null;
                    if (!r.IsDBNull(3) && Guid.TryParse(r.GetString(3), out Guid did))
                        drvMap.TryGetValue(did, out driver);

                    var req = new TowRequest(
                        customer: customer,
                        customerVehiclePlate: r.GetString(4),
                        customerVehicleModel: r.GetString(5),
                        customerVehicleType: (CustomerVehicleType)r.GetInt32(6),
                        requestedTruckCategory: (TowTruckCategory)r.GetInt32(7),
                        breakdownType: (BreakdownType)r.GetInt32(8),
                        pickupLocation: new GeoLocation(r.GetDouble(10), r.GetDouble(11), r.GetString(12)),
                        dropoffLocation: new GeoLocation(r.GetDouble(14), r.GetDouble(15), r.GetString(16)),
                        estimatedPrice: (decimal)r.GetDouble(19),
                        appliedPricingStrategy: r.GetString(21),
                        paymentMethod: (PaymentMethodType)r.GetInt32(22),
                        pickupSelectionMode: r.GetString(13),
                        dropoffSelectionMode: r.GetString(17),
                        customerNotes: r.GetString(9),
                        id: id,
                        requestCode: code,
                        createdAt: DateTime.Parse(r.GetString(29)),
                        suppressInitialTimeline: true);

                    var timeline = JsonSerializer.Deserialize<List<TowTimelineEntry>>(r.GetString(28)) ?? new List<TowTimelineEntry>();
                    req.HydrateFromDatabase(
                        driver,
                        (TowRequestStatus)r.GetInt32(25),
                        r.IsDBNull(18) ? null : r.GetDouble(18),
                        r.IsDBNull(20) ? null : (decimal)r.GetDouble(20),
                        r.GetInt32(23) == 1,
                        r.IsDBNull(24) ? null : r.GetString(24),
                        r.IsDBNull(26) ? null : r.GetInt32(26),
                        r.IsDBNull(27) ? null : r.GetString(27),
                        timeline);
                    requests.Add(req);
                }
            }
        }

        return (customers, drivers, admins, vehiclesDict.Values.ToList(), requests);
    }

    public object GetRawDatabaseSnapshot()
    {
        var tables = new Dictionary<string, List<Dictionary<string, object?>>>();

        using (var drvConn = OpenDriversConnection())
        {
            tables["Drivers (drivers.db)"] = ReadMaskedTable(drvConn, "Drivers");
            tables["TowVehicles (drivers.db)"] = ReadMaskedTable(drvConn, "TowVehicles");
        }

        using (var mainConn = OpenMainConnection())
        {
            tables["Users (lineassist.db)"] = ReadMaskedTable(mainConn, "Users");
            tables["TowRequests (lineassist.db)"] = ReadMaskedTable(mainConn, "TowRequests");
            tables["CustomerVehicles (lineassist.db)"] = ReadMaskedTable(mainConn, "CustomerVehicles");
            tables["AuditLogs (lineassist.db)"] = ReadMaskedTable(mainConn, "AuditLogs");
            tables["AppSettings (lineassist.db)"] = ReadMaskedTable(mainConn, "AppSettings", maskValueCol: true);
        }

        var mainFi = new FileInfo(MainDatabasePath);
        var drvFi = new FileInfo(DriversDatabasePath);

        return new
        {
            databaseEngine = "SQLite 3 İkili Veritabanı Mimarisi (lineassist.db + drivers.db)",
            mainDbPath = MainDatabasePath,
            mainDbSizeKb = mainFi.Exists ? Math.Round(mainFi.Length / 1024.0, 2) : 0,
            driversDbPath = DriversDatabasePath,
            driversDbSizeKb = drvFi.Exists ? Math.Round(drvFi.Length / 1024.0, 2) : 0,
            tables
        };
    }

    private static List<Dictionary<string, object?>> ReadMaskedTable(SqliteConnection conn, string tbl, bool maskValueCol = false)
    {
        var rows = new List<Dictionary<string, object?>>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT * FROM {tbl} ORDER BY rowid DESC LIMIT 120;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var row = new Dictionary<string, object?>();
            for (int i = 0; i < reader.FieldCount; i++)
            {
                string colName = reader.GetName(i);
                if (colName == "PasswordHash")
                    row[colName] = "***SHA256_KORUMALI***";
                else if (maskValueCol && colName == "Value")
                {
                    string val = reader.IsDBNull(i) ? "" : reader.GetValue(i)?.ToString() ?? "";
                    row[colName] = val.Length > 8 ? $"{val[..6]}...{val[^4..]}" : (val.Length > 0 ? "***" : "");
                }
                else
                    row[colName] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }
            rows.Add(row);
        }
        return rows;
    }
}
