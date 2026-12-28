using LineAssist.Domain.Enums;
using LineAssist.Domain.ValueObjects;

namespace LineAssist.Domain.Entities;

public record TowTimelineEntry(TowRequestStatus Status, string Title, string Description, DateTime Timestamp);

/// <summary>
/// Müşterinin oluşturduğu Çekici Talebi (TowRequest) sınıfı.
/// </summary>
public class TowRequest : BaseEntity
{
    private readonly List<TowTimelineEntry> _timeline = new();

    public string RequestCode { get; private set; }
    public Customer Customer { get; private set; }
    public Driver? AssignedDriver { get; private set; }

    public string CustomerVehiclePlate { get; private set; }
    public string CustomerVehicleModel { get; private set; }
    public CustomerVehicleType CustomerVehicleType { get; private set; }

    public TowTruckCategory RequestedTruckCategory { get; private set; }
    public BreakdownType BreakdownType { get; private set; }
    public string CustomerNotes { get; private set; }

    public GeoLocation PickupLocation { get; private set; }
    public string PickupSelectionMode { get; private set; } // "current_location" veya "map_selected"
    public GeoLocation DropoffLocation { get; private set; }
    public string DropoffSelectionMode { get; private set; } // "current_location" veya "map_selected"

    public double TowingDistanceKm { get; private set; }
    public double? DriverApproachDistanceKm { get; private set; }

    public decimal EstimatedPrice { get; private set; }
    public decimal? FinalPrice { get; private set; }
    public string AppliedPricingStrategy { get; private set; }

    public PaymentMethodType PaymentMethod { get; private set; }
    public bool IsPaid { get; private set; }
    public string? PaymentTransactionId { get; private set; }

    public TowRequestStatus Status { get; private set; }
    public int? DriverRatingScore { get; private set; }
    public string? DriverReviewComment { get; private set; }

    public IReadOnlyList<TowTimelineEntry> Timeline => _timeline.AsReadOnly();

    public TowRequest(
        Customer customer,
        string customerVehiclePlate,
        string customerVehicleModel,
        CustomerVehicleType customerVehicleType,
        TowTruckCategory requestedTruckCategory,
        BreakdownType breakdownType,
        GeoLocation pickupLocation,
        GeoLocation dropoffLocation,
        decimal estimatedPrice,
        string appliedPricingStrategy,
        PaymentMethodType paymentMethod,
        string pickupSelectionMode = "map_selected",
        string dropoffSelectionMode = "map_selected",
        string customerNotes = "",
        Guid? id = null,
        string? requestCode = null,
        DateTime? createdAt = null,
        bool suppressInitialTimeline = false)
        : base(id, createdAt)
    {
        RequestCode = requestCode ?? $"LA-{Random.Shared.Next(10000, 99999)}";
        Customer = customer ?? throw new ArgumentNullException(nameof(customer));
        CustomerVehiclePlate = string.IsNullOrWhiteSpace(customerVehiclePlate) ? "34 LA 001" : customerVehiclePlate.Trim().ToUpperInvariant();
        CustomerVehicleModel = string.IsNullOrWhiteSpace(customerVehicleModel) ? "Binek Otomobil" : customerVehicleModel.Trim();
        CustomerVehicleType = customerVehicleType;
        RequestedTruckCategory = requestedTruckCategory;
        BreakdownType = breakdownType;
        PickupLocation = pickupLocation ?? throw new ArgumentNullException(nameof(pickupLocation));
        PickupSelectionMode = pickupSelectionMode;
        DropoffLocation = dropoffLocation ?? throw new ArgumentNullException(nameof(dropoffLocation));
        DropoffSelectionMode = dropoffSelectionMode;
        TowingDistanceKm = pickupLocation.CalculateRoadDistanceKm(dropoffLocation);
        EstimatedPrice = estimatedPrice;
        AppliedPricingStrategy = appliedPricingStrategy;
        PaymentMethod = paymentMethod;
        CustomerNotes = customerNotes.Trim();
        Status = TowRequestStatus.Pending;

        if (!suppressInitialTimeline)
        {
            AddTimeline(TowRequestStatus.Pending, "Çekici Talebi Oluşturuldu",
                $"{Customer.FullName} tarafından {PickupLocation.Address} konumundan çekici çağrıldı.");
        }
    }

    public void HydrateFromDatabase(
        Driver? assignedDriver,
        TowRequestStatus status,
        double? approachKm,
        decimal? finalPrice,
        bool isPaid,
        string? paymentTxId,
        int? ratingScore,
        string? reviewComment,
        IEnumerable<TowTimelineEntry> timelineEntries)
    {
        AssignedDriver = assignedDriver;
        Status = status;
        DriverApproachDistanceKm = approachKm;
        FinalPrice = finalPrice;
        IsPaid = isPaid;
        PaymentTransactionId = paymentTxId;
        DriverRatingScore = ratingScore;
        DriverReviewComment = reviewComment;
        _timeline.Clear();
        _timeline.AddRange(timelineEntries);
    }

    public void AcceptByDriver(Driver driver, decimal recalculatedPrice)
    {
        if (Status != TowRequestStatus.Pending)
            throw new InvalidOperationException("Yalnızca beklemedeki talepler kabul edilebilir.");

        if (!driver.AssignedTruck.CanTowCustomerVehicle(CustomerVehicleType))
            throw new InvalidOperationException($"Çekiciniz ({driver.AssignedTruck.CategoryDisplayName}) bu araç tipini ({CustomerVehicleType}) çekmek için uygun değil!");

        driver.AssignToActiveJob();
        AssignedDriver = driver;
        DriverApproachDistanceKm = driver.CurrentLocation.CalculateRoadDistanceKm(PickupLocation);
        EstimatedPrice = recalculatedPrice;
        Status = TowRequestStatus.Accepted;
        MarkUpdated();

        AddTimeline(TowRequestStatus.Accepted, "Sürücü Çağrıyı Kabul Etti",
            $"{driver.FullName} ({driver.AssignedTruck.PlateNumber}) görevi devraldı. Mesafe: {DriverApproachDistanceKm:F1} km.");
    }

    public void StartDrivingToPickup()
    {
        if (Status != TowRequestStatus.Accepted)
            throw new InvalidOperationException("Sürüşe başlamak için önce talep kabul edilmiş olmalıdır.");

        Status = TowRequestStatus.DriverEnRoute;
        if (AssignedDriver != null)
        {
            var midWay = AssignedDriver.CurrentLocation.MoveTowards(PickupLocation, 0.45, "Müşteriye Yaklaşıyor");
            AssignedDriver.UpdateLocation(midWay);
            DriverApproachDistanceKm = AssignedDriver.CurrentLocation.CalculateRoadDistanceKm(PickupLocation);
        }
        MarkUpdated();

        AddTimeline(TowRequestStatus.DriverEnRoute, "Çekici Yola Çıktı",
            "Kurtarıcı aracı olay yerine doğru hareket halinde.");
    }

    public void MarkArrivedAtPickup()
    {
        if (Status is not (TowRequestStatus.DriverEnRoute or TowRequestStatus.Accepted))
            throw new InvalidOperationException("Olay yerine varış için çekici yolda olmalıdır.");

        Status = TowRequestStatus.Arrived;
        AssignedDriver?.UpdateLocation(new GeoLocation(PickupLocation.Latitude, PickupLocation.Longitude, PickupLocation.Address));
        DriverApproachDistanceKm = 0;
        MarkUpdated();

        AddTimeline(TowRequestStatus.Arrived, "Çekici Olay Yerine Ulaştı",
            "Kurtarıcı konuma ulaştı ve araç kasaya yükleniyor.");
    }

    public void StartTowingToDestination()
    {
        if (Status != TowRequestStatus.Arrived)
            throw new InvalidOperationException("Çekme işlemine başlamak için önce olay yerine varılmış olmalıdır.");

        Status = TowRequestStatus.Towing;
        if (AssignedDriver != null)
        {
            var midTow = PickupLocation.MoveTowards(DropoffLocation, 0.45, "Hedef Noktaya Çekiliyor");
            AssignedDriver.UpdateLocation(midTow);
        }
        MarkUpdated();

        AddTimeline(TowRequestStatus.Towing, "Araç Çekiliyor",
            $"{CustomerVehiclePlate} plakalı araç {DropoffLocation.Address} hedefine taşınıyor.");
    }

    public void CompleteJob(string transactionId, string paymentSummary)
    {
        if (Status != TowRequestStatus.Towing)
            throw new InvalidOperationException("Görevi tamamlamak için araç çekme aşamasında olmalıdır.");

        Status = TowRequestStatus.Completed;
        FinalPrice = EstimatedPrice;
        IsPaid = true;
        PaymentTransactionId = transactionId;

        if (AssignedDriver != null)
        {
            AssignedDriver.UpdateLocation(new GeoLocation(DropoffLocation.Latitude, DropoffLocation.Longitude, DropoffLocation.Address));
            decimal driverEarnings = Math.Round(EstimatedPrice * 0.82m, 2);
            AssignedDriver.CompleteActiveJob(driverEarnings);
        }

        Customer.IncrementCompletedRides();
        MarkUpdated();

        AddTimeline(TowRequestStatus.Completed, "Teslimat ve Ödeme Tamamlandı",
            $"Araç hedefe teslim edildi. {paymentSummary} (Ref: {transactionId})");
    }

    public void CancelRequest(string reason)
    {
        if (Status is TowRequestStatus.Towing or TowRequestStatus.Completed or TowRequestStatus.Cancelled)
            throw new InvalidOperationException("Çekme aşamasındaki veya tamamlanmış talepler iptal edilemez.");

        Status = TowRequestStatus.Cancelled;
        AssignedDriver?.ReleaseFromCancelledJob();
        MarkUpdated();

        AddTimeline(TowRequestStatus.Cancelled, "Talep İptal Edildi",
            string.IsNullOrWhiteSpace(reason) ? "Kullanıcı isteğiyle iptal edildi." : reason);
    }

    public void SubmitRating(int score, string comment)
    {
        if (Status != TowRequestStatus.Completed)
            throw new InvalidOperationException("Yalnızca tamamlanmış çekici hizmetleri puanlanabilir.");
        if (DriverRatingScore.HasValue)
            throw new InvalidOperationException("Bu hizmet için zaten değerlendirme yapılmış.");

        DriverRatingScore = score;
        DriverReviewComment = comment.Trim();
        AssignedDriver?.AddCustomerRating(score);
        MarkUpdated();

        AddTimeline(TowRequestStatus.Completed, "Müşteri Değerlendirmesi Eklendi",
            $"Puan: {score}/5 ★ — \"{DriverReviewComment}\"");
    }

    private void AddTimeline(TowRequestStatus status, string title, string description)
    {
        _timeline.Add(new TowTimelineEntry(status, title, description, DateTime.Now));
    }

    public void AdminUpdateRequestRecord(
        string vehiclePlate,
        string vehicleModel,
        string pickupAddress,
        string dropoffAddress,
        decimal estimatedPrice,
        decimal? finalPrice,
        TowRequestStatus status,
        string customerNotes)
    {
        if (!string.IsNullOrWhiteSpace(vehiclePlate))
            CustomerVehiclePlate = vehiclePlate.Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(vehicleModel))
            CustomerVehicleModel = vehicleModel.Trim();
        if (!string.IsNullOrWhiteSpace(pickupAddress))
            PickupLocation = new GeoLocation(PickupLocation.Latitude, PickupLocation.Longitude, pickupAddress);
        if (!string.IsNullOrWhiteSpace(dropoffAddress))
            DropoffLocation = new GeoLocation(DropoffLocation.Latitude, DropoffLocation.Longitude, dropoffAddress);
        if (estimatedPrice >= 0)
            EstimatedPrice = estimatedPrice;
        FinalPrice = finalPrice;
        Status = status;
        CustomerNotes = (customerNotes ?? string.Empty).Trim();
        MarkUpdated();
        AddTimeline(status, "Yönetici Tarafından Düzenlendi", $"Kayıt bilgileri ve durum ({status}) güncellendi.");
    }
}
