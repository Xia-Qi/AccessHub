using AccessHub.Domain.Users;
using AccessHub.Domain.Users.Model;
using AccessHub.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace AccessHub.Infrastructure.Repository
{
    /// <summary>
    /// Defines the <see cref="UserRepository" />
    /// </summary>
    public class UserRepository : IUserRepository
    {
        /// <summary>
        /// Defines the _dbContext
        /// </summary>
        private readonly AccessHubDbContext _dbContext;

        /// <summary>
        /// Initializes a new instance of the <see cref="UserRepository"/> class.
        /// </summary>
        /// <param name="dbContext">The dbContext<see cref="AccessHubDbContext"/></param>
        public UserRepository(AccessHubDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        /// <summary>
        /// The AddAsync
        /// </summary>
        /// <param name="aggregate">The aggregate<see cref="User"/></param>
        /// <returns>The <see cref="Task"/></returns>
        public Task AddAsync(User aggregate)
        {
            _dbContext.Users.Add(aggregate);
            return Task.CompletedTask;
        }

        /// <summary>
        /// The DeleteAsync
        /// </summary>
        /// <param name="aggregate">The aggregate<see cref="User"/></param>
        /// <returns>The <see cref="Task"/></returns>
        public Task DeleteAsync(User aggregate)
        {
            // 软删除统一走领域方法：由聚合校验重复删除并发布 UserDeletedDomainEvent。
            // 不再调用 _dbContext.Users.Remove —— 那样只能靠 DbContext 拦截器把 Deleted 改成 Modified，
            // 既绕过聚合不变式，也不会触发领域事件。
            aggregate.SoftDelete();
            if (_dbContext.Entry(aggregate).State == EntityState.Detached)
            {
                _dbContext.Users.Update(aggregate);
            }
            return Task.CompletedTask;
        }

        /// <summary>
        /// The ExistsAsync
        /// </summary>
        /// <param name="username">The username<see cref="string"/></param>
        /// <param name="email">The email<see cref="string"/></param>
        /// <returns>The <see cref="Task{bool}"/></returns>
        public async Task<bool> ExistsAsync(string username, string email)
        {
            return await _dbContext.Users
                .AnyAsync(u => u.Name == username || u.Email == email);
        }

        /// <summary>
        /// The GetByEmailAsync
        /// </summary>
        /// <param name="email">The email<see cref="string"/></param>
        /// <returns>The <see cref="Task{User}"/></returns>
        public async Task<User> GetByEmailAsync(string email)
        {
            return await _dbContext.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .ThenInclude(r => r.RolePermissions)
                .FirstOrDefaultAsync(x => x.Email == email);
        }

        /// <summary>
        /// The GetByIdAsync
        /// </summary>
        /// <param name="id">The id<see cref="UserId"/></param>
        /// <returns>The <see cref="Task{User}"/></returns>
        public async Task<User> GetByIdAsync(UserId id)
        {
            return await _dbContext.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .ThenInclude(r => r.RolePermissions)
                .FirstOrDefaultAsync(x => x.Id == id);
        }

        /// <summary>
        /// The GetByUsernameAsync
        /// </summary>
        /// <param name="username">The username<see cref="string"/></param>
        /// <returns>The <see cref="Task{User}"/></returns>
        public async Task<User> GetByUsernameAsync(string username)
        {
            return await _dbContext.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .ThenInclude(r => r.RolePermissions)
                .FirstOrDefaultAsync(x => x.Name == username);
        }

        /// <summary>
        /// The UpdateAsync
        /// </summary>
        /// <param name="aggregate">The aggregate<see cref="User"/></param>
        /// <returns>The <see cref="Task"/></returns>
        public Task UpdateAsync(User aggregate)
        {
            // 实体若已被当前 DbContext 跟踪，直接依赖变更追踪即可（EF 只更新真正改动的列）。
            // 不能无条件调用 _dbContext.Users.Update(aggregate)：它会把所有列标记为 Modified，
            // 写入本请求未修改的旧值，造成并发场景下的丢失更新。
            if (_dbContext.Entry(aggregate).State == EntityState.Detached)
            {
                _dbContext.Users.Update(aggregate);
            }
            return Task.CompletedTask;
        }

        /// <summary>
        /// 原子记录一次登录失败：在数据库侧执行 AccessFailedCount = AccessFailedCount + 1，
        /// 避免"读取 → 内存自增 → 整体覆盖"的丢失更新（并发爆破可借此绕过锁定阈值）。
        /// 达到阈值时再由一条条件 UPDATE 写入 LockoutEnd（幂等，可重复执行）。
        /// 注意：ExecuteUpdate 绕过变更追踪，调用方不应再对该实体调用 SaveChanges。
        /// </summary>
        public async Task RecordFailedAccessAttemptAsync(UserId userId, CancellationToken cancellationToken = default)
        {
            await _dbContext.Users
                .Where(u => u.Id == userId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        u => u.AccessFailedCount,
                        u => u.AccessFailedCount + 1),
                    cancellationToken);

            var lockoutEnd = DateTime.UtcNow.Add(User.LockoutDuration);
            await _dbContext.Users
                .Where(u => u.Id == userId && u.AccessFailedCount >= User.MaxFailedAccessAttempts)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(u => u.LockoutEnd, lockoutEnd),
                    cancellationToken);
        }

        /// <summary>
        /// The GetUsersAsync
        /// </summary>
        /// <param name="page">The page<see cref="int"/></param>
        /// <param name="pageSize">The pageSize<see cref="int"/></param>
        /// <param name="search">The search<see cref="string"/></param>
        /// <param name="isActive">The isActive<see cref="bool?"/></param>
        /// <returns>The <see cref="Task{(IEnumerable{User}, int)}"/></returns>
        public async Task<(IEnumerable<User>, int)> GetUsersAsync(int page, int pageSize, string? search = null, bool? isActive = null)
        {
            var query = _dbContext.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .AsQueryable();

            // 应用搜索过滤
            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(u => u.Name.Contains(search) || u.Email.Contains(search));
            }

            // 应用状态过滤
            if (isActive.HasValue)
            {
                query = query.Where(u => u.IsActive == isActive.Value);
            }

            // 排除已删除的用户
            query = query.Where(u => !u.IsDeleted);

            // 获取总数
            var totalCount = await query.CountAsync();

            // 应用分页
            var users = await query
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (users, totalCount);
        }

        public async Task<(IEnumerable<Role>, int)> GetUserRolesAsync(UserId userId)
        {
            var user = await _dbContext.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null)
            {
                return ([], 0);
            }

            var roles = user.UserRoles.Select(ur => ur.Role);
            return (roles, roles.Count());
        }

        public async Task AssignRolesToUserAsync(UserId userId, IEnumerable<RoleId> roleIds)
        {
            // 获取用户（Include 现有角色关联，供聚合做差量比对）
            var user = await _dbContext.Users
                .Include(u => u.UserRoles)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null)
            {
                throw new InvalidOperationException("用户不存在");
            }

            // 获取要分配的角色
            var roles = await _dbContext.Roles
                .Where(r => roleIds.Contains(r.Id))
                .ToListAsync();

            // 关联集合的变更收口在聚合内部，仓储不再直接操作 UserRoles。
            // 用差量同步而非清空重建，避免新旧实例主键相同导致 EF 变更追踪冲突。
            user.SyncRoles(roles);
        }

        /// <summary>
        /// 聚合用户全部权限码(user→role→permission,去重)。
        /// </summary>
        public async Task<IReadOnlyCollection<string>> GetPermissionsAsync(UserId userId)
        {
            var permissions = await _dbContext.Users
                .Where(u => u.Id == userId)
                .SelectMany(u => u.UserRoles)
                .SelectMany(ur => ur.Role.RolePermissions)
                .Select(rp => rp.Permission.Code)
                .Distinct()
                .ToListAsync();
            return permissions;
        }

        /// <summary>
        /// 聚合用户全部角色名(供 token 投放 role claim)。
        /// </summary>
        public async Task<IReadOnlyCollection<string>> GetRolesAsync(UserId userId)
        {
            var roles = await _dbContext.Users
                .Where(u => u.Id == userId)
                .SelectMany(u => u.UserRoles)
                .Select(ur => ur.Role.Name)
                .Distinct()
                .ToListAsync();
            return roles;
        }
    }
}
