namespace AccessHub.Application.IntegrationEvents
{
    /// <summary>
    /// 集成事件标记接口：表示需要跨越限界上下文 / 服务边界传播的业务事实。
    ///
    /// 与领域事件（<see cref="Domain.Base.IDomainEvent"/>）的本质区别：
    ///  1) 传播范围：领域事件只在进程内传播；集成事件要跨进程、跨服务。
    ///  2) 发布主体：领域事件由聚合根发布；集成事件只能由应用层/基础设施层发布
    ///     （聚合不允许依赖消息中间件）。
    ///  3) 数据形态：领域事件可携带值对象；集成事件必须是扁平化契约，禁止暴露领域对象。
    ///  4) 交付语义：领域事件与业务事务同生共死、失败一起回滚；
    ///     集成事件必须保证可靠投递（Outbox + 至少一次投递 + 消费端幂等）。
    /// </summary>
    public interface IIntegrationEvent
    {
        /// <summary>事件唯一标识，供消费端做幂等去重。</summary>
        Guid EventId { get; }

        /// <summary>事件发生时间（UTC）。</summary>
        DateTime OccurredOn { get; }

        /// <summary>事件名称，用于路由 / Topic 命名。</summary>
        string EventName { get; }
    }
}
