namespace AccessHub.Application.IntegrationEvents
{
    /// <summary>
    /// 用户已被删除（对外集成事件契约）。
    ///
    /// 契约设计要点：
    ///  1) 只携带扁平基础类型，不携带 User 领域实体；
    ///  2) 只放"稳定且必要"的信息，消费端需要更多数据时应回调查询，而不是依赖事件负载膨胀；
    ///  3) 字段一旦发布即是对外契约，后续只能新增、不能重命名/删除（否则破坏兼容性）。
    /// </summary>
    public class UserDeletedIntegrationEvent : IIntegrationEvent
    {
        /// <summary>Topic / 路由名。生产环境建议集中在常量类中维护，避免拼写漂移。</summary>
        public const string TopicName = "accesshub.user.deleted";

        public Guid EventId { get; init; } = Guid.NewGuid();

        public DateTime OccurredOn { get; init; } = DateTime.UtcNow;

        public string EventName => TopicName;

        /// <summary>被删除用户的唯一标识。</summary>
        public Guid UserId { get; init; }

        /// <summary>用户名（便于消费端打日志/展示，不含敏感信息）。</summary>
        public string Username { get; init; } = string.Empty;
    }
}
