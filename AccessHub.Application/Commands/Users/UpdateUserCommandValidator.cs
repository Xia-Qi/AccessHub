using FluentValidation;

namespace AccessHub.Application.Commands.Users
{
    /// <summary>
    /// 更新用户命令的校验。UpdateUserCommand 目前未声明命名空间（待 #18 统一），
    /// 但全局命名空间类型可直接被本命名空间引用。
    /// </summary>
    public class UpdateUserCommandValidator : AbstractValidator<UpdateUserCommand>
    {
        public UpdateUserCommandValidator()
        {
            RuleFor(v => v.Email)
                .NotEmpty().WithMessage("邮箱不能为空")
                .EmailAddress().WithMessage("邮箱格式不正确");

            // 与领域层 PhoneNumber 的正则保持一致
            RuleFor(v => v.PhoneNumber)
                .NotEmpty().WithMessage("手机号不能为空")
                .Matches(@"^1[3-9]\d{9}$").WithMessage("手机号格式不正确");
        }
    }
}
