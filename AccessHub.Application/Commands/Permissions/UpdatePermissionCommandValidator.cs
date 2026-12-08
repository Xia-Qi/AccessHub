using FluentValidation;

namespace AccessHub.Application.Commands.Permissions
{
    public class UpdatePermissionCommandValidator : AbstractValidator<UpdatePermissionCommand>
    {
        public UpdatePermissionCommandValidator()
        {
            RuleFor(v => v.PermissionId)
                .NotEmpty().WithMessage("权限 ID 不能为空");

            RuleFor(v => v.Code)
                .NotEmpty().WithMessage("权限编码不能为空")
                .MaximumLength(50).WithMessage("权限编码长度不能超过 50 个字符");

            RuleFor(v => v.Name)
                .NotEmpty().WithMessage("权限名称不能为空")
                .MaximumLength(50).WithMessage("权限名称长度不能超过 50 个字符");

            RuleFor(v => v.Description)
                .MaximumLength(200).WithMessage("权限描述长度不能超过 200 个字符");
        }
    }
}
