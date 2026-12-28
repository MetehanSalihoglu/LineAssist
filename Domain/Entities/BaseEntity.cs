namespace LineAssist.Domain.Entities;

/// <summary>
/// Tüm varlık sınıflarının türediği soyut temel sınıf (Abstract Base Class & Encapsulation).
/// </summary>
public abstract class BaseEntity
{
    public Guid Id { get; protected set; }
    public DateTime CreatedAt { get; protected set; }
    public DateTime? UpdatedAt { get; protected set; }

    protected BaseEntity(Guid? id = null, DateTime? createdAt = null)
    {
        Id = id ?? Guid.NewGuid();
        CreatedAt = createdAt ?? DateTime.Now;
    }

    protected void MarkUpdated()
    {
        UpdatedAt = DateTime.Now;
    }
}
