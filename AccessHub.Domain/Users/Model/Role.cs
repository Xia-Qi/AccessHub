using AccessHub.Domain.Users.Model;
using Domain.Base;

namespace AccessHub.Domain.Users.Model
{
    public class Role : AggregateRoot<RoleId>
    {
        private Role() { }
        public Role(string name,string code)
        {
            Id = RoleId.Create();
            Name = name;
            Code = code;
        }
        public string Name { get;private set; }
        public string Code { get;private set; }
        /// <summary>
        /// 角色-权限关联集合（只读视图）。
        /// 用 IReadOnlyCollection 而非 ICollection 暴露的原因：Role 是聚合根，权限关联属于其内部状态，
        /// 对外返回可变集合会让应用层/仓储直接 Add/Clear 绕过聚合校验，破坏封装。
        /// 集合变更必须走 AddPermission / SyncPermissions 等聚合方法进行。
        /// EF 说明：EF Core 按命名约定发现私有字段 _rolePermissions 并直接向该 List 填充；
        /// 属性必须返回字段本身（不可 ToList() 复制），否则 EF 填充的实例与外部读到的实例会脱节。
        /// </summary>
        private readonly List<RolePermission> _rolePermissions = [];
        public IReadOnlyCollection<RolePermission> RolePermissions => _rolePermissions;
        //public ICollection<User> Users { get; } = [];
        public ICollection<UserRole> UserRoles { get; } = [];

        public void UpdateName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new DomainException("角色名称不能为空");
            
            Name = name;
        }

        public void UpdateCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                throw new DomainException("角色编码不能为空");
            
            Code = code;
        }

        /// <summary>
        /// 为角色追加一个权限关联（关联集合变更的聚合入口）。
        /// </summary>
        public void AddPermission(Permission permission)
        {
            _rolePermissions.Add(new RolePermission(this, permission));
            // 子集合变更不会触碰 Role 自身的列，必须显式递增版本，否则乐观并发保护失效
            IncrementVersion();
        }

        /// <summary>
        /// 按目标权限集增量同步角色权限关联（差量比对，只增删真正变化的关联）。
        /// 不能写成"清空后全量重建"：角色通常经 Include(RolePermissions) 加载，
        /// 旧关联被标记 Deleted 后仍留在变更追踪器中，此时再用相同主键（RoleId+PermissionId）
        /// 新建实例会触发 EF 的 "another instance with the same key value is already being tracked"。
        /// 差量做法只处理真正变化的关联，从根本上避开该冲突。
        /// 无任何实际增删时不递增版本，避免空转 UPDATE 与版本号跳号。
        /// </summary>
        public void SyncPermissions(IEnumerable<Permission> permissions)
        {
            var targetIds = permissions.Select(p => p.Id).ToHashSet();
            var changed = false;

            // 先移除目标集合中已不存在的关联（倒序删除，避免索引位移）
            for (var i = _rolePermissions.Count - 1; i >= 0; i--)
            {
                if (!targetIds.Contains(_rolePermissions[i].PermissionId))
                {
                    _rolePermissions.RemoveAt(i);
                    changed = true;
                }
            }

            // 再补充尚未建立的关联（existingIds.Add 返回 false 表示已存在，天然去重）
            var existingIds = _rolePermissions.Select(rp => rp.PermissionId).ToHashSet();
            foreach (var permission in permissions)
            {
                if (existingIds.Add(permission.Id))
                {
                    _rolePermissions.Add(new RolePermission(this, permission));
                    changed = true;
                }
            }

            // 子集合变更不会触碰 Role 自身的列，必须显式递增版本，否则乐观并发保护失效
            if (changed)
            {
                IncrementVersion();
            }
        }
    }
}