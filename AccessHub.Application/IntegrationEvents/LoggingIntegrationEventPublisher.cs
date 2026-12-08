using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace AccessHub.Application.IntegrationEvents
{
    /// <summary>
    /// 示例实现：把集成事件序列化后写入日志，便于在开发环境观察链路是否打通。
    ///
    /// ⚠ 生产环境必须替换为「Outbox 表 + 后台派发器 + 消息队列」：
    ///   1) 业务事务内先写入 Outbox 表，使「业务数据」与「待发消息」原子提交；
    ///   2) 后台任务轮询 Outbox，投递到 Broker 成功后标记已发送（至少一次语义）；
    ///   3) 消费端按 EventId 做幂等去重（因为至少一次意味着可能重复）。
    ///
    /// 反面做法（不要这么写）：直接在事件处理器里 new 一个 MQ 客户端并 Send。
    /// 因为此时业务事务尚未提交，一旦后续提交失败，消息已经发出去了 —— 数据与消息不一致。
    /// 这也正是"集成事件需要 Outbox、领域事件不需要"的根本原因。
    /// </summary>
    public class LoggingIntegrationEventPublisher : IIntegrationEventPublisher
    {
        private readonly ILogger<LoggingIntegrationEventPublisher> _logger;

        public LoggingIntegrationEventPublisher(ILogger<LoggingIntegrationEventPublisher> logger)
        {
            _logger = logger;
        }

        public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
            where TEvent : IIntegrationEvent
        {
            _logger.LogInformation(
                "Integration event published: {EventName} ({EventId}) payload={Payload}",
                integrationEvent.EventName,
                integrationEvent.EventId,
                JsonSerializer.Serialize(integrationEvent));

            return Task.CompletedTask;
        }
    }
}
