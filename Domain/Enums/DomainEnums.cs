namespace LineAssist.Domain.Enums;

/// <summary>
/// Çekici çağrı talebinin yaşam döngüsü durumları
/// </summary>
public enum TowRequestStatus
{
    Pending = 0,       // Beklemede (Sürücü aranıyor)
    Accepted = 1,      // Sürücü kabul etti
    DriverEnRoute = 2, // Çekici müşteriye doğru yolda
    Arrived = 3,       // Çekici olay yerine ulaştı / Araç yükleniyor
    Towing = 4,        // Araç hedef noktaya çekiliyor
    Completed = 5,     // İşlem ve ödeme tamamlandı
    Cancelled = 6      // İptal edildi
}

/// <summary>
/// Çekici (kurtarıcı) araç türleri
/// </summary>
public enum TowTruckCategory
{
    StandardFlatbed = 0, // Standart Kayar Kasa (Otomobil / SUV)
    HeavyDuty = 1,       // Ağır Ticari Kurtarıcı (Kamyon / Otobüs / Karavan)
    MotoRescue = 2       // Motosiklet & Hafif Araç Özel Aparatlı Çekici
}

/// <summary>
/// Müşterinin arıza veya çekici çağırma sebebi
/// </summary>
public enum BreakdownType
{
    EngineFailure = 0,   // Motor / Mekanik Arıza
    TrafficAccident = 1, // Trafik Kazası
    FlatTire = 2,        // Lastik Patlaması / Yürüyen Aksam
    DeadBattery = 3,     // Akü / Elektrik Arızası
    OutOfFuel = 4,       // Yakıt Bitmesi
    LockedOut = 5        // Anahtar Kaybı / Kilitlenme
}

/// <summary>
/// Ödeme yöntemleri
/// </summary>
public enum PaymentMethodType
{
    CreditCard = 0,      // Kredi / Banka Kartı
    Cash = 1,            // Nakit Ödeme
    InsurancePolicy = 2  // Kasko / Yol Yardım Sigortası
}

/// <summary>
/// Müşterinin çekilecek aracının tipi
/// </summary>
public enum CustomerVehicleType
{
    Sedan = 0,
    SUV = 1,
    Motorcycle = 2,
    CommercialVan = 3,
    HeavyTruck = 4
}
