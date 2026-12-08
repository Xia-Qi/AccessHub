using MediatR;
using Microsoft.Extensions.Logging;

namespace AccessHub.Domain.Users.Events
{
    /// <summary>
    /// 用户软删除后的领域事件处理器。
    /// 当前仅记录审计日志；后续如需清理该用户相关的会话/令牌，在此扩展。
    /// </summary>
    public class UserDeletedDomainEventHandler : INotificationHandler<UserDeletedDomainEvent>
    {
        private readonly ILogger<UserDeletedDomainEventHandler> _logger;

        public UserDeletedDomainEventHandler(ILogger<UserDeletedDomainEventHandler> logger)
        {
            _logger = logger;
        }

        public Task Handle(UserDeletedDomainEvent notification, CancellationToken cancellationToken)
        {
            _logger.LogInformation(
                "User deleted: {UserId} / {Username} at {OccurredOn}",
                notification.UserId.Value,
                notification.Username,
                notification.OccurredOn);

            return Task.CompletedTask;
        }
    }
}
