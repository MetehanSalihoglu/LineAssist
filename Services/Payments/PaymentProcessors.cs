using LineAssist.Domain.Enums;
using LineAssist.Domain.Interfaces;

namespace LineAssist.Services.Payments;

/// <summary>
/// Kredi Kartı Ödeme İşleyicisi (IPaymentProcessor Polymorphism)
/// </summary>
public class CreditCardPaymentProcessor : IPaymentProcessor
{
    public PaymentMethodType SupportedMethod => PaymentMethodType.CreditCard;

    public PaymentResult ProcessPayment(decimal amount, string payerName, string referenceCode)
    {
        string txId = $"CC-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        return new PaymentResult(
            IsSuccess: true,
            TransactionId: txId,
            SummaryMessage: $"3D Secure Kredi Kartı ile {amount:N0} ₺ tahsil edildi.",
            ProcessedAt: DateTime.Now);
    }
}

/// <summary>
/// Nakit Ödeme İşleyicisi
/// </summary>
public class CashPaymentProcessor : IPaymentProcessor
{
    public PaymentMethodType SupportedMethod => PaymentMethodType.Cash;

    public PaymentResult ProcessPayment(decimal amount, string payerName, string referenceCode)
    {
        string txId = $"CASH-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        return new PaymentResult(
            IsSuccess: true,
            TransactionId: txId,
            SummaryMessage: $"Sürücüye elden {amount:N0} ₺ nakit ödeme makbuzu kesildi.",
            ProcessedAt: DateTime.Now);
    }
}

/// <summary>
/// Kasko / Yol Yardım Sigortası Provizyon İşleyicisi
/// </summary>
public class InsurancePaymentProcessor : IPaymentProcessor
{
    public PaymentMethodType SupportedMethod => PaymentMethodType.InsurancePolicy;

    public PaymentResult ProcessPayment(decimal amount, string payerName, string referenceCode)
    {
        string txId = $"INS-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        return new PaymentResult(
            IsSuccess: true,
            TransactionId: txId,
            SummaryMessage: $"Kasko Yol Yardım Poliçesinden {amount:N0} ₺ provizyon onaylandı.",
            ProcessedAt: DateTime.Now);
    }
}
