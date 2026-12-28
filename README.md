<div align="center">

<img src="wwwroot/images/logo.png" alt="LINE ASSIST Logo" width="150" />

# LINE ASSIST `v1.1.2`
### 7/24 Akıllı Oto Kurtarma, Yol Yardım ve Filo Yönetim Platformu — [lineassist.com.tr](https://lineassist.com.tr)

[![Website](https://img.shields.io/badge/Resmi%20Web-lineassist.com.tr-EA580C?style=for-the-badge&logo=googlechrome&logoColor=white)](https://lineassist.com.tr)
[![Version](https://img.shields.io/badge/S%C3%BCr%C3%BCm-v1.1.2-10B981?style=for-the-badge)](#)
[![.NET](https://img.shields.io/badge/.NET%20%2F%20C%23-ASP.NET%20Core-512BD4?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com/)
[![OOP](https://img.shields.io/badge/Mimari-Object%20Oriented%20Programming-0A365A?style=for-the-badge)](#nesne-tabanl%C4%B1-programlama-oop-mimarisi-ve-diyagramlar)
[![SQLite](https://img.shields.io/badge/Veritaban%C4%B1-SQLite%203-003B57?style=for-the-badge&logo=sqlite)](https://www.sqlite.org/)
[![Google Maps](https://img.shields.io/badge/Harita-Google%20Maps%20Platform-EA580C?style=for-the-badge&logo=googlemaps)](https://developers.google.com/maps)

**LINE ASSIST (`v1.1.2`)**, yolda kalan araç sahiplerini en yakın ve araç tipine uygun çekici (oto kurtarıcı) sürücüleriyle gerçek zamanlı **Google Maps** altyapısı üzerinden buluşturan; **Müşteri**, **Çekici Sürücüsü**, **Kişisel Profil** ve **Site Yöneticisi (Admin)** modüllerinden oluşan kurumsal yol yardım yazılımıdır.

[🌐 **lineassist.com.tr**](https://lineassist.com.tr) · [📥 **Windows Setup v1.1.2 (.exe) İndir**](https://github.com/MetehanSalihoglu/LineAssist/releases/tag/v1.1.2) · [📘 **Proje Raporu (.DOCX)**](docs/LineAssist_YMH219_Proje_Raporu.docx) · [📕 **Proje Raporu (.PDF)**](docs/LineAssist_YMH219_Proje_Raporu.pdf)

</div>

---

## 🌟 Öne Çıkan Özellikler

- **Gerçek Windows Masaüstü Uygulaması (`Native WinExe + DevExpress XtraForm & WebView2`):** Kurulum sonrasında harici bir web tarayıcısına (Chrome/Edge) veya konsol penceresine ihtiyaç duymadan DevExpress `XtraForm` / `GridControl` masaüstü kabuğu, kendi özel uygulama ikonu ve gömülü uygulama penceresinde doğrudan çalışır.
- **Konum Seçmeden Direkt Telefonla Çekici Çağırma (`0545 660 25 59`):** Müşteriler haritadan alış/hedef noktası seçmekle uğraşmadan tek tıkla **0545 660 25 59** acil hattını arayarak doğrudan çekici talep edebilir.
- **Google Maps Anlık Gerçek Yol Süresi (`Route.computeRoutes`):** En yakın müsait çekicinin müşteriye olan gerçek sürüş süresi ve alış-hedef arası gerçek yol süresi/mesafesi Google Maps üzerinden canlı hesaplanır.
- **İkili Veritabanı Mimarisi (`drivers.db` & `lineassist.db`):** Çekici sürücüleri ve kurtarıcı araç envanteri kendi bağımsız **`drivers.db`** veritabanında; müşteriler, çekici çağrıları ve denetim logları ise **`lineassist.db`** veritabanında izole olarak saklanır.
- **Güvenlik Sıkılaştırması & Gizli Yönetici Girişi (`info@lineassist.com.tr`):** Ana giriş ekranında yönetici paneli bağlantısı yer almaz (yalnızca yetkili kısayol ile erişilir). 256-bit kriptografik oturum anahtarı, 5 hatalı girişte Brute-Force geçici kilitleme ve IDOR koruması aktiftir.
- **Tam Elle Düzenlenebilir Envanter, Ekleme/Kaldırma ve Denetim Logları (`AuditLogs`):** Yönetici tüm çekici araç envanterini, sürücüleri, müşterileri ve talepleri ekleyebilir, doğrudan elle düzenleyebilir veya kaldırabilir; yapılan her işlem tarih, saat ve kullanıcı bilgisiyle **`AuditLogs`** tablosuna kaydedilir.

---

## 🖼️ Uygulama Ekran Görüntüleri

### 1. Başlangıç Giriş Seçim Portalı
![Başlangıç Giriş Seçim Portalı](docs/screenshots/01_giris_secimi.png)

### 2. Müşteri Giriş / Misafir Devam Et & Çekici Sürücüsü Zorunlu Giriş Ekranları
| Müşteri Girişi (Misafir / Üye / Kayıt) | Çekici Sürücüsü Zorunlu Girişi |
| :---: | :---: |
| ![Müşteri Girişi](docs/screenshots/02_musteri_giris.png) | ![Sürücü Girişi](docs/screenshots/03_surucu_giris.png) |

### 3. Müşteri Çekici Çağırma & Canlı Takip Ekranı (`customer.html`)
![Müşteri Çekici Çağırma ve Takip](docs/screenshots/06_musteri_ekrani.png)

### 4. Çekici Sürücüsü Operasyon ve Sürüş Terminali (`driver.html`)
![Çekici Sürücüsü Terminali](docs/screenshots/04_surucu_terminali.png)

### 5. Kullanıcı & Sürücü Profil Fotoğrafı ve Kişisel Bilgiler Sayfası (`profile.html`)
![Profil ve Kişisel Bilgiler](docs/screenshots/05_profil_sayfasi.png)

### 6. Kurumsal Yönetici (`info@lineassist.com.tr`) Filo, Envanter, Denetim Logları & İkili Veritabanı Merkezi
| Canlı Filo & Sürücü Ekle/Düzenle/Kaldır | Elle Düzenlenebilir Çekici Araç Envanteri |
| :---: | :---: |
| ![Admin Filo Paneli](docs/screenshots/07_admin_paneli.png) | ![Admin Envanter](docs/screenshots/07c_admin_envanter.png) |

| Sistem İşlem ve Güvenlik Logları (`AuditLogs`) | Sürücü Veritabanı (`drivers.db`) & Ana Veritabanı (`lineassist.db`) |
| :---: | :---: |
| ![Admin İşlem Logları](docs/screenshots/07d_admin_loglar.png) | ![Admin Veritabanı](docs/screenshots/07b_admin_veritabani.png) |

### 7. PDF Hizmet Fişi Çıktısı & Windows Kurulum Sihirbazı (`.exe`)
| Elektronik Hizmet Fişi (.PDF) | Windows Kurulum Sihirbazı (`LineAssist_Setup.exe`) |
| :---: | :---: |
| ![PDF Hizmet Fişi](docs/screenshots/09_pdf_hizmet_fisi.png) | ![Setup Wizard](docs/screenshots/08_setup_wizard.png) |

---

## 🧬 Nesne Tabanlı Programlama (OOP) Mimarisi ve Diyagramlar

Proje, **Nesne Tabanlı Programlama (OOP)** prensiplerini (`Abstraction`, `Inheritance`, `Polymorphism`, `Encapsulation`, `Composition`) ve endüstri standardı tasarım desenlerini (`Strategy`, `Observer`, `Repository`, `Controlled State Machine`) doğrudan iş katmanında uygular:

| OOP İlkesi / Desen | Kod Karşılığı | Açıklama |
| :--- | :--- | :--- |
| **Soyutlama (Abstraction)** | `BaseEntity`, `User`, `TowVehicle`, `ITrackable`, `IPricingStrategy`, `IPaymentProcessor` | Ortak kontratların soyut temel sınıflar ve arayüzlerle tanımlanması. |
| **Kalıtım (Inheritance)** | `Customer : User`, `Driver : User`, `AdminUser : User` ve `StandardFlatbedTruck`, `HeavyDutyTowTruck`, `MotoRescueVan : TowVehicle` | Kod tekrarını önleyen çok katmanlı sınıf mirası. |
| **Çok Biçimlilik (Polymorphism)** | `CanTowCustomerVehicle()`, `BaseOpeningFare`, `CalculateTotalPrice()`, `ProcessPayment()` | Her çekici sınıfının kendi taşıma kurallarını ve fiyat/ödeme stratejilerini ezerek (`override`) çalıştırması. |
| **Kapsülleme (Encapsulation)** | `TowRequest` (`AcceptByDriver`, `StartDrivingToPickup`, `CompleteJob`), `GeoLocation` | Alanların `private/protected set` ile korunup yalnızca doğrulamalı metotlarla güncellenmesi. |
| **Bileşim (Composition)** | `Driver *-- TowVehicle`, `Customer *-- CustomerVehicle`, `TowRequest *-- TowTimelineEntry` | Karmaşık varlıkların alt değer ve parça nesnelerinden oluşması. |

### UML Sınıf Diyagramı (Class Diagram)
![UML Class Diagram](docs/diagrams/02_uml_class.png)

### Veritabanı Varlık-İlişki (ER) Diyagramı (`SQLite 3`)
![ER Diagram](docs/diagrams/07_er_diagram.png)

<details>
<summary><strong>📊 Diğer UML & Proje Planlama Diyagramlarını Görüntüle (Use-Case, Activity, Sequence, Interaction, Gantt)</strong></summary>

#### Gantt İş Akış Diyagramı
![Gantt](docs/diagrams/01_gantt.png)

#### UML Use-Case Diyagramı
![Use Case](docs/diagrams/03_uml_usecase.png)

#### UML Activity (İş Akış) Diyagramı
![Activity](docs/diagrams/04_uml_activity.png)

#### UML Sequence (Sıralama) Diyagramı
![Sequence](docs/diagrams/05_uml_sequence.png)

#### UML Interaction (İletişim) Diyagramı
![Interaction](docs/diagrams/06_uml_interaction.png)

</details>

---

## 💻 Windows Kurulum Sihirbazı (`.exe`) ile Hızlı Kurulum

1. Depodaki [`releases/LineAssist_Setup.exe`](releases/LineAssist_Setup.exe) (veya sağdaki **GitHub Releases** sekmesindeki `LineAssist_Setup.exe`) dosyasını indirin ve çift tıklayın.
2. Kurulum klasörünü onaylayın ve **"Şimdi Kur (Install)"** butonuna tıklayın.
3. Kurulum sihirbazı masaüstünüze **LINE ASSIST** kısayolunu oluşturur ve uygulamayı masaüstü penceresinde otomatik olarak başlatır.

### Kaynak Koddan Geliştirici Olarak Çalıştırma

```powershell
git clone https://github.com/MetehanSalihoglu/LineAssist.git
cd LineAssist
dotnet run
```

Kurumsal web portalı **https://lineassist.com.tr** alan adıyla uyumlu çalışır; masaüstü uygulaması (`LineAssist.exe` `v1.1.2`) ise gömülü yerel uygulama motoru üzerinden doğrudan masaüstü penceresinde açılır. Google Maps canlı harita, Geocoding ve Routes servislerini kendi Google hesabınızla etkinleştirmek için **Kurumsal Yönetici Paneli -> Google Maps Hesap Ayarları** sekmesinden veya `GOOGLE_MAPS_API_KEY` ortam değişkeniyle API anahtarınızı tanımlayabilirsiniz.

---

## 📁 Proje Dizin Yapısı

```text
LineAssist/
├── Controllers/
│   └── LineAssistApiController.cs      # Kimlik Doğrulama, Müşteri, Sürücü, Profil ve Admin REST API
├── Data/
│   └── LineAssistSqliteRepository.cs   # SQLite 3 Kalıcı İlişkisel Veritabanı Katmanı
├── Domain/
│   ├── Entities/
│   │   ├── BaseEntity.cs               # Soyut temel varlık sınıfı
│   │   ├── Users.cs                    # User, Customer, Driver, AdminUser, CustomerVehicle
│   │   ├── TowVehicles.cs              # TowVehicle, StandardFlatbedTruck, HeavyDutyTowTruck, MotoRescueVan
│   │   └── TowRequest.cs               # Kapsüllenmiş çekici çağrı yaşam döngüsü (State Machine)
│   ├── Enums/DomainEnums.cs            # Durum, araç kategorisi, arıza ve ödeme enum tanımları
│   ├── Interfaces/DomainInterfaces.cs  # ITrackable, IPricingStrategy, IPaymentProcessor, INotificationObserver
│   └── ValueObjects/GeoLocation.cs     # Haversine yol mesafesi hesaplayan konum değer nesnesi
├── Services/
│   ├── LineAssistDispatchService.cs    # Merkezi operasyon, eşleştirme ve oturum servisi
│   ├── Notifications/                  # Observer tabanlı canlı bildirim merkezi
│   ├── Payments/                       # Polimorfik ödeme işlemcileri (Kart, Nakit, Kasko)
│   └── Strategies/                     # Polimorfik fiyatlandırma stratejileri
├── installer/LineAssistSetup/          # Windows Forms grafik kurulum sihirbazı (LineAssist_Setup.exe)
├── releases/LineAssist_Setup.exe       # Tek tıkla kurulabilir son kullanıcı Setup (.exe) paketi
├── docs/                               # YMH219 Proje Raporu (.docx / .pdf), ekran görüntüleri ve UML diyagramları
├── wwwroot/                            # Müşteri, Sürücü, Profil ve Yönetici web arayüzleri
└── Program.cs & DesktopMainWindow.cs   # DevExpress XtraForm masaüstü kabuğu ve uygulama giriş noktası
```

---

## 📄 Akademik Dokümantasyon & Lisans

- **Kurumsal Web Alan Adı:** [https://lineassist.com.tr](https://lineassist.com.tr) (`info@lineassist.com.tr` • `0545 660 25 59`)
- **Uygulama Sürümü:** `v1.1.2`
- **Akademik Rapor:** Fırat Üniversitesi Teknoloji Fakültesi Yazılım Mühendisliği Bölümü *YMH219 – Nesne Tabanlı Programlama* dersi proje raporu [`docs/LineAssist_YMH219_Proje_Raporu.docx`](docs/LineAssist_YMH219_Proje_Raporu.docx) ve [`docs/LineAssist_YMH219_Proje_Raporu.pdf`](docs/LineAssist_YMH219_Proje_Raporu.pdf) dosyalarında yer almaktadır.
- **Geliştirici:** **Metehan SALİHOĞLU**
- **Lisans:** [MIT License](LICENSE)
