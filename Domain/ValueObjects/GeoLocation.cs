namespace LineAssist.Domain.ValueObjects;

/// <summary>
/// Coğrafi konum değer nesnesi (Value Object & Encapsulation).
/// Haversine formülü ile iki konum arasındaki gerçek kuş uçuşu / yol mesafesini hesaplar.
/// </summary>
public class GeoLocation
{
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public string Address { get; private set; }

    public GeoLocation(double latitude, double longitude, string address = "")
    {
        if (latitude < -90 || latitude > 90)
            throw new ArgumentOutOfRangeException(nameof(latitude), "Enlem -90 ile 90 arasında olmalıdır.");
        if (longitude < -180 || longitude > 180)
            throw new ArgumentOutOfRangeException(nameof(longitude), "Boylam -180 ile 180 arasında olmalıdır.");

        Latitude = Math.Round(latitude, 6);
        Longitude = Math.Round(longitude, 6);
        Address = string.IsNullOrWhiteSpace(address) ? $"{Latitude:F4}, {Longitude:F4}" : address.Trim();
    }

    /// <summary>
    /// İki koordinat arasındaki tahmini sürüş mesafesini (km) hesaplar (Haversine * 1.28 şehir içi yol katsayısı).
    /// </summary>
    public double CalculateRoadDistanceKm(GeoLocation target)
    {
        const double EarthRadiusKm = 6371.0;
        double dLat = DegreesToRadians(target.Latitude - Latitude);
        double dLon = DegreesToRadians(target.Longitude - Longitude);

        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(DegreesToRadians(Latitude)) * Math.Cos(DegreesToRadians(target.Latitude)) *
                   Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        double straightDistance = EarthRadiusKm * c;

        // Şehir içi yol kıvrım katsayısı (1.28) ve minimum 1.5 km mesafe
        return Math.Max(1.5, Math.Round(straightDistance * 1.28, 2));
    }

    /// <summary>
    /// Harita simülasyonu için mevcut konumdan hedefe doğru belirli bir oranda ilerlemiş yeni konum üretir.
    /// </summary>
    public GeoLocation MoveTowards(GeoLocation target, double stepRatio, string currentAddressLabel = "")
    {
        double ratio = Math.Clamp(stepRatio, 0.0, 1.0);
        double newLat = Latitude + (target.Latitude - Latitude) * ratio;
        double newLng = Longitude + (target.Longitude - Longitude) * ratio;
        return new GeoLocation(newLat, newLng, string.IsNullOrWhiteSpace(currentAddressLabel) ? Address : currentAddressLabel);
    }

    private static double DegreesToRadians(double degrees) => degrees * Math.PI / 180.0;
}
