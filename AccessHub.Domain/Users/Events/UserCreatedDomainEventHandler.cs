using MediatR;
using Microsoft.Extensions.Logging;

namespace AccessHub.Domain.Users.Events
{
    /// <summary>
    /// 用户创建后的领域事件处理器。
    /// 当前仅记录审计日志，作为事件链路可用的验证点；
    /// 后续如需发送欢迎邮件、初始化用户偏好等副作用，在此扩展（注意处理器抛异常会导致业务事务回滚）。
    /// </summary>
    public class UserCreatedDomainEventHandler : INotificationHandler<UserCreatedDomainEvent>
    {
        private readonly ILogger<UserCreatedDomainEventHandler> _logger;

        public UserCreatedDomainEventHandler(ILogger<UserCreatedDomainEventHandler> logger)
        {
            _logger = logger;
        }

        public Task Handle(UserCreatedDomainEvent notification, CancellationToken cancellationToken)
        {
            _logger.LogInformation(
                "User created: {UserId} / {Username} at {OccurredOn}",
                notification.UserId.Value,
                notification.Username,
                notification.OccurredOn);

            return Task.CompletedTask;
        }
    }
}
