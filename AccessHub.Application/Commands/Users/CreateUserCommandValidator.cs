using FluentValidation;

namespace AccessHub.Application.Commands.Users
{
    public class CreateUserCommandValidator : AbstractValidator<CreateUserCommand>
    {
        public CreateUserCommandValidator()
        {
            RuleFor(v => v.Username)
                .NotEmpty().WithMessage("用户名不能为空")
                .MinimumLength(3).WithMessage("用户名长度不能少于 3 个字符")
                .MaximumLength(50).WithMessage("用户名长度不能超过 50 个字符");

            RuleFor(v => v.Email)
                .NotEmpty().WithMessage("邮箱不能为空")
                .EmailAddress().WithMessage("邮箱格式不正确");

            RuleFor(v => v.Password)
                .NotEmpty().WithMessage("密码不能为空")
                .MinimumLength(6).WithMessage("密码长度不能少于 6 个字符")
                .MaximumLength(100).WithMessage("密码长度不能超过 100 个字符");

            // 与领域层 PhoneNumber 的正则保持一致，应用层先给出友好提示，领域层作为最后防线
            RuleFor(v => v.PhoneNumber)
                .NotEmpty().WithMessage("手机号不能为空")
                .Matches(@"^1[3-9]\d{9}$").WithMessage("手机号格式不正确");
        }
    }
}
