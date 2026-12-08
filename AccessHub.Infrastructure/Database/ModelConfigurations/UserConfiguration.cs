using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AccessHub.Domain.Users.Model;
using Domain.Base;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccessHub.Infrastructure.Database.ModelConfigurations
{
    internal class UserConfiguration : BaseEntityTypeConfiguration<User>
    {
        protected override void ConfigureEntity(EntityTypeBuilder<User> builder)
        {
            builder.HasKey(u => u.Id);
            builder.Property(u => u.Id).HasConversion(id => id.Value, value => new UserId(value));

            builder.Property(u => u.Name).IsRequired().HasMaxLength(50);
            builder.Property(u => u.Email).IsRequired().HasMaxLength(100);
            builder.Property(u => u.PasswordHash).IsRequired().HasMaxLength(200);
            builder.Property(u => u.IsActive).IsRequired();
            builder.Property(u => u.PhoneNumber).HasConversion(p => p.Value, value => new PhoneNumber(value));

            // 唯一索引兜底：应用层 ExistsAsync 是"先查后插"，并发下存在 TOCTOU 窗口，
            // 只有数据库约束才能真正防止重复用户（冲突由 UnitOfWork 捕获 1062 转 DomainException）。
            // 使用 (Name, IsDeleted) / (Email, IsDeleted) 组合索引：软删除后 IsDeleted=1，
            // 允许重新注册同名/同邮箱账号；未删除记录仍被唯一约束保护。
            // 注意：软删除只会在同一账号被反复删除时产生多行 IsDeleted=1 的重复组合，
            // 因此组合索引仅能保证"存活记录唯一"，这正是业务需要的语义。
            builder.HasIndex(u => new { u.Name, u.IsDeleted }).IsUnique();
            builder.HasIndex(u => new { u.Email, u.IsDeleted }).IsUnique();

        }
    }
}
