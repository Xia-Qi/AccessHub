namespace AccessHub.Application.IntegrationEvents
{
    /// <summary>
    /// 集成事件发布器抽象。
    /// 应用层只依赖该抽象，具体实现（消息队列 / Outbox / 日志）由基础设施决定，
    /// 避免应用层反向依赖 RabbitMQ、Kafka 等具体中间件。
    /// </summary>
    public interface IIntegrationEventPublisher
    {
        Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
            where TEvent : IIntegrationEvent;
    }
}
