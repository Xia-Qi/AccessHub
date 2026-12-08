using AccessHub.Domain.Users.Events;
using MediatR;

namespace AccessHub.Application.IntegrationEvents
{
    /// <summary>
    /// 领域事件 → 集成事件的转换器。
    ///
    /// 为什么放在应用层而不是领域层：
    ///  - 领域层只负责"发布领域事件"这一件事实；
    ///  - "是否需要通知外部系统""用什么协议通知"属于应用层编排决策；
    ///  - 若让聚合直接发集成事件，领域模型就要依赖消息中间件，依赖方向倒置。
    ///
    /// 与 <see cref="AccessHub.Domain.Users.Events.UserDeletedDomainEventHandler"/> 并存：
    /// 后者处理上下文内的副作用（审计日志），本处理器负责跨边界的对外通知，二者互不干扰。
    /// </summary>
    public class PublishUserDeletedIntegrationEventHandler : INotificationHandler<UserDeletedDomainEvent>
    {
        private readonly IIntegrationEventPublisher _publisher;

        public PublishUserDeletedIntegrationEventHandler(IIntegrationEventPublisher publisher)
        {
            _publisher = publisher;
        }

        public Task Handle(UserDeletedDomainEvent notification, CancellationToken cancellationToken)
        {
            var integrationEvent = new UserDeletedIntegrationEvent
            {
                UserId = notification.UserId.Value,
                Username = notification.Username
            };

            return _publisher.PublishAsync(integrationEvent, cancellationToken);
        }
    }
}
