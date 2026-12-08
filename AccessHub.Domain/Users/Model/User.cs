using AccessHub.Domain.Users.Events;
using AccessHub.Domain.Users.Model;
using Domain.Base;

namespace AccessHub.Domain.Users.Model
{
    public class User : AggregateRoot<UserId>, ISoftDelete
    {
        public string Name { get; private set; }
        public string Email { get; private set; }
        public string PasswordHash { get; private set; }
        public PhoneNumber PhoneNumber {  get; private set; }
        public DateTime? LockoutEnd { get; private set; }
        public int AccessFailedCount { get; private set; }
        public bool IsActive { get; private set; }

        /// <summary>账户锁定阈值:连续失败次数达到此值则锁定。</summary>
        public const int MaxFailedAccessAttempts = 5;
        /// <summary>锁定时长:达到阈值后锁定的时长。</summary>
        public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

        /// <summary>账户当前是否处于锁定状态(LockoutEnd 未过期)。</summary>
        public bool IsLockedOut => LockoutEnd.HasValue && LockoutEnd.Value > DateTime.UtcNow;
        
        //public ICollection<Role> Roles { get; } = [];
        /// <summary>
        /// 用户-角色关联集合（只读视图）。
        /// 用 IReadOnlyCollection 而非 ICollection 暴露的原因：User 是聚合根，角色关联属于其内部状态，
        /// 若对外返回可变集合，应用层/仓储便可直接 Add/Clear 绕过聚合的不变式（重复角色、脏关联等），
        /// 使聚合封装形同虚设。集合变更必须走 AddRole / SyncRoles 等聚合方法进行。
        /// EF 说明：EF Core 按命名约定发现私有字段 _userRoles 并直接向该 List 填充数据；
        /// 属性必须返回字段本身（不可 ToList() 复制），否则 EF 填充的实例与外部读到的实例会脱节。
        /// </summary>
        private readonly List<UserRole> _userRoles = [];
        public IReadOnlyCollection<UserRole> UserRoles => _userRoles;
        public bool IsDeleted { get; set; }

        private User() { }//EF reach out

        /// <summary>
        /// user
        /// </summary>
        /// <param name="username"></param>
        /// <param name="email"></param>
        /// <param name="passwordHash"></param>
        /// <param name="phoneNumber"></param>
        public User(string username, string email, string passwordHash,string phoneNumber)
        {
            Id = UserId.Create();
            Name = username;
            Email = email;
            PasswordHash = passwordHash;
            IsActive = true;
            IsDeleted = false;
            PhoneNumber = new PhoneNumber(phoneNumber);

            AddDomainEvent(new UserCreatedDomainEvent(Id, username));
        }

        public void UpdateEmail(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                throw new DomainException("Email cannot be empty");
            
            Email = email;
        }

        public void UpdatePhoneNumber(string phoneNumber)
        {
            PhoneNumber = new PhoneNumber(phoneNumber);
        }

        /// <summary>
        /// 更新密码哈希(用于重置/修复种子脏数据)。
        /// </summary>
        public void UpdatePassword(string passwordHash)
        {
            if (string.IsNullOrWhiteSpace(passwordHash))
                throw new DomainException("Password hash cannot be empty");
            PasswordHash = passwordHash;
        }

        public void Deactivate()
        {
            IsActive = false;
        }

        public void Activate()
        {
            IsActive = true;
        }

        /// <summary>
        /// 为用户追加一个角色关联（关联集合变更的聚合入口）。
        /// </summary>
        public void AddRole(Role role)
        {
            _userRoles.Add(new UserRole(this, role));
            // 子集合变更不会触碰 User 自身的列，必须显式递增版本，否则乐观并发保护失效
            IncrementVersion();
        }

        /// <summary>
        /// 按目标角色集增量同步用户的角色关联（差量比对，只增删真正变化的关联）。
        /// 不能写成"清空后全量重建"：用户通常经 Include(UserRoles) 加载，
        /// 旧关联被标记 Deleted 后仍留在变更追踪器中，此时再用相同主键（UserId+RoleId）
        /// 新建实例会触发 EF 的 "another instance with the same key value is already being tracked"。
        /// 差量做法只处理真正变化的关联，从根本上避开该冲突。
        /// 无任何实际增删时不递增版本，避免空转 UPDATE 与版本号跳号。
        /// </summary>
        public void SyncRoles(IEnumerable<Role> roles)
        {
            var targetIds = roles.Select(r => r.Id).ToHashSet();
            var changed = false;

            // 先移除目标集合中已不存在的关联（倒序删除，避免索引位移）
            for (var i = _userRoles.Count - 1; i >= 0; i--)
            {
                if (!targetIds.Contains(_userRoles[i].RoleId))
                {
                    _userRoles.RemoveAt(i);
                    changed = true;
                }
            }

            // 再补充尚未建立的关联（existingIds.Add 返回 false 表示已存在，天然去重）
            var existingIds = _userRoles.Select(ur => ur.RoleId).ToHashSet();
            foreach (var role in roles)
            {
                if (existingIds.Add(role.Id))
                {
                    _userRoles.Add(new UserRole(this, role));
                    changed = true;
                }
            }

            // 子集合变更不会触碰 User 自身的列，必须显式递增版本，否则乐观并发保护失效
            if (changed)
            {
                IncrementVersion();
            }
        }

        // 注：登录失败计数的规则（阈值 MaxFailedAccessAttempts / 锁定时长 LockoutDuration）
        // 现由 UserRepository.RecordFailedAccessAttemptAsync 在数据库侧原子执行。
        // 原内存版 RecordFailedAccessAttempt() 已移除：并发请求下"读-改-写"会丢失更新，
        // 导致失败次数永远达不到阈值、账户锁定被并行爆破绕过。

        /// <summary>
        /// 登录成功:重置失败计数为 0,清除锁定时间(若有)。
        /// </summary>
        public void ResetAccessFailedCount()
        {
            AccessFailedCount = 0;
            LockoutEnd = null;
        }
        public void SoftDelete()
        {
            if (IsDeleted)
                throw new DomainException("User is already deleted");
            
            IsDeleted = true;
            AddDomainEvent(new UserDeletedDomainEvent(Id, Name));
        }
    }
}