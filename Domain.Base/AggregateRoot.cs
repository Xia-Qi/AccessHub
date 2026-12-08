using System;

namespace Domain.Base
{
    public abstract class AggregateRoot<TId> : Entity<TId>, IAggregateRoot where TId : ValueObject
    {
        public int Version { get; protected set; }

        /// <summary>
        /// 递增乐观并发版本号。
        /// Version 被配置为 EF 的 ConcurrencyToken：值变化后会进入 UPDATE 的 WHERE 条件，
        /// 使并发修改能被检测（抛 DbUpdateConcurrencyException），而不是静默覆盖对方数据。
        /// 标量属性由 DbContext 在 SaveChanges 时统一递增；
        /// 仅修改子集合（不触碰聚合自身列）的领域方法需显式调用本方法，否则版本不会变化、失去保护。
        /// </summary>
        public void IncrementVersion()
        {
            Version++;
        }
    }

    public interface IAggregateRoot
    {
        int Version { get; }

        void IncrementVersion();
    }
}