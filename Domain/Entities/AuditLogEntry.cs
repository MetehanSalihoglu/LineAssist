namespace LineAssist.Domain.Entities;

/// <summary>
/// Sistemde eklenen, düzenlenen ve silinen tüm kayıtların denetim izi (Audit Log) sınıfı.
/// </summary>
public class AuditLogEntry : BaseEntity
{
    public string ActionType { get; private set; }   // CREATE, UPDATE, DELETE, SECURITY, AUTH
    public string EntityName { get; private set; }   // Driver, TowVehicle, Customer, TowRequest, Settings
    public string EntityId { get; private set; }
    public string ActorEmail { get; private set; }
    public string Summary { get; private set; }
    public string Details { get; private set; }

    public AuditLogEntry(
        string actionType,
        string entityName,
        string entityId,
        string actorEmail,
        string summary,
        string details = "",
        Guid? id = null,
        DateTime? createdAt = null)
        : base(id, createdAt)
    {
        ActionType = actionType.Trim().ToUpperInvariant();
        EntityName = entityName.Trim();
        EntityId = entityId.Trim();
        ActorEmail = string.IsNullOrWhiteSpace(actorEmail) ? "system" : actorEmail.Trim();
        Summary = summary.Trim();
        Details = details.Trim();
    }
}
