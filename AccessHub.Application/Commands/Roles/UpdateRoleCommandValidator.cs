using FluentValidation;

namespace AccessHub.Application.Commands.Roles
{
    public class UpdateRoleCommandValidator : AbstractValidator<UpdateRoleCommand>
    {
        public UpdateRoleCommandValidator()
        {
            RuleFor(v => v.RoleId)
                .NotEmpty().WithMessage("角色 ID 不能为空");

            RuleFor(v => v.Name)
                .NotEmpty().WithMessage("角色名称不能为空")
                .MaximumLength(50).WithMessage("角色名称长度不能超过 50 个字符");

            RuleFor(v => v.Code)
                .NotEmpty().WithMessage("角色编码不能为空")
                .MaximumLength(50).WithMessage("角色编码长度不能超过 50 个字符");
        }
    }
}
