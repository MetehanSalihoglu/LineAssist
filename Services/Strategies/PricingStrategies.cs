using LineAssist.Domain.Enums;
using LineAssist.Domain.Interfaces;

namespace LineAssist.Services.Strategies;

/// <summary>
/// 1. Strateji: Standart Şehir İçi Tarifesi (Strategy Pattern & Polymorphism)
/// </summary>
public class StandardPricingStrategy : IPricingStrategy
{
    public string StrategyName => "Standart Şehir İçi Tarife";

    public decimal CalculateTotalPrice(decimal vehicleBaseFare, decimal vehiclePerKmRate, double distanceKm, BreakdownType breakdownType, bool isNightTariff)
    {
        decimal distanceCost = (decimal)distanceKm * vehiclePerKmRate;
        decimal accidentSurcharge = breakdownType == BreakdownType.TrafficAccident ? 350m : 0m; // Kaza kurtarma vinç işçiliği
        decimal subtotal = vehicleBaseFare + distanceCost + accidentSurcharge;

        if (isNightTariff)
            subtotal *= 1.20m; // Gece tarifesi %20 fark

        return Math.Round(subtotal, 0);
    }
}

/// <summary>
/// 2. Strateji: Acil / Otoyol Hızlı Müdahale Tarifesi (Öncelikli sevkiyat)
/// </summary>
public class ExpressEmergencyPricingStrategy : IPricingStrategy
{
    public string StrategyName => "Acil Otoyol Öncelikli Tarife";

    public decimal CalculateTotalPrice(decimal vehicleBaseFare, decimal vehiclePerKmRate, double distanceKm, BreakdownType breakdownType, bool isNightTariff)
    {
        decimal baseTotal = (vehicleBaseFare + ((decimal)distanceKm * vehiclePerKmRate)) * 1.25m;
        if (breakdownType == BreakdownType.TrafficAccident)
            baseTotal += 450m;
        if (isNightTariff)
            baseTotal *= 1.15m;

        return Math.Round(baseTotal, 0);
    }
}

/// <summary>
/// 3. Strateji: LineAssist Kasko / Yol Yardım Sigortalı İndirimli Tarife
/// </summary>
public class InsuranceVIPPricingStrategy : IPricingStrategy
{
    public string StrategyName => "LineAssist Kasko & VIP İndirimli Tarife";

    public decimal CalculateTotalPrice(decimal vehicleBaseFare, decimal vehiclePerKmRate, double distanceKm, BreakdownType breakdownType, bool isNightTariff)
    {
        // İlk 15 km kasko kapsamında ücretsiz, aşan kısım %50 indirimli
        double billableKm = Math.Max(0, distanceKm - 15.0);
        decimal total = (vehicleBaseFare * 0.25m) + ((decimal)billableKm * vehiclePerKmRate * 0.5m);

        return Math.Round(total, 0);
    }
}
