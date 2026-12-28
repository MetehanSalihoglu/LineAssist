using System.Collections.Concurrent;
using System.Security.Cryptography;
using LineAssist.Data;
using LineAssist.Domain.Entities;
using LineAssist.Domain.Enums;
using LineAssist.Domain.Interfaces;
using LineAssist.Domain.ValueObjects;
using LineAssist.Services.Notifications;
using LineAssist.Services.Payments;
using LineAssist.Services.Strategies;

namespace LineAssist.Services;

public record AuthSessionInfo(
    string Token,
    Guid UserId,
    string Role,
    string Email,
    string FullName,
    bool IsGuest,
    string? ProfilePhotoUrl,
    DateTime CreatedAt,
    DateTime ExpiresAt);

/// <summary>
/// LineAssist merkezi operasyon, güvenlik, denetim logu (AuditLog) ve sevkiyat servisi.
/// </summary>
public class LineAssistDispatchService
{
    public const string AppVersion = "1.1.2";
    public const string CorporateDomainUrl = "https://lineassist.com.tr";
    public const string CorporateDomainLabel = "lineassist.com.tr";
    public const string CorporateSupportPhone = "0545 660 25 59";
    public const string CorporateSupportTelHref = "+905456602559";
    public const string CorporateAdminEmail = "info@lineassist.com.tr";

    private readonly LineAssistSqliteRepository _repository;
    private readonly IConfiguration _configuration;
    private readonly InAppNotificationCenter _notificationCenter;

    private readonly List<Customer> _customers = new();
    private readonly List<Driver> _drivers = new();
    private readonly List<AdminUser> _admins = new();
    private readonly List<TowVehicle> _vehicles = new();
    private readonly List<TowRequest> _requests = new();

    private readonly ConcurrentDictionary<string, AuthSessionInfo> _sessions = new();
    private readonly ConcurrentDictionary<string, (int FailCount, DateTime? LockedUntil)> _loginAttempts = new();
    private readonly Dictionary<string, IPricingStrategy> _pricingStrategies;
    private readonly Dictionary<PaymentMethodType, IPaymentProcessor> _paymentProcessors;
    private readonly List<INotificationObserver> _observers = new();
    private readonly object _syncRoot = new();

    public LineAssistDispatchService(
        LineAssistSqliteRepository repository,
        IConfiguration configuration,
        InAppNotificationCenter notificationCenter)
    {
        _repository = repository;
        _configuration = configuration;
        _notificationCenter = notificationCenter;
        _observers.Add(_notificationCenter);

        _pricingStrategies = new Dictionary<string, IPricingStrategy>(StringComparer.OrdinalIgnoreCase)
        {
            ["standard"] = new StandardPricingStrategy(),
            ["express"] = new ExpressEmergencyPricingStrategy(),
            ["insurance"] = new InsuranceVIPPricingStrategy()
        };

        var processors = new IPaymentProcessor[]
        {
            new CreditCardPaymentProcessor(),
            new CashPaymentProcessor(),
            new InsurancePaymentProcessor()
        };
        _paymentProcessors = processors.ToDictionary(p => p.SupportedMethod);

        if (!_repository.HasAnySeedData())
        {
            SeedInitialDatabase();
        }
        else
        {
            ReloadFromDatabase();
            EnsureCorporateAdminEmail();
            EnsureRichTestOrdersSeeded();
        }
    }

    private void ReloadFromDatabase()
    {
        var loaded = _repository.LoadAllState();
        _customers.Clear();
        _customers.AddRange(loaded.Customers);

        _drivers.Clear();
        _drivers.AddRange(loaded.Drivers);

        _admins.Clear();
        _admins.AddRange(loaded.Admins);

        _vehicles.Clear();
        _vehicles.AddRange(loaded.Vehicles);

        _requests.Clear();
        _requests.AddRange(loaded.Requests);
    }

    private void EnsureCorporateAdminEmail()
    {
        lock (_syncRoot)
        {
            foreach (var adm in _admins)
            {
                if (!adm.Email.Equals(CorporateAdminEmail, StringComparison.OrdinalIgnoreCase))
                {
                    adm.EnsureCorporateEmail(CorporateAdminEmail);
                    _repository.UpsertAdmin(adm);
                }
            }
        }
    }

    private void WriteAudit(string actionType, string entityName, string entityId, string actorEmail, string summary, string details = "")
    {
        var entry = new AuditLogEntry(actionType, entityName, entityId, actorEmail, summary, details);
        _repository.InsertAuditLog(entry);
    }

    public IReadOnlyList<AuditLogEntry> GetAuditLogs(int limit = 200) => _repository.GetRecentAuditLogs(limit);

    // ==================== GOOGLE MAPS API KEY YÖNETİMİ ====================

    public string GetGoogleMapsApiKey()
    {
        string? envKey = Environment.GetEnvironmentVariable("GOOGLE_MAPS_API_KEY")
                         ?? _configuration["GoogleMaps:ApiKey"];
        if (!string.IsNullOrWhiteSpace(envKey))
            return envKey.Trim();

        return _repository.GetSetting("GOOGLE_MAPS_API_KEY") ?? string.Empty;
    }

    public void SaveGoogleMapsApiKey(string apiKey, string actorEmail)
    {
        _repository.SetSetting("GOOGLE_MAPS_API_KEY", (apiKey ?? string.Empty).Trim());
        WriteAudit("UPDATE", "AppSettings", "GOOGLE_MAPS_API_KEY", actorEmail, "Google Maps API anahtarı güncellendi.");
    }

    // ==================== GÜVENLİK & OTURUM YÖNETİMİ ====================

    private void CheckBruteForceLock(string attemptKey)
    {
        if (_loginAttempts.TryGetValue(attemptKey, out var state) && state.LockedUntil.HasValue)
        {
            if (DateTime.Now < state.LockedUntil.Value)
            {
                int sec = Math.Max(1, (int)(state.LockedUntil.Value - DateTime.Now).TotalSeconds);
                throw new UnauthorizedAccessException($"Çok fazla hatalı giriş denemesi. Güvenlik kilidi nedeniyle {sec} saniye sonra tekrar deneyin.");
            }
            _loginAttempts.TryRemove(attemptKey, out _);
        }
    }

    private void RecordFailedLogin(string attemptKey, string targetRole, string identifier)
    {
        var updated = _loginAttempts.AddOrUpdate(
            attemptKey,
            _ => (1, null),
            (_, prev) =>
            {
                int nextCount = prev.FailCount + 1;
                DateTime? lockUntil = nextCount >= 5 ? DateTime.Now.AddMinutes(3) : null;
                return (nextCount, lockUntil);
            });

        if (updated.FailCount >= 5)
        {
            WriteAudit("SECURITY", targetRole, identifier, identifier,
                $"5 ardışık hatalı giriş denemesi sonucu 3 dakikalık güvenlik kilidi uygulandı ({targetRole}).");
        }
    }

    private void ClearFailedLogin(string attemptKey) => _loginAttempts.TryRemove(attemptKey, out _);

    public AuthSessionInfo? ValidateSession(string? token, string? requiredRole = null)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        if (!_sessions.TryGetValue(token, out var session)) return null;

        if (DateTime.Now > session.ExpiresAt)
        {
            _sessions.TryRemove(token, out _);
            return null;
        }

        if (requiredRole != null && !string.Equals(session.Role, requiredRole, StringComparison.OrdinalIgnoreCase))
            return null;

        return session;
    }

    public void Logout(string? token)
    {
        if (!string.IsNullOrWhiteSpace(token))
            _sessions.TryRemove(token, out _);
    }

    public (AuthSessionInfo Session, Customer Customer) LoginAsGuestCustomer(string fullName, string phoneNumber)
    {
        lock (_syncRoot)
        {
            string cleanName = string.IsNullOrWhiteSpace(fullName) ? "Misafir Müşteri" : fullName.Trim();
            string cleanPhone = string.IsNullOrWhiteSpace(phoneNumber) ? "Belirtilmedi" : phoneNumber.Trim();
            string guestEmail = $"misafir.{Guid.NewGuid():N}@guest.lineassist.com.tr";

            var guest = new Customer(cleanName, cleanPhone, guestEmail, passwordOrHash: "", isGuest: true);
            _customers.Insert(0, guest);
            _repository.UpsertCustomer(guest);

            WriteAudit("CREATE", "Customer (Misafir)", guest.Id.ToString(), guest.PhoneNumber,
                $"Misafir müşteri oturumu açıldı: {guest.FullName} ({guest.PhoneNumber})");

            var session = CreateSession(guest.Id, "Customer", guest.Email, guest.FullName, isGuest: true, guest.ProfilePhotoUrl);
            return (session, guest);
        }
    }

    public (AuthSessionInfo Session, Customer Customer) RegisterCustomer(
        string fullName, string phoneNumber, string email, string password,
        string? vehiclePlate, string? vehicleModel, CustomerVehicleType vehicleType)
    {
        lock (_syncRoot)
        {
            string cleanEmail = email.Trim().ToLowerInvariant();
            EnsureEmailUnique(cleanEmail, null);

            if (string.IsNullOrWhiteSpace(password) || password.Length < 4)
                throw new ArgumentException("Şifre en az 4 karakter olmalıdır.");

            var customer = new Customer(fullName, phoneNumber, cleanEmail, password, isGuest: false);
            if (!string.IsNullOrWhiteSpace(vehiclePlate))
            {
                customer.AddVehicle(new CustomerVehicle(
                    vehiclePlate.Trim(),
                    string.IsNullOrWhiteSpace(vehicleModel) ? "Binek Otomobil" : vehicleModel.Trim(),
                    vehicleType,
                    "Belirtilmedi"));
            }

            _customers.Insert(0, customer);
            _repository.UpsertCustomer(customer);

            WriteAudit("CREATE", "Customer", customer.Id.ToString(), customer.Email,
                $"Yeni müşteri kaydı oluşturuldu: {customer.FullName} ({customer.Email})");

            var session = CreateSession(customer.Id, "Customer", customer.Email, customer.FullName, isGuest: false, customer.ProfilePhotoUrl);
            return (session, customer);
        }
    }

    public (AuthSessionInfo Session, Customer Customer) LoginCustomer(string emailOrPhone, string password)
    {
        string key = emailOrPhone.Trim().ToLowerInvariant();
        string lockKey = $"cust:{key}";
        CheckBruteForceLock(lockKey);

        lock (_syncRoot)
        {
            var customer = _customers.FirstOrDefault(c =>
                !c.IsGuest &&
                (c.Email.Equals(key, StringComparison.OrdinalIgnoreCase) ||
                 NormalizePhone(c.PhoneNumber) == NormalizePhone(key)));

            if (customer == null || !customer.VerifyPassword(password))
            {
                RecordFailedLogin(lockKey, "Customer", key);
                throw new UnauthorizedAccessException("E-posta/telefon veya şifre hatalı.");
            }

            ClearFailedLogin(lockKey);
            var session = CreateSession(customer.Id, "Customer", customer.Email, customer.FullName, isGuest: false, customer.ProfilePhotoUrl);
            return (session, customer);
        }
    }

    public (AuthSessionInfo Session, Driver Driver) LoginDriver(string identifier, string password)
    {
        string key = identifier.Trim().ToLowerInvariant();
        string lockKey = $"drv:{key}";
        CheckBruteForceLock(lockKey);

        lock (_syncRoot)
        {
            string plateKey = identifier.Trim().Replace(" ", "").ToUpperInvariant();
            var driver = _drivers.FirstOrDefault(d =>
                d.Email.Equals(key, StringComparison.OrdinalIgnoreCase) ||
                NormalizePhone(d.PhoneNumber) == NormalizePhone(key) ||
                d.AssignedTruck.PlateNumber.Replace(" ", "") == plateKey);

            if (driver == null || !driver.VerifyPassword(password))
            {
                RecordFailedLogin(lockKey, "Driver", key);
                throw new UnauthorizedAccessException("Sürücü bilgileri veya şifre hatalı. Çekici paneli için kayıtlı sürücü girişi zorunludur.");
            }

            ClearFailedLogin(lockKey);
            WriteAudit("AUTH", "Driver", driver.Id.ToString(), driver.Email, $"Sürücü girişi yapıldı: {driver.FullName} ({driver.AssignedTruck.PlateNumber})");
            var session = CreateSession(driver.Id, "Driver", driver.Email, driver.FullName, isGuest: false, driver.ProfilePhotoUrl);
            return (session, driver);
        }
    }

    public (AuthSessionInfo Session, AdminUser Admin) LoginAdmin(string email, string password)
    {
        string key = email.Trim().ToLowerInvariant();
        string lockKey = $"adm:{key}";
        CheckBruteForceLock(lockKey);

        lock (_syncRoot)
        {
            var admin = _admins.FirstOrDefault(a => a.Email.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (admin == null || !admin.VerifyPassword(password))
            {
                RecordFailedLogin(lockKey, "Admin", key);
                WriteAudit("SECURITY", "Admin", key, key, $"Başarısız yönetici giriş denemesi ({key}).");
                throw new UnauthorizedAccessException("Yönetici kimlik bilgileri hatalı.");
            }

            ClearFailedLogin(lockKey);
            WriteAudit("AUTH", "Admin", admin.Id.ToString(), admin.Email, $"Site yöneticisi oturum açtı ({admin.Email}).");
            var session = CreateSession(admin.Id, "Admin", admin.Email, admin.FullName, isGuest: false, admin.ProfilePhotoUrl);
            return (session, admin);
        }
    }

    private AuthSessionInfo CreateSession(Guid userId, string role, string email, string fullName, bool isGuest, string? profilePhotoUrl)
    {
        // Kriptografik olarak güvenli 256-bit oturum belirteci
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var now = DateTime.Now;
        var info = new AuthSessionInfo(token, userId, role, email, fullName, isGuest, profilePhotoUrl, now, now.AddHours(12));
        _sessions[token] = info;
        return info;
    }

    private void RefreshUserSessions(Guid userId, string email, string fullName, bool isGuest, string? profilePhotoUrl)
    {
        foreach (var kv in _sessions.ToArray())
        {
            if (kv.Value.UserId == userId)
            {
                _sessions[kv.Key] = kv.Value with
                {
                    Email = email,
                    FullName = fullName,
                    IsGuest = isGuest,
                    ProfilePhotoUrl = profilePhotoUrl
                };
            }
        }
    }

    private void InvalidateSessionsForUser(Guid userId)
    {
        foreach (var kv in _sessions.ToArray())
        {
            if (kv.Value.UserId == userId)
                _sessions.TryRemove(kv.Key, out _);
        }
    }

    private void EnsureEmailUnique(string cleanEmail, Guid? ignoreUserId)
    {
        bool exists = _customers.Any(c => c.Id != ignoreUserId && c.Email.Equals(cleanEmail, StringComparison.OrdinalIgnoreCase))
                      || _drivers.Any(d => d.Id != ignoreUserId && d.Email.Equals(cleanEmail, StringComparison.OrdinalIgnoreCase))
                      || _admins.Any(a => a.Id != ignoreUserId && a.Email.Equals(cleanEmail, StringComparison.OrdinalIgnoreCase));
        if (exists)
            throw new InvalidOperationException("Bu e-posta adresi sistemde başka bir kullanıcı tarafından kullanılıyor.");
    }

    private static string NormalizePhone(string p) => new string(p.Where(char.IsDigit).ToArray());

    // ==================== KULLANICI & SÜRÜCÜ PROFİL YÖNETİMİ ====================

    public User GetRequiredUser(Guid userId, string role)
    {
        lock (_syncRoot)
        {
            return role switch
            {
                "Customer" => _customers.FirstOrDefault(c => c.Id == userId) as User ?? throw new KeyNotFoundException("Müşteri bulunamadı."),
                "Driver" => _drivers.FirstOrDefault(d => d.Id == userId) as User ?? throw new KeyNotFoundException("Sürücü bulunamadı."),
                "Admin" => _admins.FirstOrDefault(a => a.Id == userId) as User ?? throw new KeyNotFoundException("Yönetici bulunamadı."),
                _ => throw new InvalidOperationException("Geçersiz kullanıcı rolü.")
            };
        }
    }

    public User UpdateUserProfile(Guid userId, string role, UpdateProfileInput input)
    {
        lock (_syncRoot)
        {
            User user = GetRequiredUser(userId, role);

            if (!string.IsNullOrWhiteSpace(input.Email))
            {
                string cleanEmail = input.Email.Trim().ToLowerInvariant();
                if (!cleanEmail.EndsWith("@guest.lineassist.com.tr", StringComparison.OrdinalIgnoreCase) &&
                    !cleanEmail.EndsWith("@guest.lineassist.local", StringComparison.OrdinalIgnoreCase))
                    EnsureEmailUnique(cleanEmail, userId);
            }

            user.UpdatePersonalProfile(
                input.FullName, input.PhoneNumber, input.Email, input.NationalId,
                input.BirthDate, input.City, input.AddressDetail, input.EmergencyContact,
                input.BloodGroup, input.Bio);

            if (user is Customer customer)
            {
                if (customer.IsGuest && !string.IsNullOrWhiteSpace(input.Email) && !string.IsNullOrWhiteSpace(input.NewPassword))
                {
                    string cleanEmail = input.Email.Trim().ToLowerInvariant();
                    EnsureEmailUnique(cleanEmail, customer.Id);
                    customer.UpgradeGuestToRegistered(cleanEmail, input.NewPassword);
                }
                customer.UpdateInsuranceDetails(input.HasInsuranceCoverage, input.InsurancePolicyNumber);
                _repository.UpsertCustomer(customer);
                RefreshUserSessions(customer.Id, customer.Email, customer.FullName, customer.IsGuest, customer.ProfilePhotoUrl);
            }
            else if (user is Driver driver)
            {
                if (!string.IsNullOrWhiteSpace(input.TruckPlate))
                {
                    string desiredPlate = input.TruckPlate.Trim().ToUpperInvariant();
                    bool plateTaken = _vehicles.Any(v => v.Id != driver.AssignedTruck.Id && v.PlateNumber == desiredPlate);
                    if (plateTaken)
                        throw new InvalidOperationException("Bu çekici plakası başka bir araca tanımlı.");
                }

                driver.UpdateDriverProfessionalDetails(
                    input.LicenseCode ?? driver.LicenseCode,
                    input.IbanNumber,
                    input.ExperienceYears ?? driver.ExperienceYears,
                    input.TruckPlate,
                    input.TruckBrandModel);

                _repository.UpsertDriver(driver);
                RefreshUserSessions(driver.Id, driver.Email, driver.FullName, false, driver.ProfilePhotoUrl);
            }
            else if (user is AdminUser admin)
            {
                if (!string.IsNullOrWhiteSpace(input.AdminTitle))
                    admin.UpdateAdminTitle(input.AdminTitle);
                _repository.UpsertAdmin(admin);
                RefreshUserSessions(admin.Id, admin.Email, admin.FullName, false, admin.ProfilePhotoUrl);
            }

            WriteAudit("UPDATE", role, user.Id.ToString(), user.Email, $"Kullanıcı kendi profil bilgilerini güncelledi: {user.FullName}");
            return user;
        }
    }

    public User UpdateUserPhoto(Guid userId, string role, string? photoUrl)
    {
        lock (_syncRoot)
        {
            User user = GetRequiredUser(userId, role);
            user.UpdateProfilePhoto(photoUrl);

            if (user is Customer c)
            {
                _repository.UpsertCustomer(c);
                RefreshUserSessions(c.Id, c.Email, c.FullName, c.IsGuest, c.ProfilePhotoUrl);
            }
            else if (user is Driver d)
            {
                _repository.UpsertDriver(d);
                RefreshUserSessions(d.Id, d.Email, d.FullName, false, d.ProfilePhotoUrl);
            }
            else if (user is AdminUser a)
            {
                _repository.UpsertAdmin(a);
                RefreshUserSessions(a.Id, a.Email, a.FullName, false, a.ProfilePhotoUrl);
            }

            WriteAudit("UPDATE", role, user.Id.ToString(), user.Email,
                photoUrl == null ? "Profil fotoğrafı kaldırıldı." : "Profil fotoğrafı güncellendi.");
            return user;
        }
    }

    public void ChangeUserPassword(Guid userId, string role, string currentPassword, string newPassword)
    {
        lock (_syncRoot)
        {
            User user = GetRequiredUser(userId, role);
            bool bypass = user is Customer { IsGuest: true };
            user.ChangePassword(currentPassword, newPassword, bypass);

            if (user is Customer c) _repository.UpsertCustomer(c);
            else if (user is Driver d) _repository.UpsertDriver(d);
            else if (user is AdminUser a) _repository.UpsertAdmin(a);

            WriteAudit("SECURITY", role, user.Id.ToString(), user.Email, $"Kullanıcı şifresini güncelledi: {user.FullName}");
        }
    }

    public Customer AddCustomerVehicle(Guid customerId, string plate, string brandModel, CustomerVehicleType vehicleType, string color)
    {
        lock (_syncRoot)
        {
            var customer = _customers.FirstOrDefault(c => c.Id == customerId) ?? throw new KeyNotFoundException("Müşteri bulunamadı.");
            if (string.IsNullOrWhiteSpace(plate) || string.IsNullOrWhiteSpace(brandModel))
                throw new ArgumentException("Araç plakası ve marka/model bilgisi zorunludur.");

            var v = new CustomerVehicle(plate, brandModel, vehicleType, color);
            customer.AddVehicle(v);
            _repository.UpsertCustomer(customer);
            WriteAudit("CREATE", "CustomerVehicle", v.Id.ToString(), customer.Email, $"Müşteri yeni araç ekledi: {v.PlateNumber} ({v.BrandAndModel})");
            return customer;
        }
    }

    public Customer RemoveCustomerVehicle(Guid customerId, Guid vehicleId)
    {
        lock (_syncRoot)
        {
            var customer = _customers.FirstOrDefault(c => c.Id == customerId) ?? throw new KeyNotFoundException("Müşteri bulunamadı.");
            var target = customer.RegisteredVehicles.FirstOrDefault(x => x.Id == vehicleId);
            customer.RemoveVehicle(vehicleId);
            _repository.UpsertCustomer(customer);
            if (target != null)
                WriteAudit("DELETE", "CustomerVehicle", vehicleId.ToString(), customer.Email, $"Müşteri kayıtlı aracını sildi: {target.PlateNumber}");
            return customer;
        }
    }

    // ==================== VERİ SORGULAMA ====================

    public Customer? GetCustomerById(Guid id) { lock (_syncRoot) return _customers.FirstOrDefault(c => c.Id == id); }
    public Driver? GetDriverById(Guid id) { lock (_syncRoot) return _drivers.FirstOrDefault(d => d.Id == id); }
    public AdminUser? GetAdminById(Guid id) { lock (_syncRoot) return _admins.FirstOrDefault(a => a.Id == id); }
    public IReadOnlyList<Customer> GetAllCustomers() { lock (_syncRoot) return _customers.ToList(); }
    public IReadOnlyList<Driver> GetAllDrivers() { lock (_syncRoot) return _drivers.ToList(); }
    public IReadOnlyList<TowVehicle> GetAllVehicles() { lock (_syncRoot) return _vehicles.ToList(); }
    public IReadOnlyList<TowRequest> GetAllRequests() { lock (_syncRoot) return _requests.OrderByDescending(r => r.CreatedAt).ToList(); }
    public IReadOnlyList<TowRequest> GetCustomerRequests(Guid customerId) { lock (_syncRoot) return _requests.Where(r => r.Customer.Id == customerId).OrderByDescending(r => r.CreatedAt).ToList(); }
    public IReadOnlyList<NotificationLogItem> GetNotifications() => _notificationCenter.GetRecentNotifications(25);
    public object GetRawDatabaseSnapshot() => _repository.GetRawDatabaseSnapshot();

    // ==================== ADMIN TAM CRUD (EKLEME / ELLE DÜZENLEME / SİLME) & LOGLAMA ====================

    public TowVehicle CreateTowVehicleByAdmin(AdminVehicleInput input, string actorEmail)
    {
        lock (_syncRoot)
        {
            string cleanPlate = input.PlateNumber.Trim().ToUpperInvariant();
            if (_vehicles.Any(v => v.PlateNumber == cleanPlate))
                throw new InvalidOperationException("Bu çekici plakası zaten envanterde kayıtlı.");

            var truck = TowVehicle.CreateFromCategory(
                input.Category,
                cleanPlate,
                input.BrandModel,
                input.MaxTonnage,
                hasHydraulicWinch: input.HasHydraulicWinch,
                customBaseFare: input.BaseOpeningFare,
                customPerKmRate: input.PerKilometerRate);

            _vehicles.Add(truck);
            _repository.UpsertTowVehicle(truck);

            WriteAudit("CREATE", "TowVehicle", truck.Id.ToString(), actorEmail,
                $"Envantere yeni çekici aracı eklendi: {truck.PlateNumber} ({truck.BrandModel})",
                $"Kategori: {truck.CategoryDisplayName}, Tonaj: {truck.MaxTonnage}t, Açılış: {truck.BaseOpeningFare}₺, Km: {truck.PerKilometerRate}₺");
            return truck;
        }
    }

    public TowVehicle UpdateTowVehicleByAdmin(Guid vehicleId, AdminVehicleInput input, string actorEmail)
    {
        lock (_syncRoot)
        {
            int idx = _vehicles.FindIndex(v => v.Id == vehicleId);
            if (idx < 0) throw new KeyNotFoundException("Çekici aracı bulunamadı.");

            string cleanPlate = input.PlateNumber.Trim().ToUpperInvariant();
            if (_vehicles.Any(v => v.Id != vehicleId && v.PlateNumber == cleanPlate))
                throw new InvalidOperationException("Bu plaka başka bir çekici aracında kullanılıyor.");

            var existing = _vehicles[idx];
            TowVehicle updatedVehicle;

            if (existing.Category != input.Category)
            {
                updatedVehicle = TowVehicle.CreateFromCategory(
                    input.Category, cleanPlate, input.BrandModel, input.MaxTonnage,
                    id: existing.Id, hasHydraulicWinch: input.HasHydraulicWinch,
                    customBaseFare: input.BaseOpeningFare, customPerKmRate: input.PerKilometerRate);
            }
            else
            {
                existing.UpdateSpecifications(cleanPlate, input.BrandModel, input.MaxTonnage, input.HasHydraulicWinch, input.BaseOpeningFare, input.PerKilometerRate);
                updatedVehicle = existing;
            }

            _vehicles[idx] = updatedVehicle;
            _repository.UpsertTowVehicle(updatedVehicle);

            // Bu aracı kullanan sürücü varsa referansını da güncelle
            foreach (var drv in _drivers.Where(d => d.AssignedTruck.Id == vehicleId))
            {
                drv.AdminUpdateDriverRecord(drv.FullName, drv.PhoneNumber, drv.Email, drv.LicenseCode, drv.IbanNumber,
                    drv.ExperienceYears, drv.WalletBalance, drv.IsOnDuty, drv.IsAvailable, updatedVehicle);
                _repository.UpsertDriver(drv);
            }

            WriteAudit("UPDATE", "TowVehicle", updatedVehicle.Id.ToString(), actorEmail,
                $"Çekici envanter bilgisi düzenlendi: {updatedVehicle.PlateNumber} ({updatedVehicle.BrandModel})",
                $"Yeni Tonaj: {updatedVehicle.MaxTonnage}t, Açılış: {updatedVehicle.BaseOpeningFare}₺, Km: {updatedVehicle.PerKilometerRate}₺, Vinç: {updatedVehicle.HasHydraulicWinch}");
            return updatedVehicle;
        }
    }

    public void DeleteTowVehicleByAdmin(Guid vehicleId, string actorEmail)
    {
        lock (_syncRoot)
        {
            var vehicle = _vehicles.FirstOrDefault(v => v.Id == vehicleId)
                ?? throw new KeyNotFoundException("Silinecek çekici aracı bulunamadı.");

            var assignedDriver = _drivers.FirstOrDefault(d => d.AssignedTruck.Id == vehicleId);
            if (assignedDriver != null)
                throw new InvalidOperationException($"Bu çekici ({vehicle.PlateNumber}) şu anda {assignedDriver.FullName} adlı sürücüye zimmetlidir. Önce sürücüyü silin veya başka bir çekici atayın.");

            _vehicles.Remove(vehicle);
            _repository.DeleteTowVehicle(vehicleId);

            WriteAudit("DELETE", "TowVehicle", vehicleId.ToString(), actorEmail,
                $"Çekici aracı envanterden kaldırıldı: {vehicle.PlateNumber} ({vehicle.BrandModel})");
        }
    }

    public Driver RegisterDriverByAdmin(AdminCreateDriverInput input, string actorEmail)
    {
        lock (_syncRoot)
        {
            string cleanEmail = input.Email.Trim().ToLowerInvariant();
            EnsureEmailUnique(cleanEmail, null);

            TowVehicle truck;
            if (input.ExistingVehicleId.HasValue && input.ExistingVehicleId.Value != Guid.Empty)
            {
                truck = _vehicles.FirstOrDefault(v => v.Id == input.ExistingVehicleId.Value)
                    ?? throw new KeyNotFoundException("Seçilen çekici aracı bulunamadı.");
            }
            else
            {
                string cleanPlate = input.TruckPlate.Trim().ToUpperInvariant();
                if (_vehicles.Any(v => v.PlateNumber == cleanPlate))
                    throw new InvalidOperationException("Bu çekici plakası zaten filoda kayıtlı.");

                truck = TowVehicle.CreateFromCategory(input.TruckCategory, cleanPlate, input.TruckBrandModel.Trim(), input.MaxTonnage);
                _vehicles.Add(truck);
            }

            var loc = new GeoLocation(input.InitialLat, input.InitialLng,
                string.IsNullOrWhiteSpace(input.InitialAddress) ? "İstanbul Operasyon Bölgesi" : input.InitialAddress);

            var driver = new Driver(
                fullName: input.FullName,
                phoneNumber: input.PhoneNumber,
                email: cleanEmail,
                passwordOrHash: input.Password,
                licenseCode: string.IsNullOrWhiteSpace(input.LicenseCode) ? "SRC-4 / E Sınıfı" : input.LicenseCode,
                assignedTruck: truck,
                initialLocation: loc,
                completedJobs: 0,
                initialBalance: 0m);

            _drivers.Add(driver);
            _repository.UpsertDriver(driver);

            WriteAudit("CREATE", "Driver", driver.Id.ToString(), actorEmail,
                $"Yeni çekici sürücüsü eklendi: {driver.FullName} ({driver.Email})",
                $"Zimmetli Çekici: {truck.PlateNumber} - {truck.BrandModel}");

            return driver;
        }
    }

    public Driver UpdateDriverByAdmin(Guid driverId, AdminUpdateDriverInput input, string actorEmail)
    {
        lock (_syncRoot)
        {
            var driver = _drivers.FirstOrDefault(d => d.Id == driverId)
                ?? throw new KeyNotFoundException("Sürücü bulunamadı.");

            string cleanEmail = input.Email.Trim().ToLowerInvariant();
            EnsureEmailUnique(cleanEmail, driverId);

            TowVehicle targetTruck = driver.AssignedTruck;
            if (input.AssignedVehicleId.HasValue && input.AssignedVehicleId.Value != driver.AssignedTruck.Id)
            {
                targetTruck = _vehicles.FirstOrDefault(v => v.Id == input.AssignedVehicleId.Value)
                    ?? throw new KeyNotFoundException("Atanmak istenen çekici aracı bulunamadı.");
            }

            driver.AdminUpdateDriverRecord(
                input.FullName,
                input.PhoneNumber,
                cleanEmail,
                input.LicenseCode,
                input.IbanNumber,
                input.ExperienceYears,
                input.WalletBalance,
                input.IsOnDuty,
                input.IsAvailable,
                targetTruck,
                input.NewPassword);

            if (!string.IsNullOrWhiteSpace(input.CurrentAddress))
            {
                driver.UpdateLocation(new GeoLocation(driver.CurrentLocation.Latitude, driver.CurrentLocation.Longitude, input.CurrentAddress));
            }

            _repository.UpsertDriver(driver);
            RefreshUserSessions(driver.Id, driver.Email, driver.FullName, false, driver.ProfilePhotoUrl);

            WriteAudit("UPDATE", "Driver", driver.Id.ToString(), actorEmail,
                $"Sürücü bilgileri düzenlendi: {driver.FullName} ({driver.Email})",
                $"Plaka: {driver.AssignedTruck.PlateNumber}, Cüzdan: {driver.WalletBalance}₺, Mesai: {driver.IsOnDuty}");
            return driver;
        }
    }

    public void DeleteDriverByAdmin(Guid driverId, bool alsoDeleteTruck, string actorEmail)
    {
        lock (_syncRoot)
        {
            var driver = _drivers.FirstOrDefault(d => d.Id == driverId)
                ?? throw new KeyNotFoundException("Silinecek sürücü bulunamadı.");

            bool hasActive = _requests.Any(r =>
                r.AssignedDriver?.Id == driverId &&
                r.Status is not (TowRequestStatus.Completed or TowRequestStatus.Cancelled));
            if (hasActive)
                throw new InvalidOperationException("Üzerinde aktif devam eden çekici operasyonu bulunan sürücü silinemez. Önce görevi tamamlayın veya iptal edin.");

            var truck = driver.AssignedTruck;
            _drivers.Remove(driver);
            _repository.DeleteDriver(driverId);
            InvalidateSessionsForUser(driverId);

            string extra = "";
            if (alsoDeleteTruck && !_drivers.Any(d => d.AssignedTruck.Id == truck.Id))
            {
                _vehicles.RemoveAll(v => v.Id == truck.Id);
                _repository.DeleteTowVehicle(truck.Id);
                extra = $" ve zimmetli çekici aracı ({truck.PlateNumber}) envanterden kaldırıldı";
            }

            WriteAudit("DELETE", "Driver", driverId.ToString(), actorEmail,
                $"Sürücü sistemden kaldırıldı: {driver.FullName} ({driver.Email}){extra}.");
        }
    }

    public Customer UpdateCustomerByAdmin(Guid customerId, AdminUpdateCustomerInput input, string actorEmail)
    {
        lock (_syncRoot)
        {
            var customer = _customers.FirstOrDefault(c => c.Id == customerId)
                ?? throw new KeyNotFoundException("Müşteri bulunamadı.");

            if (!string.IsNullOrWhiteSpace(input.Email) && !customer.IsGuest)
                EnsureEmailUnique(input.Email.Trim().ToLowerInvariant(), customerId);

            customer.AdminUpdateCustomerRecord(
                input.FullName,
                input.PhoneNumber,
                input.Email,
                input.HasInsuranceCoverage,
                input.InsurancePolicyNumber,
                input.City,
                input.NationalId);

            _repository.UpsertCustomer(customer);
            WriteAudit("UPDATE", "Customer", customer.Id.ToString(), actorEmail,
                $"Müşteri kaydı düzenlendi: {customer.FullName} ({customer.PhoneNumber})");
            return customer;
        }
    }

    public void DeleteCustomerByAdmin(Guid customerId, string actorEmail)
    {
        lock (_syncRoot)
        {
            var customer = _customers.FirstOrDefault(c => c.Id == customerId)
                ?? throw new KeyNotFoundException("Müşteri bulunamadı.");

            _requests.RemoveAll(r => r.Customer.Id == customerId);
            _customers.Remove(customer);
            _repository.DeleteCustomer(customerId);
            InvalidateSessionsForUser(customerId);

            WriteAudit("DELETE", "Customer", customerId.ToString(), actorEmail,
                $"Müşteri kaydı silindi: {customer.FullName} ({customer.PhoneNumber})");
        }
    }

    public TowRequest UpdateRequestByAdmin(Guid requestId, AdminUpdateRequestInput input, string actorEmail)
    {
        lock (_syncRoot)
        {
            var req = GetRequiredRequest(requestId);
            req.AdminUpdateRequestRecord(
                input.CustomerVehiclePlate,
                input.CustomerVehicleModel,
                input.PickupAddress,
                input.DropoffAddress,
                input.EstimatedPrice,
                input.FinalPrice,
                input.Status,
                input.CustomerNotes ?? "");

            _repository.UpsertTowRequest(req);
            WriteAudit("UPDATE", "TowRequest", req.RequestCode, actorEmail,
                $"Çekici talebi ({req.RequestCode}) yönetici tarafından düzenlendi. Durum: {req.Status}, Tutar: {req.EstimatedPrice}₺");
            return req;
        }
    }

    public void DeleteRequestByAdmin(Guid requestId, string actorEmail)
    {
        lock (_syncRoot)
        {
            var req = GetRequiredRequest(requestId);
            if (req.AssignedDriver != null && req.Status is not (TowRequestStatus.Completed or TowRequestStatus.Cancelled))
            {
                req.AssignedDriver.ReleaseFromCancelledJob();
                _repository.UpsertDriver(req.AssignedDriver);
            }

            _requests.Remove(req);
            _repository.DeleteTowRequest(requestId);
            WriteAudit("DELETE", "TowRequest", req.RequestCode, actorEmail,
                $"Çekici talebi ({req.RequestCode} - {req.CustomerVehiclePlate}) sistemden kaldırıldı.");
        }
    }

    // ==================== FİYATLANDIRMA, GOOGLE MAPS CANLI ETA & DİREKT TELEFON ÇAĞRISI ====================

    public PriceQuoteResult CalculateQuote(
        double pickupLat, double pickupLng,
        double dropoffLat, double dropoffLng,
        double? googleRouteDistanceKm,
        TowTruckCategory truckCategory,
        BreakdownType breakdownType,
        bool isExpress,
        bool useInsuranceTariff,
        bool isNightTariff)
    {
        var pickup = new GeoLocation(pickupLat, pickupLng);
        var dropoff = new GeoLocation(dropoffLat, dropoffLng);

        // Google Maps Routes API'den gerçek karayolu km geldiyse onu kullan, yoksa Haversine
        double distanceKm = (googleRouteDistanceKm.HasValue && googleRouteDistanceKm.Value > 0.1)
            ? Math.Round(googleRouteDistanceKm.Value, 2)
            : pickup.CalculateRoadDistanceKm(dropoff);

        Driver? nearestDriver;
        TowVehicle pricingVehicle;
        lock (_syncRoot)
        {
            nearestDriver = FindNearestCompatibleDriver(pickup, truckCategory);
            pricingVehicle = _vehicles.FirstOrDefault(v => v.Category == truckCategory)
                             ?? TowVehicle.CreateFromCategory(truckCategory, "34 LA 000", "Standart", 4.0);
        }

        IPricingStrategy strategy = SelectPricingStrategy(isExpress, useInsuranceTariff);
        decimal price = strategy.CalculateTotalPrice(
            pricingVehicle.BaseOpeningFare,
            pricingVehicle.PerKilometerRate,
            distanceKm,
            breakdownType,
            isNightTariff);

        double? nearestKm = nearestDriver?.CurrentLocation.CalculateRoadDistanceKm(pickup);
        // Fallback ETA (Google Maps JS SDK istemci tarafında gerçek trafik/yol süresini hesaplayıp bunu ezer)
        int fallbackEtaMinutes = nearestKm.HasValue
            ? Math.Max(3, (int)Math.Ceiling(nearestKm.Value * 1.65))
            : 12;

        return new PriceQuoteResult(
            DistanceKm: distanceKm,
            EstimatedPrice: price,
            StrategyName: strategy.StrategyName,
            BaseFare: pricingVehicle.BaseOpeningFare,
            PerKmRate: pricingVehicle.PerKilometerRate,
            TruckCategoryName: pricingVehicle.CategoryDisplayName,
            EstimatedArrivalMinutes: fallbackEtaMinutes,
            NearestUnitOriginLat: nearestDriver?.CurrentLocation.Latitude,
            NearestUnitOriginLng: nearestDriver?.CurrentLocation.Longitude);
    }

    /// <summary>
    /// Konum seçilmeden doğrudan 0545 660 25 59 telefon hattı üzerinden yapılan çekici çağrı kaydı.
    /// </summary>
    public TowRequest CreateDirectPhoneCallRequest(Guid customerId, string? optionalPhoneNote)
    {
        lock (_syncRoot)
        {
            var customer = _customers.FirstOrDefault(c => c.Id == customerId)
                ?? throw new KeyNotFoundException("Müşteri oturumu bulunamadı.");

            var firstVeh = customer.RegisteredVehicles.FirstOrDefault();
            var callCenterPoint = new GeoLocation(41.0422, 29.0083, $"Telefonla Çağrı Merkezi ({CorporateSupportPhone}) Üzerinden Konum Teyit Edilecek");

            var request = new TowRequest(
                customer: customer,
                customerVehiclePlate: firstVeh?.PlateNumber ?? "TELEFONDA BELİRTİLECEK",
                customerVehicleModel: firstVeh?.BrandAndModel ?? "Telefon İle Çağrı",
                customerVehicleType: firstVeh?.VehicleType ?? CustomerVehicleType.Sedan,
                requestedTruckCategory: TowTruckCategory.StandardFlatbed,
                breakdownType: BreakdownType.EngineFailure,
                pickupLocation: callCenterPoint,
                dropoffLocation: new GeoLocation(41.0422, 29.0083, "Telefonda Belirlenecek Hedef Nokta"),
                estimatedPrice: 850m,
                appliedPricingStrategy: "Telefon Destekli Hızlı Sevkiyat",
                paymentMethod: PaymentMethodType.CreditCard,
                pickupSelectionMode: "phone_call",
                dropoffSelectionMode: "phone_call",
                customerNotes: string.IsNullOrWhiteSpace(optionalPhoneNote)
                    ? $"Müşteri {CorporateSupportPhone} acil çekici hattını doğrudan arayarak talep oluşturdu."
                    : optionalPhoneNote);

            _requests.Insert(0, request);
            _repository.UpsertTowRequest(request);

            WriteAudit("CREATE", "TowRequest (Telefon)", request.RequestCode, customer.PhoneNumber,
                $"{customer.FullName} ({customer.PhoneNumber}) konum seçmeden doğrudan {CorporateSupportPhone} hattı üzerinden çağrı başlattı.");

            NotifyObservers(request.Id,
                $"📞 Telefonla Acil Çağrı ({request.RequestCode})",
                $"{customer.FullName} ({customer.PhoneNumber}) {CorporateSupportPhone} hattından çekici talep etti.",
                "Driver");

            return request;
        }
    }

    public TowRequest CreateTowRequest(Guid customerId, CreateTowRequestInput input)
    {
        lock (_syncRoot)
        {
            var customer = _customers.FirstOrDefault(c => c.Id == customerId)
                ?? throw new KeyNotFoundException("Müşteri oturumu bulunamadı.");

            var pickup = new GeoLocation(input.PickupLat, input.PickupLng, input.PickupAddress);
            var dropoff = new GeoLocation(input.DropoffLat, input.DropoffLng, input.DropoffAddress);

            bool useInsurance = input.PaymentMethod == PaymentMethodType.InsurancePolicy && customer.HasInsuranceCoverage;
            var quote = CalculateQuote(
                input.PickupLat, input.PickupLng,
                input.DropoffLat, input.DropoffLng,
                input.GoogleRouteDistanceKm,
                input.RequestedTruckCategory,
                input.BreakdownType,
                input.IsExpress,
                useInsurance,
                input.IsNightTariff);

            var request = new TowRequest(
                customer: customer,
                customerVehiclePlate: input.VehiclePlate,
                customerVehicleModel: input.VehicleModel,
                customerVehicleType: input.CustomerVehicleType,
                requestedTruckCategory: input.RequestedTruckCategory,
                breakdownType: input.BreakdownType,
                pickupLocation: pickup,
                dropoffLocation: dropoff,
                estimatedPrice: quote.EstimatedPrice,
                appliedPricingStrategy: quote.StrategyName,
                paymentMethod: input.PaymentMethod,
                pickupSelectionMode: string.IsNullOrWhiteSpace(input.PickupSelectionMode) ? "map_selected" : input.PickupSelectionMode,
                dropoffSelectionMode: string.IsNullOrWhiteSpace(input.DropoffSelectionMode) ? "map_selected" : input.DropoffSelectionMode,
                customerNotes: input.Notes ?? string.Empty);

            _requests.Insert(0, request);
            _repository.UpsertTowRequest(request);

            WriteAudit("CREATE", "TowRequest", request.RequestCode, customer.Email,
                $"Yeni çekici çağrısı oluşturuldu: {request.RequestCode} ({request.CustomerVehiclePlate} - {quote.EstimatedPrice}₺)");

            NotifyObservers(request.Id,
                $"Yeni Çekici Çağrısı ({request.RequestCode})",
                $"{customer.FullName} - {pickup.Address} noktasından çekici talep etti.",
                "Driver");

            return request;
        }
    }

    public TowRequest AcceptRequest(Guid requestId, Guid driverId)
    {
        lock (_syncRoot)
        {
            var request = GetRequiredRequest(requestId);
            var driver = _drivers.FirstOrDefault(d => d.Id == driverId)
                ?? throw new KeyNotFoundException("Sürücü bulunamadı.");

            bool hasAnotherActive = _requests.Any(r =>
                r.AssignedDriver?.Id == driverId &&
                r.Status is not (TowRequestStatus.Completed or TowRequestStatus.Cancelled));
            if (hasAnotherActive)
                throw new InvalidOperationException("Üzerinizde zaten devam eden aktif bir çekici görevi bulunuyor.");

            bool isInsurance = request.PaymentMethod == PaymentMethodType.InsurancePolicy && request.Customer.HasInsuranceCoverage;
            bool isExpress = request.AppliedPricingStrategy.Contains("Acil", StringComparison.OrdinalIgnoreCase);
            IPricingStrategy strategy = SelectPricingStrategy(isExpress, isInsurance);

            decimal finalQuote = strategy.CalculateTotalPrice(
                driver.AssignedTruck.BaseOpeningFare,
                driver.AssignedTruck.PerKilometerRate,
                request.TowingDistanceKm,
                request.BreakdownType,
                isNightTariff: false);

            request.AcceptByDriver(driver, finalQuote);
            _repository.UpsertDriver(driver);
            _repository.UpsertTowRequest(request);

            WriteAudit("UPDATE", "TowRequest", request.RequestCode, driver.Email,
                $"Sürücü {driver.FullName} ({driver.AssignedTruck.PlateNumber}) çağrıyı kabul etti.");

            NotifyObservers(request.Id,
                $"Çekici Eşleşti ({driver.AssignedTruck.PlateNumber})",
                $"Kaptan {driver.FullName} çağrınızı kabul etti.",
                "Customer");

            return request;
        }
    }

    public TowRequest AdvanceDriverMission(Guid requestId, Guid driverId, string action)
    {
        lock (_syncRoot)
        {
            var request = GetRequiredRequest(requestId);
            if (request.AssignedDriver?.Id != driverId)
                throw new UnauthorizedAccessException("Bu görev yalnızca atanmış sürücü tarafından ilerletilebilir.");

            switch (action.ToLowerInvariant())
            {
                case "enroute":
                    request.StartDrivingToPickup();
                    break;
                case "arrived":
                    request.MarkArrivedAtPickup();
                    break;
                case "towing":
                    request.StartTowingToDestination();
                    break;
                case "complete":
                    IPaymentProcessor processor = _paymentProcessors[request.PaymentMethod];
                    PaymentResult payment = processor.ProcessPayment(
                        request.EstimatedPrice,
                        request.Customer.FullName,
                        request.RequestCode);

                    request.CompleteJob(payment.TransactionId, payment.SummaryMessage);
                    _repository.UpsertCustomer(request.Customer);
                    break;
                default:
                    throw new ArgumentException($"Geçersiz görev aksiyonu: {action}");
            }

            if (request.AssignedDriver != null)
                _repository.UpsertDriver(request.AssignedDriver);
            _repository.UpsertTowRequest(request);

            WriteAudit("UPDATE", "TowRequest", request.RequestCode, request.AssignedDriver?.Email ?? "driver",
                $"Görev aşaması ilerletildi: {request.Status}");

            return request;
        }
    }

    public Driver UpdateDriverLiveLocation(Guid driverId, double lat, double lng, string? addressLabel)
    {
        lock (_syncRoot)
        {
            var driver = _drivers.FirstOrDefault(d => d.Id == driverId)
                ?? throw new KeyNotFoundException("Sürücü bulunamadı.");

            driver.UpdateLocation(new GeoLocation(lat, lng, addressLabel ?? driver.CurrentLocation.Address));
            _repository.UpsertDriver(driver);
            return driver;
        }
    }

    public TowRequest CancelCustomerOwnedRequest(Guid requestId, Guid customerId, string reason)
    {
        lock (_syncRoot)
        {
            var request = GetRequiredRequest(requestId);
            if (request.Customer.Id != customerId)
                throw new UnauthorizedAccessException("Güvenlik ihlali engellendi: Yalnızca kendi oluşturduğunuz çekici talebini iptal edebilirsiniz.");

            var previousDriver = request.AssignedDriver;
            request.CancelRequest(reason);

            if (previousDriver != null)
                _repository.UpsertDriver(previousDriver);
            _repository.UpsertTowRequest(request);

            WriteAudit("UPDATE", "TowRequest", request.RequestCode, request.Customer.Email,
                $"Müşteri çağrıyı iptal etti: {reason}");
            return request;
        }
    }

    public TowRequest RateCompletedRequest(Guid requestId, Guid customerId, int score, string comment)
    {
        lock (_syncRoot)
        {
            var request = GetRequiredRequest(requestId);
            if (request.Customer.Id != customerId)
                throw new UnauthorizedAccessException("Yalnızca çağrı sahibi değerlendirme yapabilir.");

            request.SubmitRating(score, comment);
            if (request.AssignedDriver != null)
                _repository.UpsertDriver(request.AssignedDriver);
            _repository.UpsertTowRequest(request);

            WriteAudit("UPDATE", "TowRequest", request.RequestCode, request.Customer.Email,
                $"Müşteri hizmeti puanladı: {score}/5 ★");
            return request;
        }
    }

    public Driver ToggleDriverDuty(Guid driverId, bool isOnDuty)
    {
        lock (_syncRoot)
        {
            var driver = _drivers.FirstOrDefault(d => d.Id == driverId)
                ?? throw new KeyNotFoundException("Sürücü bulunamadı.");

            bool hasActiveJob = _requests.Any(r =>
                r.AssignedDriver?.Id == driverId &&
                r.Status is not (TowRequestStatus.Completed or TowRequestStatus.Cancelled));

            if (hasActiveJob && !isOnDuty)
                throw new InvalidOperationException("Aktif bir çekici göreviniz varken mesai dışı olamazsınız.");

            driver.SetDutyStatus(isOnDuty);
            _repository.UpsertDriver(driver);
            WriteAudit("UPDATE", "Driver", driver.Id.ToString(), driver.Email,
                $"Sürücü mesai durumunu değiştirdi: {(isOnDuty ? "Mesaide" : "Mesai Dışı")}");
            return driver;
        }
    }

    private TowRequest GetRequiredRequest(Guid id) =>
        _requests.FirstOrDefault(r => r.Id == id) ?? throw new KeyNotFoundException("Çekici talebi bulunamadı.");

    private IPricingStrategy SelectPricingStrategy(bool isExpress, bool useInsuranceTariff)
    {
        if (useInsuranceTariff) return _pricingStrategies["insurance"];
        if (isExpress) return _pricingStrategies["express"];
        return _pricingStrategies["standard"];
    }

    private Driver? FindNearestCompatibleDriver(GeoLocation pickup, TowTruckCategory preferredCategory)
    {
        return _drivers
            .Where(d => d.IsOnDuty && d.IsAvailable && d.AssignedTruck.Category == preferredCategory)
            .OrderBy(d => d.CurrentLocation.CalculateRoadDistanceKm(pickup))
            .FirstOrDefault()
            ?? _drivers
                .Where(d => d.IsOnDuty && d.IsAvailable)
                .OrderBy(d => d.CurrentLocation.CalculateRoadDistanceKm(pickup))
                .FirstOrDefault();
    }

    private void NotifyObservers(Guid requestId, string title, string message, string role)
    {
        foreach (var observer in _observers)
            observer.OnRequestStatusChanged(requestId, title, message, role);
    }

    private void SeedInitialDatabase()
    {
        var admin = new AdminUser("LineAssist Genel Merkez", CorporateSupportPhone, CorporateAdminEmail, "admin123", "LineAssist Kurucu & Operasyon Müdürü");
        admin.HydratePersonalProfile(null, "10293847560", "1998-05-14", "İstanbul", "LineAssist Genel Müdürlük", CorporateSupportPhone, "A Rh+", "LineAssist 7/24 Yol Yardım Operasyon Yöneticisi");
        _admins.Add(admin);
        _repository.UpsertAdmin(admin);

        var customer1 = new Customer("Ahmet Yılmaz", "0532 410 88 90", "musteri@lineassist.com.tr", "123456", isGuest: false, hasInsuranceCoverage: true, policyNumber: "LA-KASKO-2026-8841");
        customer1.HydratePersonalProfile(null, "24581920314", "1992-08-22", "İstanbul", "Beşiktaş / İstanbul", "Ayşe Yılmaz - 0533 111 22 33", "0 Rh+", "Kasko VIP üyesi.");
        customer1.AddVehicle(new CustomerVehicle("34 AHM 58", "BMW 320i Sedan", CustomerVehicleType.Sedan, "Lacivert"));
        customer1.AddVehicle(new CustomerVehicle("34 AHM 09", "Yamaha MT-07", CustomerVehicleType.Motorcycle, "Siyah"));

        var customer2 = new Customer("Zeynep Kaya", "0544 219 34 12", "zeynep@lineassist.com.tr", "123456", isGuest: false, hasInsuranceCoverage: false);
        customer2.HydratePersonalProfile(null, "31948271652", "1995-03-11", "İstanbul", "Kadıköy / İstanbul", "Can Kaya - 0544 219 00 00", "B Rh+", "Şehir içi aktif sürücü.");
        customer2.AddVehicle(new CustomerVehicle("34 ZKP 902", "Volvo XC60 SUV", CustomerVehicleType.SUV, "Beyaz"));

        _customers.AddRange([customer1, customer2]);
        foreach (var c in _customers) _repository.UpsertCustomer(c);

        var truck1 = new StandardFlatbedTruck("34 LA 101", "Mercedes-Benz Atego 1518 Kayar Kasa", 4.5);
        var driver1 = new Driver("Murat Demir", "0535 611 22 33", "murat@lineassist.com.tr", "123456", "SRC-4 / E Sınıfı",
            truck1, new GeoLocation(41.0422, 29.0083, "Beşiktaş Barbaros Bulvarı, İstanbul"), completedJobs: 142, initialBalance: 18450m, ibanNumber: "TR42 0006 2000 1010 0006 6778 89", experienceYears: 9);

        var truck2 = new StandardFlatbedTruck("34 LA 204", "Isuzu NPR 10 Hidrolik Platform", 4.0);
        var driver2 = new Driver("Serkan Çelik", "0536 722 45 67", "serkan@lineassist.com.tr", "123456", "SRC-4 / C Sınıfı",
            truck2, new GeoLocation(40.9905, 29.0292, "Kadıköy Söğütlüçeşme, İstanbul"), completedJobs: 98, initialBalance: 12300m, ibanNumber: "TR19 0001 0002 3344 5566 7788 99", experienceYears: 6);

        var truck3 = new HeavyDutyTowTruck("34 LA 880", "Ford Trucks 3542M Çift Tamburlu Ağır Kurtarıcı", 24.0, 16.0);
        var driver3 = new Driver("Hasan Karadağ", "0532 909 77 11", "hasan@lineassist.com.tr", "123456", "SRC-4 / CE Ağır Vasıta",
            truck3, new GeoLocation(41.0665, 28.9870, "Şişli Mecidiyeköy, İstanbul"), completedJobs: 215, initialBalance: 34200m, ibanNumber: "TR88 0004 6001 2345 6789 0123 45", experienceYears: 14);

        var truck4 = new MotoRescueVan("34 LA 034", "Ford Transit Custom MotoRescue", true);
        var driver4 = new Driver("Burak Özkan", "0542 318 99 00", "burak@lineassist.com.tr", "123456", "SRC-4 / A+B Sınıfı",
            truck4, new GeoLocation(41.0792, 29.0115, "Levent Büyükdere Cad., İstanbul"), completedJobs: 76, initialBalance: 8900m, ibanNumber: "TR55 0011 1000 9988 7766 5544 33", experienceYears: 5);

        _vehicles.AddRange([truck1, truck2, truck3, truck4]);
        _drivers.AddRange([driver1, driver2, driver3, driver4]);
        foreach (var d in _drivers) _repository.UpsertDriver(d);

        WriteAudit("SYSTEM", "Database", "INIT", CorporateAdminEmail, "LineAssist ana veritabanı (lineassist.db) ve sürücü veritabanı (drivers.db) başlatıldı.");
        EnsureRichTestOrdersSeeded();
    }

    private void EnsureRichTestOrdersSeeded()
    {
        if (_repository.GetSetting("SEED_EXTRA_TEST_ORDERS_V2") == "1")
            return;

        Customer GetOrCreateSeedCustomer(string name, string phone, string email, bool hasIns, string? policy, string city, CustomerVehicle veh)
        {
            var existing = _customers.FirstOrDefault(c => c.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
            if (existing != null) return existing;

            var c = new Customer(name, phone, email, "123456", isGuest: false, hasInsuranceCoverage: hasIns, policyNumber: policy);
            c.HydratePersonalProfile(null, null, "1991-04-15", city, $"{city} Merkez", phone, "A Rh+", "Kayıtlı Müşteri");
            c.AddVehicle(veh);
            _customers.Add(c);
            _repository.UpsertCustomer(c);
            return c;
        }

        var cEmre = GetOrCreateSeedCustomer("Emre Şahin", "0533 445 67 89", "emre@lineassist.com.tr", false, null, "İstanbul",
            new CustomerVehicle("34 EMR 77", "Ducati Monster 937", CustomerVehicleType.Motorcycle, "Kırmızı"));
        var cSelin = GetOrCreateSeedCustomer("Selin Aydın", "0541 882 19 20", "selin@lineassist.com.tr", true, "LA-KASKO-2026-5510", "İstanbul",
            new CustomerVehicle("34 SLN 304", "Mercedes-Benz C200 AMG", CustomerVehicleType.Sedan, "Metalik Gri"));
        var cKuzey = GetOrCreateSeedCustomer("Kuzey Lojistik Taşımacılık", "0532 770 40 50", "operasyon@kuzeylojistik.com", false, null, "İstanbul",
            new CustomerVehicle("34 KZY 890", "Ford Transit 350L Frigo Panelvan", CustomerVehicleType.CommercialVan, "Beyaz"));

        var order1 = new TowRequest(cSelin, "34 SLN 304", "Mercedes-Benz C200 AMG", CustomerVehicleType.Sedan,
            TowTruckCategory.StandardFlatbed, BreakdownType.FlatTire,
            new GeoLocation(41.0582, 28.9985, "Şişli Halaskargazi Cad."), new GeoLocation(41.1125, 29.0218, "Maslak Atatürk Oto Sanayi"),
            410m, "LineAssist Kasko & VIP İndirimli Tarife", PaymentMethodType.InsurancePolicy, "current_location", "map_selected",
            "Sağ ön iki lastik hasarlı, kayar kasa çekici rica ediyorum.");

        var order2 = new TowRequest(cEmre, "34 EMR 77", "Ducati Monster 937", CustomerVehicleType.Motorcycle,
            TowTruckCategory.MotoRescue, BreakdownType.DeadBattery,
            new GeoLocation(41.0438, 29.0052, "Beşiktaş Ihlamurdere Cad."), new GeoLocation(41.0672, 29.0014, "Gayrettepe Yetkili Moto Servis"),
            715m, "Standart Şehir İçi Tarife", PaymentMethodType.CreditCard, "current_location", "map_selected",
            "Motosiklet marş basmıyor, MotoRescue talep ediyorum.");

        var order3 = new TowRequest(cKuzey, "34 KZY 890", "Ford Transit 350L Frigo Panelvan", CustomerVehicleType.CommercialVan,
            TowTruckCategory.HeavyDuty, BreakdownType.EngineFailure,
            new GeoLocation(41.0715, 28.9620, "Okmeydanı TEM Bağlantı Yolu"), new GeoLocation(41.0214, 28.9165, "Topkapı Ticari Araç Servisi"),
            2430m, "Acil Otoyol Öncelikli Tarife", PaymentMethodType.CreditCard, "map_selected", "map_selected",
            "Araç yüklü, ağır hizmet vinçli kurtarıcı gerekiyor.");

        foreach (var r in new[] { order1, order2, order3 })
        {
            _requests.Insert(0, r);
            _repository.UpsertTowRequest(r);
        }

        _repository.SetSetting("SEED_EXTRA_TEST_ORDERS_V2", "1");
    }
}

public record PriceQuoteResult(
    double DistanceKm,
    decimal EstimatedPrice,
    string StrategyName,
    decimal BaseFare,
    decimal PerKmRate,
    string TruckCategoryName,
    int EstimatedArrivalMinutes,
    double? NearestUnitOriginLat,
    double? NearestUnitOriginLng);

public record CreateTowRequestInput(
    string VehiclePlate,
    string VehicleModel,
    CustomerVehicleType CustomerVehicleType,
    TowTruckCategory RequestedTruckCategory,
    BreakdownType BreakdownType,
    double PickupLat,
    double PickupLng,
    string PickupAddress,
    string PickupSelectionMode,
    double DropoffLat,
    double DropoffLng,
    string DropoffAddress,
    string DropoffSelectionMode,
    double? GoogleRouteDistanceKm,
    PaymentMethodType PaymentMethod,
    bool IsExpress,
    bool IsNightTariff,
    string? Notes);

public record AdminVehicleInput(
    string PlateNumber,
    string BrandModel,
    TowTruckCategory Category,
    double MaxTonnage,
    bool HasHydraulicWinch,
    decimal BaseOpeningFare,
    decimal PerKilometerRate);

public record AdminCreateDriverInput(
    string FullName,
    string PhoneNumber,
    string Email,
    string Password,
    string LicenseCode,
    Guid? ExistingVehicleId,
    string TruckPlate,
    string TruckBrandModel,
    TowTruckCategory TruckCategory,
    double MaxTonnage,
    double InitialLat,
    double InitialLng,
    string? InitialAddress);

public record AdminUpdateDriverInput(
    string FullName,
    string PhoneNumber,
    string Email,
    string LicenseCode,
    string? IbanNumber,
    int ExperienceYears,
    decimal WalletBalance,
    bool IsOnDuty,
    bool IsAvailable,
    Guid? AssignedVehicleId,
    string? CurrentAddress,
    string? NewPassword);

public record AdminUpdateCustomerInput(
    string FullName,
    string PhoneNumber,
    string? Email,
    bool HasInsuranceCoverage,
    string? InsurancePolicyNumber,
    string? City,
    string? NationalId);

public record AdminUpdateRequestInput(
    string CustomerVehiclePlate,
    string CustomerVehicleModel,
    string PickupAddress,
    string DropoffAddress,
    decimal EstimatedPrice,
    decimal? FinalPrice,
    TowRequestStatus Status,
    string? CustomerNotes);

public record UpdateProfileInput(
    string FullName,
    string PhoneNumber,
    string? Email,
    string? NationalId,
    string? BirthDate,
    string? City,
    string? AddressDetail,
    string? EmergencyContact,
    string? BloodGroup,
    string? Bio,
    bool HasInsuranceCoverage,
    string? InsurancePolicyNumber,
    string? NewPassword,
    string? LicenseCode,
    string? IbanNumber,
    int? ExperienceYears,
    string? TruckPlate,
    string? TruckBrandModel,
    string? AdminTitle);
