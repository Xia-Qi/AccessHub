using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using AccessHub.Domain.Users.Model;
using AccessHub.Domain.Users.Services;
using Microsoft.EntityFrameworkCore;

namespace AccessHub.Infrastructure.Database
{
    /// <summary>
    /// 系统引导种子:admin 用户 + admin 角色 + 细粒度权限集 + 通配符。
    /// 命名规范(借鉴 Microsoft Graph + AWS IAM):
    ///   permission: 资源.动作(user.read) | 模块通配(user.all) | 顶级通配(*.* 仅 admin)
    ///   scope: ahb.模块(ahb.usermgmt) — 在 OpenIddictSetup 种子,不在此处
    /// admin 拥有 *.*(顶级通配,PolicyProvider 短路所有具体权限)。
    /// </summary>
    public static class DbInitializer
    {
        public static void Seed(AccessHubDbContext context)
        {
            var hasher = new DefaultPasswordHasher();

            // 1. 权限种子:细粒度资源.动作 + 模块通配(.all)+ 顶级通配(*.*)
            var permissionDefs = new (string Code, string Name, string Description)[]
            {
                // 顶级通配(仅系统引导 admin 用,谨慎)
                ("*.*",            "Super Admin",        "All permissions wildcard"),
                // 模块级通配(给模块管理员角色用)
                ("user.all",       "User Module Admin",  "All user module permissions"),
                ("client.all",     "Client Module Admin","All client module permissions"),
                ("role.all",       "Role Module Admin",  "All role module permissions"),
                // 用户模块细粒度
                ("user.read",      "User Read",          "Read user"),
                ("user.list",      "User List",          "List users"),
                ("user.write",     "User Write",         "Create/Update user"),
                ("user.delete",    "User Delete",        "Delete user"),
                // 客户端模块细粒度
                ("client.read",    "Client Read",        "Read client"),
                ("client.write",   "Client Write",       "Create/Update client and grant permissions"),
                ("client.delete",  "Client Delete",      "Delete client"),
                // 角色模块细粒度
                ("role.read",      "Role Read",          "Read role"),
                ("role.write",     "Role Write",          "Create/Update role and assign permissions"),
                ("role.delete",    "Role Delete",        "Delete role"),
            };
            var permById = new Dictionary<string, Permission>();
            foreach (var (code, name, desc) in permissionDefs)
            {
                var perm = context.Permissions.FirstOrDefault(p => p.Code == code);
                if (perm == null)
                {
                    perm = new Permission(code, name, desc);
                    context.Permissions.Add(perm);
                    context.SaveChanges();
                }
                permById[code] = perm;
            }

            // 2. 角色:admin → [*.*](顶级通配,系统引导)
            var adminRole = context.Roles.Include(r => r.RolePermissions).FirstOrDefault(r => r.Name == "admin");
            if (adminRole == null)
            {
                adminRole = new Role("admin", "adn");
                context.Roles.Add(adminRole);
                context.SaveChanges();
                adminRole = context.Roles.Include(r => r.RolePermissions).First(r => r.Name == "admin");
            }
            var superPerm = permById["*.*"];
            if (!adminRole.RolePermissions.Any(rp => rp.PermissionId.Equals(superPerm.Id)))
            {
                adminRole.AddPermission(superPerm);
                context.SaveChanges();
            }

            // 3. 用户:admin(密码哈希规范自愈),绑定 admin 角色
            EnsureSeedUser(context, "admin", "admin@example.com", "123", "13800000001", hasher);
            var adminUser = context.Users.Include(u => u.UserRoles).FirstOrDefault(u => u.Name == "admin");
            if (adminUser != null && !adminUser.UserRoles.Any(ur => ur.RoleId.Equals(adminRole.Id)))
            {
                adminUser.AddRole(adminRole);
                context.SaveChanges();
            }
        }

        /// <summary>
        /// 确保种子用户存在，并仅在存储值完全不像哈希时自愈（如历史明文被当哈希存）。
        /// 旧格式/低迭代次数的“合法哈希”不在种子层覆盖：否则会把管理员已修改的密码重置回种子口令。
        /// 这类哈希由登录成功后的惰性升级（UserDomainService.ShouldRehash）用真实密码重新哈希。
        /// </summary>
        private static void EnsureSeedUser(AccessHubDbContext context, string name, string email, string plainPassword, string phone, IPasswordHasher hasher)
        {
            var existing = context.Users.FirstOrDefault(u => u.Name == name);
            if (existing == null)
            {
                context.Users.Add(new User(name, email, hasher.HashPassword(plainPassword), phone));
            }
            else if (!IsHashLike(existing.PasswordHash))
            {
                // 只在真正需要写入时才计算哈希，避免每次启动都白跑一遍 PBKDF2
                existing.UpdatePassword(hasher.HashPassword(plainPassword));
            }
            context.SaveChanges();
        }

        /// <summary>
        /// 判断存储值是否为可识别的密码哈希（同时兼容新旧两种格式）：
        ///   新格式：pbkdf2_sha256$&lt;iterations&gt;$&lt;base64(salt)&gt;$&lt;base64(hash)&gt;
        ///   旧格式：纯 base64(salt+hash)，至少 48 字节（16 salt + 32 hash）
        /// 两者都不满足才视为脏数据。
        /// 不能用 ShouldRehash 代替：它把“旧格式的合法哈希”也判为需要处理，
        /// 会让种子层用固定口令覆盖管理员已修改的密码。
        /// </summary>
        private static bool IsHashLike(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return false;

            // 新格式：算法$迭代次数$salt$hash
            if (stored.Contains('$'))
            {
                var parts = stored.Split('$');
                if (parts.Length != 4 || parts[0] != "pbkdf2_sha256") return false;
                if (!int.TryParse(parts[1], out var iterations) || iterations <= 0) return false;

                try
                {
                    return Convert.FromBase64String(parts[2]).Length > 0
                        && Convert.FromBase64String(parts[3]).Length > 0;
                }
                catch (FormatException)
                {
                    return false;
                }
            }

            // 旧格式：纯 base64(salt+hash)
            try
            {
                return Convert.FromBase64String(stored).Length >= SaltAndHashSize;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        /// <summary>旧格式哈希长度：16 字节 salt + 32 字节 hash。</summary>
        private const int SaltAndHashSize = 48;

        public static void InitializeDatabase(AccessHubDbContext context)
        {
            // 多实例/多副本同时启动时，"迁移 + 种子"必须串行化：
            // 并发 Migrate 会争抢 __EFMigrationsHistory，并发 Seed 会插入重复数据。
            // 用 MySQL 命名锁（连接断开时自动释放）保证同一时刻只有一个实例在执行。
            const string lockName = "accesshub:db-init";
            const int lockTimeoutSeconds = 60;

            var connection = context.Database.GetDbConnection();
            var openedHere = connection.State != ConnectionState.Open;
            if (openedHere)
            {
                connection.Open();
            }

            try
            {
                if (!TryAcquireLock(connection, lockName, lockTimeoutSeconds))
                {
                    throw new InvalidOperationException($"获取数据库初始化锁超时：{lockName}");
                }

                context.Database.Migrate();
                Seed(context);
            }
            finally
            {
                ReleaseLock(connection, lockName);

                if (openedHere)
                {
                    connection.Close();
                }
            }
        }

        private static bool TryAcquireLock(DbConnection connection, string lockName, int timeoutSeconds)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT GET_LOCK(@lockName, @timeoutSeconds)";
            AddParameter(command, "@lockName", lockName);
            AddParameter(command, "@timeoutSeconds", timeoutSeconds);

            return Convert.ToInt32(command.ExecuteScalar()) == 1;
        }

        private static void ReleaseLock(DbConnection connection, string lockName)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT RELEASE_LOCK(@lockName)";
            AddParameter(command, "@lockName", lockName);

            command.ExecuteScalar();
        }

        private static void AddParameter(DbCommand command, string name, object value)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
    }
}
