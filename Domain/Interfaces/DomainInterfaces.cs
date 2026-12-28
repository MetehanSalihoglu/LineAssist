using LineAssist.Domain.Enums;
using LineAssist.Domain.ValueObjects;

namespace LineAssist.Domain.Interfaces;

/// <summary>
/// Harita üzerinde canlı takip edilebilen varlıklar için arayüz (Interface).
/// </summary>
public interface ITrackable
{
    GeoLocation CurrentLocation { get; }
    DateTime LastLocationUpdate { get; }
    void UpdateLocation(GeoLocation newLocation);
}

/// <summary>
/// Fiyatlandırma stratejisi arayüzü (Strategy Design Pattern & Polymorphism).
/// </summary>
public interface IPricingStrategy
{
    string StrategyName { get; }
    decimal CalculateTotalPrice(decimal vehicleBaseFare, decimal vehiclePerKmRate, double distanceKm, BreakdownType breakdownType, bool isNightTariff);
}

/// <summary>
/// Ödeme işleyici arayüzü (Interface & Polymorphism).
/// </summary>
public interface IPaymentProcessor
{
    PaymentMethodType SupportedMethod { get; }
    PaymentResult ProcessPayment(decimal amount, string payerName, string referenceCode);
}

/// <summary>
/// Bildirim gönderici arayüzü (Observer / Notification abstraction).
/// </summary>
public interface INotificationObserver
{
    void OnRequestStatusChanged(Guid requestId, string title, string message, string recipientRole);
}

public record PaymentResult(bool IsSuccess, string TransactionId, string SummaryMessage, DateTime ProcessedAt);
