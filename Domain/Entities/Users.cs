using System.Security.Cryptography;
using System.Text;
using LineAssist.Domain.Enums;
using LineAssist.Domain.Interfaces;
using LineAssist.Domain.ValueObjects;

namespace LineAssist.Domain.Entities;

/// <summary>
/// Sistemdeki tüm kullanıcıların (Müşteri, Sürücü, Yönetici) türediği soyut sınıf (Abstraction, Inheritance & Encapsulation).
/// Kişisel bilgiler ve profil fotoğrafı kapsüllenmiş metotlarla güncellenir.
/// </summary>
public abstract class User : BaseEntity
{
    private string _fullName = string.Empty;
    private string _phoneNumber = string.Empty;

    public string FullName
    {
        get => _fullName;
        protected set
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("Ad Soyad alanı boş bırakılamaz.");
            _fullName = value.Trim();
        }
    }

    public string PhoneNumber
    {
        get => _phoneNumber;
        protected set
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("Telefon numarası boş bırakılamaz.");
            _phoneNumber = value.Trim();
        }
    }

    public string Email { get; protected set; }
    public string PasswordHash { get; protected set; }

    // Profil & Kişisel Bilgiler
    public string? ProfilePhotoUrl { get; protected set; }
    public string? NationalId { get; protected set; }
    public string? BirthDate { get; protected set; }
    public string? City { get; protected set; }
    public string? AddressDetail { get; protected set; }
    public string? EmergencyContact { get; protected set; }
    public string? BloodGroup { get; protected set; }
    public string? Bio { get; protected set; }

    public abstract string RoleName { get; }

    protected User(
        string fullName,
        string phoneNumber,
        string email,
        string passwordOrHash,
        bool isAlreadyHashed = false,
        Guid? id = null,
        DateTime? createdAt = null)
        : base(id, createdAt)
    {
        FullName = fullName;
        PhoneNumber = phoneNumber;
        Email = string.IsNullOrWhiteSpace(email) ? $"{Guid.NewGuid():N}@guest.lineassist.com.tr" : email.Trim().ToLowerInvariant();
        PasswordHash = isAlreadyHashed ? passwordOrHash : HashPassword(passwordOrHash);
    }

    public void HydratePersonalProfile(
        string? profilePhotoUrl,
        string? nationalId,
        string? birthDate,
        string? city,
        string? addressDetail,
        string? emergencyContact,
        string? bloodGroup,
        string? bio)
    {
        ProfilePhotoUrl = profilePhotoUrl;
        NationalId = nationalId;
        BirthDate = birthDate;
        City = city;
        AddressDetail = addressDetail;
        EmergencyContact = emergencyContact;
        BloodGroup = bloodGroup;
        Bio = bio;
    }

    public virtual void UpdatePersonalProfile(
        string fullName,
        string phoneNumber,
        string? email,
        string? nationalId,
        string? birthDate,
        string? city,
        string? addressDetail,
        string? emergencyContact,
        string? bloodGroup,
        string? bio)
    {
        FullName = fullName;
        PhoneNumber = phoneNumber;
        if (!string.IsNullOrWhiteSpace(email) &&
            !Email.EndsWith("@guest.lineassist.com.tr", StringComparison.OrdinalIgnoreCase) &&
            !Email.EndsWith("@guest.lineassist.local", StringComparison.OrdinalIgnoreCase))
        {
            Email = email.Trim().ToLowerInvariant();
        }
        NationalId = string.IsNullOrWhiteSpace(nationalId) ? null : nationalId.Trim();
        BirthDate = string.IsNullOrWhiteSpace(birthDate) ? null : birthDate.Trim();
        City = string.IsNullOrWhiteSpace(city) ? null : city.Trim();
        AddressDetail = string.IsNullOrWhiteSpace(addressDetail) ? null : addressDetail.Trim();
        EmergencyContact = string.IsNullOrWhiteSpace(emergencyContact) ? null : emergencyContact.Trim();
        BloodGroup = string.IsNullOrWhiteSpace(bloodGroup) ? null : bloodGroup.Trim();
        Bio = string.IsNullOrWhiteSpace(bio) ? null : bio.Trim();
        MarkUpdated();
    }

    public void UpdateProfilePhoto(string? photoUrl)
    {
        ProfilePhotoUrl = string.IsNullOrWhiteSpace(photoUrl) ? null : photoUrl.Trim();
        MarkUpdated();
    }

    public void ChangePassword(string currentPassword, string newPassword, bool bypassCurrentCheck = false)
    {
        if (!bypassCurrentCheck && !string.IsNullOrEmpty(PasswordHash) && !VerifyPassword(currentPassword))
            throw new UnauthorizedAccessException("Mevcut şifreniz hatalı.");

        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 4)
            throw new ArgumentException("Yeni şifre en az 4 karakter olmalıdır.");

        PasswordHash = HashPassword(newPassword);
        MarkUpdated();
    }

    public bool VerifyPassword(string plainPassword)
    {
        if (string.IsNullOrEmpty(PasswordHash)) return false;
        return PasswordHash == HashPassword(plainPassword);
    }

    public static string HashPassword(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return string.Empty;
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes("LA_SALT_2026_" + plain));
        return Convert.ToHexString(bytes);
    }

    public abstract string GetDashboardGreeting();
}

/// <summary>
/// Site Yöneticisi (Admin) sınıfı.
/// </summary>
public class AdminUser : User
{
    public string Title { get; private set; }
    public override string RoleName => "Admin";

    public AdminUser(
        string fullName,
        string phoneNumber,
        string email,
        string passwordOrHash,
        string title = "Operasyon & Filo Yöneticisi",
        bool isAlreadyHashed = false,
        Guid? id = null,
        DateTime? createdAt = null)
        : base(fullName, phoneNumber, email, passwordOrHash, isAlreadyHashed, id, createdAt)
    {
        Title = title;
    }

    public void UpdateAdminTitle(string title)
    {
        if (!string.IsNullOrWhiteSpace(title))
        {
            Title = title.Trim();
            MarkUpdated();
        }
    }

    public void EnsureCorporateEmail(string corporateEmail)
    {
        Email = corporateEmail.Trim().ToLowerInvariant();
        MarkUpdated();
    }

    public override string GetDashboardGreeting() => $"Yönetici Paneli • {FullName} ({Title})";
}

/// <summary>
/// Müşterinin sahip olduğu kayıtlı araç (Composition: Customer -> CustomerVehicle)
/// </summary>
public class CustomerVehicle
{
    public Guid Id { get; private set; }
    public string PlateNumber { get; private set; }
    public string BrandAndModel { get; private set; }
    public CustomerVehicleType VehicleType { get; private set; }
    public string Color { get; private set; }

    public CustomerVehicle(string plateNumber, string brandAndModel, CustomerVehicleType vehicleType, string color, Guid? id = null)
    {
        Id = id ?? Guid.NewGuid();
        PlateNumber = plateNumber.Trim().ToUpperInvariant();
        BrandAndModel = brandAndModel.Trim();
        VehicleType = vehicleType;
        Color = string.IsNullOrWhiteSpace(color) ? "Belirtilmedi" : color.Trim();
    }
}

/// <summary>
/// Çekici çağıran Müşteri sınıfı (Kayıtlı veya Misafir Müşteri - User sınıfından kalıtım alır).
/// </summary>
public class Customer : User
{
    private readonly List<CustomerVehicle> _registeredVehicles = new();
    public IReadOnlyCollection<CustomerVehicle> RegisteredVehicles => _registeredVehicles.AsReadOnly();

    public bool IsGuest { get; private set; }
    public bool HasInsuranceCoverage { get; private set; }
    public string? InsurancePolicyNumber { get; private set; }
    public int CompletedRidesCount { get; private set; }
    public override string RoleName => IsGuest ? "Misafir Müşteri" : "Müşteri";

    public Customer(
        string fullName,
        string phoneNumber,
        string email,
        string passwordOrHash = "",
        bool isGuest = false,
        bool hasInsuranceCoverage = false,
        string? policyNumber = null,
        int completedRidesCount = 0,
        bool isAlreadyHashed = false,
        Guid? id = null,
        DateTime? createdAt = null)
        : base(fullName, phoneNumber, email, passwordOrHash, isAlreadyHashed, id, createdAt)
    {
        IsGuest = isGuest;
        HasInsuranceCoverage = hasInsuranceCoverage;
        InsurancePolicyNumber = policyNumber;
        CompletedRidesCount = completedRidesCount;
    }

    public void UpdateInsuranceDetails(bool hasInsurance, string? policyNumber)
    {
        HasInsuranceCoverage = hasInsurance && !string.IsNullOrWhiteSpace(policyNumber);
        InsurancePolicyNumber = HasInsuranceCoverage ? policyNumber!.Trim().ToUpperInvariant() : null;
        MarkUpdated();
    }

    public void UpgradeGuestToRegistered(string email, string plainPassword)
    {
        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("Üyeliğe geçiş için e-posta adresi zorunludur.");
        if (string.IsNullOrWhiteSpace(plainPassword) || plainPassword.Length < 4)
            throw new ArgumentException("Şifre en az 4 karakter olmalıdır.");

        Email = email.Trim().ToLowerInvariant();
        PasswordHash = HashPassword(plainPassword);
        IsGuest = false;
        MarkUpdated();
    }

    public void AddVehicle(CustomerVehicle vehicle)
    {
        _registeredVehicles.Add(vehicle);
        MarkUpdated();
    }

    public bool RemoveVehicle(Guid vehicleId)
    {
        var found = _registeredVehicles.FirstOrDefault(v => v.Id == vehicleId);
        if (found == null) return false;
        _registeredVehicles.Remove(found);
        MarkUpdated();
        return true;
    }

    public void IncrementCompletedRides()
    {
        CompletedRidesCount++;
        MarkUpdated();
    }

    public void AdminUpdateCustomerRecord(
        string fullName,
        string phoneNumber,
        string? email,
        bool hasInsurance,
        string? policyNumber,
        string? city,
        string? nationalId)
    {
        FullName = fullName;
        PhoneNumber = phoneNumber;
        if (!string.IsNullOrWhiteSpace(email) && !IsGuest)
            Email = email.Trim().ToLowerInvariant();
        UpdateInsuranceDetails(hasInsurance, policyNumber);
        City = string.IsNullOrWhiteSpace(city) ? City : city.Trim();
        NationalId = string.IsNullOrWhiteSpace(nationalId) ? NationalId : nationalId.Trim();
        MarkUpdated();
    }

    public override string GetDashboardGreeting()
    {
        if (IsGuest) return $"Hoş geldiniz, {FullName} (Misafir Oturumu)";
        string badge = HasInsuranceCoverage ? "LineAssist Kasko Üyesi" : "Kayıtlı Üye";
        return $"Hoş geldiniz, {FullName} ({badge})";
    }
}

/// <summary>
/// Çekici Sürücüsü sınıfı (User sınıfından kalıtım alır ve ITrackable arayüzünü uygular).
/// </summary>
public class Driver : User, ITrackable
{
    public string LicenseCode { get; private set; }
    public string? IbanNumber { get; private set; }
    public int ExperienceYears { get; private set; }

    public TowVehicle AssignedTruck { get; private set; }
    public bool IsAvailable { get; private set; }
    public bool IsOnDuty { get; private set; }
    public decimal WalletBalance { get; private set; }
    public int TotalCompletedJobs { get; private set; }
    public double RatingSum { get; private set; }
    public int RatingCount { get; private set; }

    public GeoLocation CurrentLocation { get; private set; }
    public DateTime LastLocationUpdate { get; private set; }

    public double AverageRating => RatingCount == 0 ? 5.0 : Math.Round(RatingSum / RatingCount, 2);
    public override string RoleName => "Çekici Sürücüsü";

    public Driver(
        string fullName,
        string phoneNumber,
        string email,
        string passwordOrHash,
        string licenseCode,
        TowVehicle assignedTruck,
        GeoLocation initialLocation,
        double ratingSum = 14.8,
        int ratingCount = 3,
        int completedJobs = 15,
        decimal initialBalance = 0m,
        bool isOnDuty = true,
        bool isAvailable = true,
        string? ibanNumber = null,
        int experienceYears = 5,
        bool isAlreadyHashed = false,
        Guid? id = null,
        DateTime? createdAt = null)
        : base(fullName, phoneNumber, email, passwordOrHash, isAlreadyHashed, id, createdAt)
    {
        LicenseCode = licenseCode;
        AssignedTruck = assignedTruck ?? throw new ArgumentNullException(nameof(assignedTruck));
        CurrentLocation = initialLocation ?? throw new ArgumentNullException(nameof(initialLocation));
        LastLocationUpdate = DateTime.Now;
        IsOnDuty = isOnDuty;
        IsAvailable = isAvailable;
        TotalCompletedJobs = completedJobs;
        WalletBalance = initialBalance;
        RatingSum = ratingSum;
        RatingCount = ratingCount;
        IbanNumber = ibanNumber;
        ExperienceYears = experienceYears;
    }

    public void UpdateDriverProfessionalDetails(string licenseCode, string? ibanNumber, int experienceYears, string? truckPlate, string? truckBrandModel)
    {
        if (!string.IsNullOrWhiteSpace(licenseCode))
            LicenseCode = licenseCode.Trim();

        IbanNumber = string.IsNullOrWhiteSpace(ibanNumber) ? null : ibanNumber.Trim().ToUpperInvariant();
        ExperienceYears = Math.Clamp(experienceYears, 0, 60);

        if (!string.IsNullOrWhiteSpace(truckPlate) && !string.IsNullOrWhiteSpace(truckBrandModel))
        {
            AssignedTruck.UpdateSpecifications(
                truckPlate.Trim().ToUpperInvariant(),
                truckBrandModel.Trim(),
                AssignedTruck.MaxTonnage,
                AssignedTruck.HasHydraulicWinch,
                AssignedTruck.BaseOpeningFare,
                AssignedTruck.PerKilometerRate);
        }

        MarkUpdated();
    }

    public void AdminUpdateDriverRecord(
        string fullName,
        string phoneNumber,
        string email,
        string licenseCode,
        string? ibanNumber,
        int experienceYears,
        decimal walletBalance,
        bool isOnDuty,
        bool isAvailable,
        TowVehicle assignedTruck,
        string? newPlainPassword = null)
    {
        FullName = fullName;
        PhoneNumber = phoneNumber;
        if (!string.IsNullOrWhiteSpace(email))
            Email = email.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(licenseCode))
            LicenseCode = licenseCode.Trim();
        IbanNumber = string.IsNullOrWhiteSpace(ibanNumber) ? null : ibanNumber.Trim().ToUpperInvariant();
        ExperienceYears = Math.Clamp(experienceYears, 0, 60);
        WalletBalance = Math.Max(0, walletBalance);
        IsOnDuty = isOnDuty;
        IsAvailable = isOnDuty && isAvailable;
        AssignedTruck = assignedTruck ?? AssignedTruck;
        if (!string.IsNullOrWhiteSpace(newPlainPassword))
            PasswordHash = HashPassword(newPlainPassword);
        MarkUpdated();
    }

    public void UpdateLocation(GeoLocation newLocation)
    {
        CurrentLocation = newLocation ?? throw new ArgumentNullException(nameof(newLocation));
        LastLocationUpdate = DateTime.Now;
        MarkUpdated();
    }

    public void SetDutyStatus(bool isOnDuty)
    {
        IsOnDuty = isOnDuty;
        IsAvailable = isOnDuty;
        MarkUpdated();
    }

    public void AssignToActiveJob()
    {
        if (!IsOnDuty || !IsAvailable)
            throw new InvalidOperationException("Sürücü şu anda müsait değil veya mesai dışı.");

        IsAvailable = false;
        MarkUpdated();
    }

    public void CompleteActiveJob(decimal driverShareAmount)
    {
        IsAvailable = IsOnDuty;
        TotalCompletedJobs++;
        WalletBalance += driverShareAmount;
        MarkUpdated();
    }

    public void ReleaseFromCancelledJob()
    {
        IsAvailable = IsOnDuty;
        MarkUpdated();
    }

    public void AddCustomerRating(int score)
    {
        if (score < 1 || score > 5)
            throw new ArgumentOutOfRangeException(nameof(score), "Puan 1 ile 5 arasında olmalıdır.");
        RatingSum += score;
        RatingCount++;
        MarkUpdated();
    }

    public override string GetDashboardGreeting()
    {
        return $"Kaptan {FullName} • {AssignedTruck.PlateNumber} ({AssignedTruck.CategoryDisplayName})";
    }
}
