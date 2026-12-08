using FluentValidation;

namespace AccessHub.Application.Commands.Roles
{
    public class AssignRolePermissionsCommandValidator : AbstractValidator<AssignRolePermissionsCommand>
    {
        public AssignRolePermissionsCommandValidator()
        {
            RuleFor(v => v.RoleId)
                .NotEmpty().WithMessage("角色 ID 不能为空");

            // 允许空集合（表示清空权限），但不允许 null，否则 Handler 内 Select 会抛 NRE
            RuleFor(v => v.PermissionIds)
                .NotNull().WithMessage("权限列表不能为空");
        }
    }
}
