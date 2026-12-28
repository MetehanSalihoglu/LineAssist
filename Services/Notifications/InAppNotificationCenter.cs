using LineAssist.Domain.Interfaces;

namespace LineAssist.Services.Notifications;

public record NotificationLogItem(
    Guid Id,
    Guid RequestId,
    string Title,
    string Message,
    string RecipientRole,
    DateTime CreatedAt);

/// <summary>
/// Observer tasarım desenini uygulayan uygulama içi canlı bildirim merkezi.
/// </summary>
public class InAppNotificationCenter : INotificationObserver
{
    private readonly List<NotificationLogItem> _notifications = new();
    private readonly object _lock = new();

    public void OnRequestStatusChanged(Guid requestId, string title, string message, string recipientRole)
    {
        lock (_lock)
        {
            _notifications.Insert(0, new NotificationLogItem(
                Guid.NewGuid(),
                requestId,
                title,
                message,
                recipientRole,
                DateTime.Now));

            if (_notifications.Count > 50)
            {
                _notifications.RemoveAt(_notifications.Count - 1);
            }
        }
    }

    public IReadOnlyList<NotificationLogItem> GetRecentNotifications(int count = 15)
    {
        lock (_lock)
        {
            return _notifications.Take(count).ToList();
        }
    }
}
