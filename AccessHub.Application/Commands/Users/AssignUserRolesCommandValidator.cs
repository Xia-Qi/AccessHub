using FluentValidation;

namespace AccessHub.Application.Commands.Users
{
    public class AssignUserRolesCommandValidator : AbstractValidator<AssignUserRolesCommand>
    {
        public AssignUserRolesCommandValidator()
        {
            RuleFor(v => v.UserId)
                .NotEmpty().WithMessage("用户 ID 不能为空");

            // 允许空集合（表示清空角色），但不允许 null，否则 Handler 内 Select 会抛 NRE
            RuleFor(v => v.RoleIds)
                .NotNull().WithMessage("角色列表不能为空");
        }
    }
}
