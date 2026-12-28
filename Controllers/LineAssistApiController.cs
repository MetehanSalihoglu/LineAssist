using LineAssist.Domain.Entities;
using LineAssist.Domain.Enums;
using LineAssist.Services;
using Microsoft.AspNetCore.Mvc;

namespace LineAssist.Controllers;

[ApiController]
[Route("api")]
public class LineAssistApiController : ControllerBase
{
    private readonly LineAssistDispatchService _service;
    private readonly IWebHostEnvironment _env;

    public LineAssistApiController(LineAssistDispatchService service, IWebHostEnvironment env)
    {
        _service = service;
        _env = env;
    }

    private string? GetBearerToken()
    {
        string? header = Request.Headers["X-LineAssist-Token"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(header)) return header.Trim();

        string? auth = Request.Headers.Authorization.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return auth["Bearer ".Length..].Trim();

        return null;
    }

    // ==================== CONFIG & DESTEK HATTI ====================

    [HttpGet("config/maps")]
    public IActionResult GetMapsConfig()
    {
        string key = _service.GetGoogleMapsApiKey();
        return Ok(new
        {
            version = LineAssistDispatchService.AppVersion,
            domain = LineAssistDispatchService.CorporateDomainLabel,
            websiteUrl = LineAssistDispatchService.CorporateDomainUrl,
            hasApiKey = !string.IsNullOrWhiteSpace(key),
            apiKey = key,
            supportPhone = LineAssistDispatchService.CorporateSupportPhone,
            supportTelHref = LineAssistDispatchService.CorporateSupportTelHref
        });
    }

    // ==================== KİMLİK DOĞRULAMA (AUTH) ====================

    [HttpGet("auth/me")]
    public IActionResult GetCurrentSession()
    {
        var session = _service.ValidateSession(GetBearerToken());
        if (session == null) return Unauthorized(new { error = "Oturum bulunamadı veya süresi doldu." });
        return Ok(session);
    }

    [HttpPost("auth/logout")]
    public IActionResult Logout()
    {
        _service.Logout(GetBearerToken());
        return Ok(new { ok = true });
    }

    [HttpPost("auth/customer/guest")]
    public IActionResult GuestCustomerLogin([FromBody] GuestLoginDto dto)
    {
        try
        {
            var (session, customer) = _service.LoginAsGuestCustomer(dto.FullName, dto.PhoneNumber);
            return Ok(new { session, profile = MapCustomer(customer) });
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("auth/customer/register")]
    public IActionResult RegisterCustomer([FromBody] CustomerRegisterDto dto)
    {
        try
        {
            var (session, customer) = _service.RegisterCustomer(
                dto.FullName, dto.PhoneNumber, dto.Email, dto.Password,
                dto.VehiclePlate, dto.VehicleModel, dto.VehicleType);
            return Ok(new { session, profile = MapCustomer(customer) });
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("auth/customer/login")]
    public IActionResult LoginCustomer([FromBody] LoginDto dto)
    {
        try
        {
            var (session, customer) = _service.LoginCustomer(dto.Identifier, dto.Password);
            return Ok(new { session, profile = MapCustomer(customer) });
        }
        catch (UnauthorizedAccessException ex) { return Unauthorized(new { error = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("auth/driver/login")]
    public IActionResult LoginDriver([FromBody] LoginDto dto)
    {
        try
        {
            var (session, driver) = _service.LoginDriver(dto.Identifier, dto.Password);
            return Ok(new { session, profile = MapDriver(driver) });
        }
        catch (UnauthorizedAccessException ex) { return Unauthorized(new { error = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("auth/admin/login")]
    public IActionResult LoginAdmin([FromBody] LoginDto dto)
    {
        try
        {
            var (session, admin) = _service.LoginAdmin(dto.Identifier, dto.Password);
            return Ok(new { session, profile = MapAdmin(admin) });
        }
        catch (UnauthorizedAccessException ex) { return Unauthorized(new { error = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    // ==================== KULLANICI & SÜRÜCÜ PROFİL API'LERİ ====================

    [HttpGet("profile")]
    public IActionResult GetMyProfile()
    {
        var session = _service.ValidateSession(GetBearerToken());
        if (session == null) return Unauthorized(new { error = "Oturum gerekli." });

        try
        {
            var user = _service.GetRequiredUser(session.UserId, session.Role);
            return Ok(new { session, role = session.Role, profile = MapAnyUserProfile(user) });
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPut("profile")]
    public IActionResult UpdateMyProfile([FromBody] UpdateProfileInput input)
    {
        var session = _service.ValidateSession(GetBearerToken());
        if (session == null) return Unauthorized(new { error = "Oturum gerekli." });

        try
        {
            var updated = _service.UpdateUserProfile(session.UserId, session.Role, input);
            var refreshedSession = _service.ValidateSession(GetBearerToken());
            return Ok(new { session = refreshedSession, role = session.Role, profile = MapAnyUserProfile(updated) });
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("profile/photo")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> UploadProfilePhoto(IFormFile? file)
    {
        var session = _service.ValidateSession(GetBearerToken());
        if (session == null) return Unauthorized(new { error = "Oturum gerekli." });

        if (file == null || file.Length == 0)
            return BadRequest(new { error = "Lütfen geçerli bir görsel dosyası seçin." });
        if (file.Length > 5 * 1024 * 1024)
            return BadRequest(new { error = "Profil fotoğrafı en fazla 5 MB olabilir." });

        string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        string[] allowed = [".jpg", ".jpeg", ".png", ".webp", ".gif"];
        if (!allowed.Contains(ext))
            return BadRequest(new { error = "Yalnızca JPG, PNG, WEBP veya GIF formatında fotoğraf yükleyebilirsiniz." });

        try
        {
            string avatarDir = Path.Combine(_env.WebRootPath, "uploads", "avatars");
            Directory.CreateDirectory(avatarDir);

            string fileName = $"{session.UserId:N}_{DateTime.Now:yyyyMMddHHmmss}{ext}";
            string fullPath = Path.Combine(avatarDir, fileName);

            await using (var stream = System.IO.File.Create(fullPath))
            {
                await file.CopyToAsync(stream);
            }

            string publicUrl = $"/uploads/avatars/{fileName}";
            var updated = _service.UpdateUserPhoto(session.UserId, session.Role, publicUrl);
            var refreshedSession = _service.ValidateSession(GetBearerToken());

            return Ok(new { photoUrl = publicUrl, session = refreshedSession, profile = MapAnyUserProfile(updated) });
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpDelete("profile/photo")]
    public IActionResult RemoveProfilePhoto()
    {
        var session = _service.ValidateSession(GetBearerToken());
        if (session == null) return Unauthorized(new { error = "Oturum gerekli." });

        var updated = _service.UpdateUserPhoto(session.UserId, session.Role, null);
        var refreshedSession = _service.ValidateSession(GetBearerToken());
        return Ok(new { session = refreshedSession, profile = MapAnyUserProfile(updated) });
    }

    [HttpPost("profile/password")]
    public IActionResult ChangeMyPassword([FromBody] ChangePasswordDto dto)
    {
        var session = _service.ValidateSession(GetBearerToken());
        if (session == null) return Unauthorized(new { error = "Oturum gerekli." });

        try
        {
            _service.ChangeUserPassword(session.UserId, session.Role, dto.CurrentPassword ?? "", dto.NewPassword);
            return Ok(new { ok = true, message = "Şifreniz başarıyla güncellendi." });
        }
        catch (UnauthorizedAccessException ex) { return Unauthorized(new { error = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("profile/vehicles")]
    public IActionResult AddMyVehicle([FromBody] AddVehicleDto dto)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Customer");
        if (session == null) return Unauthorized(new { error = "Araç eklemek için müşteri oturumu gerekli." });

        try
        {
            var updated = _service.AddCustomerVehicle(session.UserId, dto.PlateNumber, dto.BrandAndModel, dto.VehicleType, dto.Color ?? "Belirtilmedi");
            return Ok(MapCustomer(updated));
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpDelete("profile/vehicles/{vehicleId:guid}")]
    public IActionResult DeleteMyVehicle(Guid vehicleId)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Customer");
        if (session == null) return Unauthorized(new { error = "Müşteri oturumu gerekli." });

        try
        {
            var updated = _service.RemoveCustomerVehicle(session.UserId, vehicleId);
            return Ok(MapCustomer(updated));
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    // ==================== MÜŞTERİ SAYFASI API'LERİ ====================

    [HttpGet("customer/dashboard")]
    public IActionResult GetCustomerDashboard()
    {
        var session = _service.ValidateSession(GetBearerToken(), "Customer");
        if (session == null) return Unauthorized(new { error = "Müşteri oturumu gerekli." });

        var customer = _service.GetCustomerById(session.UserId);
        if (customer == null) return NotFound(new { error = "Müşteri kaydı bulunamadı." });

        var myRequests = _service.GetCustomerRequests(customer.Id).Select(MapRequestForCustomer);
        return Ok(new
        {
            customer = MapCustomer(customer),
            requests = myRequests,
            supportPhone = LineAssistDispatchService.CorporateSupportPhone,
            supportTelHref = LineAssistDispatchService.CorporateSupportTelHref
        });
    }

    [HttpPost("customer/quote")]
    public IActionResult GetCustomerQuote([FromBody] QuoteRequestDto dto)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Customer");
        if (session == null) return Unauthorized(new { error = "Müşteri oturumu gerekli." });

        try
        {
            var customer = _service.GetCustomerById(session.UserId);
            bool useIns = dto.UseInsuranceTariff && (customer?.HasInsuranceCoverage ?? false);
            var quote = _service.CalculateQuote(
                dto.PickupLat, dto.PickupLng,
                dto.DropoffLat, dto.DropoffLng,
                dto.GoogleRouteDistanceKm,
                dto.TruckCategory,
                dto.BreakdownType,
                dto.IsExpress,
                useIns,
                dto.IsNightTariff);

            return Ok(quote);
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("customer/requests")]
    public IActionResult CreateCustomerRequest([FromBody] CreateTowRequestInput input)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Customer");
        if (session == null) return Unauthorized(new { error = "Çekici çağırmak için müşteri veya misafir girişi yapmalısınız." });

        try
        {
            var created = _service.CreateTowRequest(session.UserId, input);
            return Ok(MapRequestForCustomer(created));
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("customer/requests/phone-call")]
    public IActionResult CreateDirectPhoneCall([FromBody] PhoneCallRequestDto? dto)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Customer");
        if (session == null) return Unauthorized(new { error = "Müşteri oturumu gerekli." });

        try
        {
            var created = _service.CreateDirectPhoneCallRequest(session.UserId, dto?.Note);
            return Ok(MapRequestForCustomer(created));
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("customer/requests/{requestId:guid}/cancel")]
    public IActionResult CancelCustomerRequest(Guid requestId, [FromBody] CancelRequestDto dto)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Customer");
        if (session == null) return Unauthorized(new { error = "Müşteri oturumu gerekli." });

        try
        {
            var updated = _service.CancelCustomerOwnedRequest(requestId, session.UserId, dto.Reason ?? "Müşteri tarafından iptal edildi.");
            return Ok(MapRequestForCustomer(updated));
        }
        catch (UnauthorizedAccessException ex) { return Unauthorized(new { error = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("customer/requests/{requestId:guid}/rate")]
    public IActionResult RateDriver(Guid requestId, [FromBody] RateRequestDto dto)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Customer");
        if (session == null) return Unauthorized(new { error = "Müşteri oturumu gerekli." });

        try
        {
            var updated = _service.RateCompletedRequest(requestId, session.UserId, dto.Score, dto.Comment ?? "Teşekkürler!");
            return Ok(MapRequestForCustomer(updated));
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    // ==================== SÜRÜCÜ SAYFASI API'LERİ ====================

    [HttpGet("driver/dashboard")]
    public IActionResult GetDriverDashboard()
    {
        var session = _service.ValidateSession(GetBearerToken(), "Driver");
        if (session == null) return Unauthorized(new { error = "Çekici sürücü girişi zorunludur." });

        var driver = _service.GetDriverById(session.UserId);
        if (driver == null) return NotFound(new { error = "Sürücü bulunamadı." });

        var allReqs = _service.GetAllRequests();
        var activeMission = allReqs.FirstOrDefault(r =>
            r.AssignedDriver?.Id == driver.Id &&
            r.Status is not (TowRequestStatus.Completed or TowRequestStatus.Cancelled));

        var pendingRequests = allReqs
            .Where(r => r.Status == TowRequestStatus.Pending)
            .Select(r => MapRequestForDriver(r, driver))
            .ToList();

        var myCompleted = allReqs
            .Where(r => r.AssignedDriver?.Id == driver.Id && r.Status == TowRequestStatus.Completed)
            .Select(r => MapRequestForDriver(r, driver))
            .ToList();

        return Ok(new
        {
            driver = MapDriver(driver),
            activeMission = activeMission == null ? null : MapRequestForDriver(activeMission, driver),
            pendingRequests,
            completedRequests = myCompleted
        });
    }

    [HttpPost("driver/duty")]
    public IActionResult ToggleDuty([FromBody] ToggleDutyDto dto)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Driver");
        if (session == null) return Unauthorized(new { error = "Sürücü oturumu gerekli." });

        try { return Ok(MapDriver(_service.ToggleDriverDuty(session.UserId, dto.IsOnDuty))); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("driver/location")]
    public IActionResult UpdateDriverLocation([FromBody] UpdateLocationDto dto)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Driver");
        if (session == null) return Unauthorized(new { error = "Sürücü oturumu gerekli." });

        try { return Ok(MapDriver(_service.UpdateDriverLiveLocation(session.UserId, dto.Lat, dto.Lng, dto.Address))); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("driver/requests/{requestId:guid}/accept")]
    public IActionResult DriverAcceptRequest(Guid requestId)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Driver");
        if (session == null) return Unauthorized(new { error = "Sürücü girişi zorunludur." });

        try
        {
            var driver = _service.GetDriverById(session.UserId)!;
            var updated = _service.AcceptRequest(requestId, session.UserId);
            return Ok(MapRequestForDriver(updated, driver));
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("driver/requests/{requestId:guid}/advance")]
    public IActionResult DriverAdvanceMission(Guid requestId, [FromBody] AdvanceMissionDto dto)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Driver");
        if (session == null) return Unauthorized(new { error = "Sürücü girişi zorunludur." });

        try
        {
            var driver = _service.GetDriverById(session.UserId)!;
            var updated = _service.AdvanceDriverMission(requestId, session.UserId, dto.Action);
            return Ok(MapRequestForDriver(updated, driver));
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    // ==================== SİTE YÖNETİCİSİ (ADMIN) PANELİ TAM CRUD & AUDIT LOG API'LERİ ====================

    [HttpGet("admin/overview")]
    public IActionResult GetAdminOverview()
    {
        var session = _service.ValidateSession(GetBearerToken(), "Admin");
        if (session == null) return Unauthorized(new { error = "Yönetici yetkisi gerekli." });

        var admin = _service.GetAdminById(session.UserId);
        var drivers = _service.GetAllDrivers();
        var customers = _service.GetAllCustomers();
        var vehicles = _service.GetAllVehicles();
        var requests = _service.GetAllRequests();
        var auditLogs = _service.GetAuditLogs(200);

        decimal totalRevenue = requests
            .Where(r => r.Status == TowRequestStatus.Completed)
            .Sum(r => r.FinalPrice ?? r.EstimatedPrice);

        return Ok(new
        {
            adminProfile = admin == null ? null : MapAdmin(admin),
            kpis = new
            {
                totalFleetVehicles = vehicles.Count,
                totalDrivers = drivers.Count,
                availableDrivers = drivers.Count(d => d.IsOnDuty && d.IsAvailable),
                busyDrivers = drivers.Count(d => d.IsOnDuty && !d.IsAvailable),
                totalCustomers = customers.Count(c => !c.IsGuest),
                guestCustomers = customers.Count(c => c.IsGuest),
                totalRequests = requests.Count,
                activeRequests = requests.Count(r => r.Status is not (TowRequestStatus.Completed or TowRequestStatus.Cancelled)),
                completedRequests = requests.Count(r => r.Status == TowRequestStatus.Completed),
                totalAuditLogs = auditLogs.Count,
                totalRevenue
            },
            fleetDrivers = drivers.Select(MapDriver),
            vehicles = vehicles.Select(MapVehicle),
            customers = customers.Select(MapCustomer),
            requests = requests.Select(MapRequestForAdmin),
            auditLogs = auditLogs.Select(l => new
            {
                l.Id,
                l.ActionType,
                l.EntityName,
                l.EntityId,
                l.ActorEmail,
                l.Summary,
                l.Details,
                createdAt = l.CreatedAt.ToString("dd.MM.yyyy HH:mm:ss")
            }),
            notifications = _service.GetNotifications(),
            database = _service.GetRawDatabaseSnapshot(),
            hasGoogleMapsKey = !string.IsNullOrWhiteSpace(_service.GetGoogleMapsApiKey())
        });
    }

    // --- ÇEKİCİ ARAÇ ENVANTERİ CRUD ---
    [HttpPost("admin/vehicles")]
    public IActionResult AdminCreateVehicle([FromBody] AdminVehicleInput input)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Admin");
        if (session == null) return Unauthorized(new { error = "Yönetici yetkisi gerekli." });

        try { return Ok(MapVehicle(_service.CreateTowVehicleByAdmin(input, session.Email))); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPut("admin/vehicles/{vehicleId:guid}")]
    public IActionResult AdminUpdateVehicle(Guid vehicleId, [FromBody] AdminVehicleInput input)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Admin");
        if (session == null) return Unauthorized(new { error = "Yönetici yetkisi gerekli." });

        try { return Ok(MapVehicle(_service.UpdateTowVehicleByAdmin(vehicleId, input, session.Email))); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpDelete("admin/vehicles/{vehicleId:guid}")]
    public IActionResult AdminDeleteVehicle(Guid vehicleId)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Admin");
        if (session == null) return Unauthorized(new { error = "Yönetici yetkisi gerekli." });

        try
        {
            _service.DeleteTowVehicleByAdmin(vehicleId, session.Email);
            return Ok(new { ok = true });
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    // --- SÜRÜCÜ CRUD ---
    [HttpPost("admin/drivers")]
    public IActionResult AdminAddDriver([FromBody] AdminCreateDriverInput input)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Admin");
        if (session == null) return Unauthorized(new { error = "Yönetici yetkisi gerekli." });

        try { return Ok(MapDriver(_service.RegisterDriverByAdmin(input, session.Email))); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPut("admin/drivers/{driverId:guid}")]
    public IActionResult AdminUpdateDriver(Guid driverId, [FromBody] AdminUpdateDriverInput input)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Admin");
        if (session == null) return Unauthorized(new { error = "Yönetici yetkisi gerekli." });

        try { return Ok(MapDriver(_service.UpdateDriverByAdmin(driverId, input, session.Email))); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpDelete("admin/drivers/{driverId:guid}")]
    public IActionResult AdminDeleteDriver(Guid driverId, [FromQuery] bool alsoDeleteTruck = false)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Admin");
        if (session == null) return Unauthorized(new { error = "Yönetici yetkisi gerekli." });

        try
        {
            _service.DeleteDriverByAdmin(driverId, alsoDeleteTruck, session.Email);
            return Ok(new { ok = true });
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    // --- MÜŞTERİ CRUD ---
    [HttpPut("admin/customers/{customerId:guid}")]
    public IActionResult AdminUpdateCustomer(Guid customerId, [FromBody] AdminUpdateCustomerInput input)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Admin");
        if (session == null) return Unauthorized(new { error = "Yönetici yetkisi gerekli." });

        try { return Ok(MapCustomer(_service.UpdateCustomerByAdmin(customerId, input, session.Email))); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpDelete("admin/customers/{customerId:guid}")]
    public IActionResult AdminDeleteCustomer(Guid customerId)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Admin");
        if (session == null) return Unauthorized(new { error = "Yönetici yetkisi gerekli." });

        try
        {
            _service.DeleteCustomerByAdmin(customerId, session.Email);
            return Ok(new { ok = true });
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    // --- ÇEKİCİ TALEPLERİ CRUD ---
    [HttpPut("admin/requests/{requestId:guid}")]
    public IActionResult AdminUpdateRequest(Guid requestId, [FromBody] AdminUpdateRequestInput input)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Admin");
        if (session == null) return Unauthorized(new { error = "Yönetici yetkisi gerekli." });

        try { return Ok(MapRequestForAdmin(_service.UpdateRequestByAdmin(requestId, input, session.Email))); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpDelete("admin/requests/{requestId:guid}")]
    public IActionResult AdminDeleteRequest(Guid requestId)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Admin");
        if (session == null) return Unauthorized(new { error = "Yönetici yetkisi gerekli." });

        try
        {
            _service.DeleteRequestByAdmin(requestId, session.Email);
            return Ok(new { ok = true });
        }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("admin/settings/maps-key")]
    public IActionResult AdminSaveMapsKey([FromBody] SaveMapsKeyDto dto)
    {
        var session = _service.ValidateSession(GetBearerToken(), "Admin");
        if (session == null) return Unauthorized(new { error = "Yönetici yetkisi gerekli." });

        _service.SaveGoogleMapsApiKey(dto.ApiKey, session.Email);
        return Ok(new { ok = true, hasApiKey = !string.IsNullOrWhiteSpace(dto.ApiKey) });
    }

    // ==================== MAPPERS ====================

    private static object MapVehicle(TowVehicle v) => new
    {
        v.Id,
        v.PlateNumber,
        v.BrandModel,
        v.Category,
        v.CategoryDisplayName,
        v.MaxTonnage,
        v.BaseOpeningFare,
        v.PerKilometerRate,
        v.HasHydraulicWinch,
        specs = v.GetVehicleSpecsSummary(),
        createdAt = v.CreatedAt.ToString("dd.MM.yyyy HH:mm")
    };

    private static object MapAnyUserProfile(User u) => u switch
    {
        Customer c => MapCustomer(c),
        Driver d => MapDriver(d),
        AdminUser a => MapAdmin(a),
        _ => new { u.Id, u.FullName, u.PhoneNumber, u.Email }
    };

    private static object MapAdmin(AdminUser a) => new
    {
        a.Id, a.FullName, a.PhoneNumber, a.Email, a.Title, a.RoleName,
        a.ProfilePhotoUrl, a.NationalId, a.BirthDate, a.City, a.AddressDetail,
        a.EmergencyContact, a.BloodGroup, a.Bio,
        createdAt = a.CreatedAt.ToString("dd.MM.yyyy HH:mm")
    };

    private static object MapCustomer(Customer c) => new
    {
        c.Id, c.FullName, c.PhoneNumber,
        email = c.IsGuest ? "" : c.Email,
        c.IsGuest, c.RoleName,
        greeting = c.GetDashboardGreeting(),
        c.ProfilePhotoUrl, c.NationalId, c.BirthDate, c.City, c.AddressDetail,
        c.EmergencyContact, c.BloodGroup, c.Bio,
        c.HasInsuranceCoverage, c.InsurancePolicyNumber, c.CompletedRidesCount,
        createdAt = c.CreatedAt.ToString("dd.MM.yyyy HH:mm"),
        vehicles = c.RegisteredVehicles.Select(v => new
        {
            v.Id, v.PlateNumber, v.BrandAndModel, v.VehicleType,
            vehicleTypeName = GetCustomerVehicleTypeLabel(v.VehicleType), v.Color
        })
    };

    private static object MapDriver(Driver d) => new
    {
        d.Id, d.FullName, d.PhoneNumber, d.Email, d.RoleName,
        d.ProfilePhotoUrl, d.NationalId, d.BirthDate, d.City, d.AddressDetail,
        d.EmergencyContact, d.BloodGroup, d.Bio,
        d.LicenseCode, d.IbanNumber, d.ExperienceYears,
        d.IsAvailable, d.IsOnDuty, d.WalletBalance, d.TotalCompletedJobs,
        d.AverageRating, d.RatingCount,
        createdAt = d.CreatedAt.ToString("dd.MM.yyyy HH:mm"),
        currentLocation = d.CurrentLocation,
        lastLocationUpdate = d.LastLocationUpdate.ToString("HH:mm:ss"),
        truck = new
        {
            d.AssignedTruck.Id,
            d.AssignedTruck.PlateNumber,
            d.AssignedTruck.BrandModel,
            d.AssignedTruck.Category,
            d.AssignedTruck.CategoryDisplayName,
            d.AssignedTruck.MaxTonnage,
            d.AssignedTruck.BaseOpeningFare,
            d.AssignedTruck.PerKilometerRate,
            d.AssignedTruck.HasHydraulicWinch,
            specsSummary = d.AssignedTruck.GetVehicleSpecsSummary()
        }
    };

    private static object MapRequestForCustomer(TowRequest r) => new
    {
        r.Id, r.RequestCode,
        createdAt = r.CreatedAt.ToString("dd.MM.yyyy HH:mm"),
        statusKey = r.Status.ToString(),
        statusText = GetStatusLabel(r.Status),
        r.CustomerVehiclePlate, r.CustomerVehicleModel,
        customerVehicleTypeName = GetCustomerVehicleTypeLabel(r.CustomerVehicleType),
        requestedTruckCategoryName = GetTruckCategoryLabel(r.RequestedTruckCategory),
        breakdownTypeName = GetBreakdownLabel(r.BreakdownType),
        r.CustomerNotes, r.PickupLocation, r.PickupSelectionMode,
        r.DropoffLocation, r.DropoffSelectionMode,
        r.TowingDistanceKm, r.DriverApproachDistanceKm,
        r.EstimatedPrice, r.FinalPrice, r.AppliedPricingStrategy,
        paymentMethodName = GetPaymentMethodLabel(r.PaymentMethod),
        r.IsPaid, r.DriverRatingScore, r.DriverReviewComment,
        assignedDriver = r.AssignedDriver == null ? null : new
        {
            r.AssignedDriver.FullName,
            r.AssignedDriver.PhoneNumber,
            r.AssignedDriver.ProfilePhotoUrl,
            r.AssignedDriver.AverageRating,
            r.AssignedDriver.CurrentLocation,
            truckPlate = r.AssignedDriver.AssignedTruck.PlateNumber,
            truckModel = r.AssignedDriver.AssignedTruck.BrandModel,
            truckCategoryName = r.AssignedDriver.AssignedTruck.CategoryDisplayName
        },
        timeline = r.Timeline.Select(t => new
        {
            t.Title, t.Description, time = t.Timestamp.ToString("HH:mm:ss")
        })
    };

    private static object MapRequestForDriver(TowRequest r, Driver viewerDriver) => new
    {
        r.Id, r.RequestCode,
        createdAt = r.CreatedAt.ToString("dd.MM.yyyy HH:mm"),
        statusKey = r.Status.ToString(),
        statusText = GetStatusLabel(r.Status),
        isCompatibleWithMyTruck = viewerDriver.AssignedTruck.CanTowCustomerVehicle(r.CustomerVehicleType),
        distanceFromDriverKm = viewerDriver.CurrentLocation.CalculateRoadDistanceKm(r.PickupLocation),
        customer = new
        {
            r.Customer.FullName, r.Customer.PhoneNumber, r.Customer.ProfilePhotoUrl, r.Customer.IsGuest
        },
        r.CustomerVehiclePlate, r.CustomerVehicleModel,
        customerVehicleTypeName = GetCustomerVehicleTypeLabel(r.CustomerVehicleType),
        requestedTruckCategoryName = GetTruckCategoryLabel(r.RequestedTruckCategory),
        breakdownTypeName = GetBreakdownLabel(r.BreakdownType),
        r.CustomerNotes, r.PickupLocation, r.PickupSelectionMode,
        r.DropoffLocation, r.DropoffSelectionMode,
        r.TowingDistanceKm, r.EstimatedPrice, r.FinalPrice,
        paymentMethodName = GetPaymentMethodLabel(r.PaymentMethod),
        r.DriverRatingScore, r.DriverReviewComment
    };

    private static object MapRequestForAdmin(TowRequest r) => new
    {
        r.Id, r.RequestCode,
        createdAt = r.CreatedAt.ToString("dd.MM.yyyy HH:mm"),
        status = (int)r.Status,
        statusKey = r.Status.ToString(),
        statusText = GetStatusLabel(r.Status),
        customerName = r.Customer.FullName,
        customerPhone = r.Customer.PhoneNumber,
        customerPhoto = r.Customer.ProfilePhotoUrl,
        customerIsGuest = r.Customer.IsGuest,
        driverName = r.AssignedDriver?.FullName,
        driverTruckPlate = r.AssignedDriver?.AssignedTruck.PlateNumber,
        r.CustomerVehiclePlate, r.CustomerVehicleModel,
        customerVehicleTypeName = GetCustomerVehicleTypeLabel(r.CustomerVehicleType),
        requestedTruckCategoryName = GetTruckCategoryLabel(r.RequestedTruckCategory),
        breakdownTypeName = GetBreakdownLabel(r.BreakdownType),
        r.CustomerNotes,
        r.PickupLocation, r.PickupSelectionMode,
        r.DropoffLocation, r.DropoffSelectionMode,
        r.TowingDistanceKm, r.EstimatedPrice, r.FinalPrice,
        paymentMethodName = GetPaymentMethodLabel(r.PaymentMethod),
        r.IsPaid, r.PaymentTransactionId, r.DriverRatingScore
    };

    private static string GetStatusLabel(TowRequestStatus s) => s switch
    {
        TowRequestStatus.Pending => "Sürücü Bekleniyor",
        TowRequestStatus.Accepted => "Sürücü Kabul Etti",
        TowRequestStatus.DriverEnRoute => "Çekici Müşteriye Geliyor",
        TowRequestStatus.Arrived => "Çekici Olay Yerinde (Yükleniyor)",
        TowRequestStatus.Towing => "Araç Hedefe Çekiliyor",
        TowRequestStatus.Completed => "Teslimat Tamamlandı",
        TowRequestStatus.Cancelled => "İptal Edildi",
        _ => s.ToString()
    };

    private static string GetBreakdownLabel(BreakdownType b) => b switch
    {
        BreakdownType.EngineFailure => "Motor / Şanzıman Arızası",
        BreakdownType.TrafficAccident => "Trafik Kazası Kurtarma",
        BreakdownType.FlatTire => "Lastik / Yürüyen Aksam Hasarı",
        BreakdownType.DeadBattery => "Akü / Elektrik Arızası",
        BreakdownType.OutOfFuel => "Yakıt Bitmesi",
        BreakdownType.LockedOut => "Anahtar Kaybı / Kilitli Araç",
        _ => b.ToString()
    };

    private static string GetTruckCategoryLabel(TowTruckCategory c) => c switch
    {
        TowTruckCategory.StandardFlatbed => "Kayar Kasa Oto Kurtarıcı",
        TowTruckCategory.HeavyDuty => "Ağır Hizmet & Vinçli Kurtarıcı",
        TowTruckCategory.MotoRescue => "Motosiklet Özel Kurtarıcı",
        _ => c.ToString()
    };

    private static string GetCustomerVehicleTypeLabel(CustomerVehicleType v) => v switch
    {
        CustomerVehicleType.Sedan => "Binek Otomobil (Sedan/HB)",
        CustomerVehicleType.SUV => "SUV / 4x4 Arazi Aracı",
        CustomerVehicleType.Motorcycle => "Motosiklet",
        CustomerVehicleType.CommercialVan => "Hafif Ticari / Panelvan",
        CustomerVehicleType.HeavyTruck => "Kamyon / Ağır Vasıta",
        _ => v.ToString()
    };

    private static string GetPaymentMethodLabel(PaymentMethodType p) => p switch
    {
        PaymentMethodType.CreditCard => "Kredi / Banka Kartı",
        PaymentMethodType.Cash => "Nakit Ödeme",
        PaymentMethodType.InsurancePolicy => "Kasko / Yol Yardım Sigortası",
        _ => p.ToString()
    };
}

public record GuestLoginDto(string FullName, string PhoneNumber);
public record CustomerRegisterDto(string FullName, string PhoneNumber, string Email, string Password, string? VehiclePlate, string? VehicleModel, CustomerVehicleType VehicleType);
public record LoginDto(string Identifier, string Password);
public record QuoteRequestDto(double PickupLat, double PickupLng, double DropoffLat, double DropoffLng, double? GoogleRouteDistanceKm, TowTruckCategory TruckCategory, BreakdownType BreakdownType, bool IsExpress, bool UseInsuranceTariff, bool IsNightTariff);
public record PhoneCallRequestDto(string? Note);
public record AdvanceMissionDto(string Action);
public record CancelRequestDto(string? Reason);
public record RateRequestDto(int Score, string? Comment);
public record ToggleDutyDto(bool IsOnDuty);
public record UpdateLocationDto(double Lat, double Lng, string? Address);
public record SaveMapsKeyDto(string ApiKey);
public record ChangePasswordDto(string? CurrentPassword, string NewPassword);
public record AddVehicleDto(string PlateNumber, string BrandAndModel, CustomerVehicleType VehicleType, string? Color);
