using AccessHub.Domain.Users.Model;
using Domain.Base;

namespace AccessHub.Domain.Users.Events
{
    /// <summary>
    /// 用户已被软删除。
    /// 领域事件只携带最小信息（用户标识），订阅者需要更多数据时自行查询。
    /// </summary>
    public class UserDeletedDomainEvent : IDomainEvent
    {
        public UserId UserId { get; }
        public string Username { get; }
        public DateTime OccurredOn { get; }

        public UserDeletedDomainEvent(UserId userId, string username)
        {
            UserId = userId;
            Username = username;
            OccurredOn = DateTime.UtcNow;
        }
    }
}
