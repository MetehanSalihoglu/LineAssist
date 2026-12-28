using LineAssist.Domain.Enums;

namespace LineAssist.Domain.Entities;

/// <summary>
/// Çekici (Kurtarıcı) araçlarının soyut temel sınıfı (Abstraction, Inheritance & Polymorphism).
/// Yönetici tarafından tüm teknik ve fiyatlandırma parametreleri elle düzenlenebilir.
/// </summary>
public abstract class TowVehicle : BaseEntity
{
    private string _plateNumber = string.Empty;
    private double _maxTonnage;
    private decimal? _customBaseOpeningFare;
    private decimal? _customPerKilometerRate;

    public string PlateNumber
    {
        get => _plateNumber;
        protected set
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("Plaka boş olamaz.");
            _plateNumber = value.Trim().ToUpperInvariant();
        }
    }

    public string BrandModel { get; protected set; }
    public double MaxTonnage
    {
        get => _maxTonnage;
        protected set
        {
            if (value <= 0)
                throw new ArgumentOutOfRangeException(nameof(MaxTonnage), "Kapasite 0'dan büyük olmalıdır.");
            _maxTonnage = value;
        }
    }

    public bool HasHydraulicWinch { get; protected set; }

    public abstract TowTruckCategory Category { get; }
    public abstract string CategoryDisplayName { get; }
    protected abstract decimal DefaultBaseOpeningFare { get; }
    protected abstract decimal DefaultPerKilometerRate { get; }

    public decimal BaseOpeningFare => _customBaseOpeningFare ?? DefaultBaseOpeningFare;
    public decimal PerKilometerRate => _customPerKilometerRate ?? DefaultPerKilometerRate;

    protected TowVehicle(
        string plateNumber,
        string brandModel,
        double maxTonnage,
        bool hasHydraulicWinch,
        Guid? id = null,
        decimal? customBaseFare = null,
        decimal? customPerKmRate = null)
        : base(id)
    {
        PlateNumber = plateNumber;
        BrandModel = brandModel.Trim();
        MaxTonnage = maxTonnage;
        HasHydraulicWinch = hasHydraulicWinch;
        _customBaseOpeningFare = customBaseFare;
        _customPerKilometerRate = customPerKmRate;
    }

    public void UpdateSpecifications(
        string plateNumber,
        string brandModel,
        double maxTonnage,
        bool hasHydraulicWinch,
        decimal baseOpeningFare,
        decimal perKilometerRate)
    {
        if (baseOpeningFare < 0 || perKilometerRate < 0)
            throw new ArgumentOutOfRangeException(nameof(baseOpeningFare), "Ücret değerleri negatif olamaz.");

        PlateNumber = plateNumber;
        BrandModel = string.IsNullOrWhiteSpace(brandModel) ? BrandModel : brandModel.Trim();
        MaxTonnage = maxTonnage;
        HasHydraulicWinch = hasHydraulicWinch;
        _customBaseOpeningFare = baseOpeningFare;
        _customPerKilometerRate = perKilometerRate;
        MarkUpdated();
    }

    public abstract bool CanTowCustomerVehicle(CustomerVehicleType customerVehicleType);

    public virtual string GetVehicleSpecsSummary()
    {
        string winchInfo = HasHydraulicWinch ? "Hidrolik Vinçli" : "Standart Rampa";
        return $"{BrandModel} ({PlateNumber}) • Maks {MaxTonnage:F1} Ton • {winchInfo}";
    }

    public static TowVehicle CreateFromCategory(
        TowTruckCategory category,
        string plateNumber,
        string brandModel,
        double maxTonnage,
        Guid? id = null,
        bool? hasHydraulicWinch = null,
        decimal? customBaseFare = null,
        decimal? customPerKmRate = null)
    {
        return category switch
        {
            TowTruckCategory.StandardFlatbed => new StandardFlatbedTruck(plateNumber, brandModel, maxTonnage > 0 ? maxTonnage : 4.0, id, hasHydraulicWinch ?? true, customBaseFare, customPerKmRate),
            TowTruckCategory.HeavyDuty => new HeavyDutyTowTruck(plateNumber, brandModel, maxTonnage > 0 ? maxTonnage : 20.0, 14.0, id, hasHydraulicWinch ?? true, customBaseFare, customPerKmRate),
            TowTruckCategory.MotoRescue => new MotoRescueVan(plateNumber, brandModel, true, id, hasHydraulicWinch ?? false, customBaseFare, customPerKmRate),
            _ => new StandardFlatbedTruck(plateNumber, brandModel, 4.0, id, hasHydraulicWinch ?? true, customBaseFare, customPerKmRate)
        };
    }
}

public class StandardFlatbedTruck : TowVehicle
{
    public override TowTruckCategory Category => TowTruckCategory.StandardFlatbed;
    public override string CategoryDisplayName => "Kayar Kasa Oto Kurtarıcı";
    protected override decimal DefaultBaseOpeningFare => 850m;
    protected override decimal DefaultPerKilometerRate => 45m;

    public StandardFlatbedTruck(
        string plateNumber,
        string brandModel,
        double maxTonnage = 3.5,
        Guid? id = null,
        bool hasHydraulicWinch = true,
        decimal? customBaseFare = null,
        decimal? customPerKmRate = null)
        : base(plateNumber, brandModel, maxTonnage, hasHydraulicWinch, id, customBaseFare, customPerKmRate)
    {
    }

    public override bool CanTowCustomerVehicle(CustomerVehicleType customerVehicleType)
    {
        return customerVehicleType is CustomerVehicleType.Sedan
            or CustomerVehicleType.SUV
            or CustomerVehicleType.CommercialVan
            or CustomerVehicleType.Motorcycle;
    }
}

public class HeavyDutyTowTruck : TowVehicle
{
    public double CraneLiftCapacityTons { get; private set; }

    public override TowTruckCategory Category => TowTruckCategory.HeavyDuty;
    public override string CategoryDisplayName => "Ağır Hizmet & Vinçli Kurtarıcı";
    protected override decimal DefaultBaseOpeningFare => 1650m;
    protected override decimal DefaultPerKilometerRate => 85m;

    public HeavyDutyTowTruck(
        string plateNumber,
        string brandModel,
        double maxTonnage = 18.0,
        double craneLiftCapacityTons = 12.0,
        Guid? id = null,
        bool hasHydraulicWinch = true,
        decimal? customBaseFare = null,
        decimal? customPerKmRate = null)
        : base(plateNumber, brandModel, maxTonnage, hasHydraulicWinch, id, customBaseFare, customPerKmRate)
    {
        CraneLiftCapacityTons = craneLiftCapacityTons;
    }

    public override bool CanTowCustomerVehicle(CustomerVehicleType customerVehicleType)
    {
        return customerVehicleType != CustomerVehicleType.Motorcycle;
    }

    public override string GetVehicleSpecsSummary()
    {
        return $"{base.GetVehicleSpecsSummary()} • {CraneLiftCapacityTons:F0}t Çelik Halat Vinç";
    }
}

public class MotoRescueVan : TowVehicle
{
    public bool HasWheelClampSystem { get; private set; }

    public override TowTruckCategory Category => TowTruckCategory.MotoRescue;
    public override string CategoryDisplayName => "Motosiklet & Hızlı Yol Yardım Aracı";
    protected override decimal DefaultBaseOpeningFare => 600m;
    protected override decimal DefaultPerKilometerRate => 32m;

    public MotoRescueVan(
        string plateNumber,
        string brandModel,
        bool hasWheelClampSystem = true,
        Guid? id = null,
        bool hasHydraulicWinch = false,
        decimal? customBaseFare = null,
        decimal? customPerKmRate = null)
        : base(plateNumber, brandModel, maxTonnage: 1.5, hasHydraulicWinch, id, customBaseFare, customPerKmRate)
    {
        HasWheelClampSystem = hasWheelClampSystem;
    }

    public override bool CanTowCustomerVehicle(CustomerVehicleType customerVehicleType)
    {
        return customerVehicleType == CustomerVehicleType.Motorcycle;
    }

    public override string GetVehicleSpecsSummary()
    {
        return $"{BrandModel} ({PlateNumber}) • Özel Teker Kilit & Kapalı Kasa Moto Taşıyıcı";
    }
}
