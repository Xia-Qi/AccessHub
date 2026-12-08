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
        /// 集合变更必须走 AddPermission / ReplacePermissions 等聚合方法进行。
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
        }

        /// <summary>
        /// 全量替换角色的权限关联（先清空再按传入集合重建）。
        /// 供"分配权限"场景使用，替代原先在仓储里直接 Clear/Add 的做法。
        /// </summary>
        public void ReplacePermissions(IEnumerable<Permission> permissions)
        {
            _rolePermissions.Clear();
            foreach (var permission in permissions)
                _rolePermissions.Add(new RolePermission(this, permission));
        }
    }
}