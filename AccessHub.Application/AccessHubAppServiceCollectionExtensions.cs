using AccessHub.Application;
using AccessHub.Application.Behaviors;
using AccessHub.Application.IntegrationEvents;
using AccessHub.Domain.Users.Events;
using Domain.Base;
using FluentValidation;
using MediatR;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Microsoft.Extensions.DependencyInjection
{
    public static class AccessHubAppServiceCollectionExtensions
    {
        public static IServiceCollection AddAccessHubApp(this IServiceCollection services)
        {
            // MediatR for Commands
            // 必须同时扫描 Application 与 Domain 两个程序集：
            // Command/Query Handler 在 Application；领域事件 Handler（如 UserCreatedDomainEventHandler）在 Domain。
            // 漏扫 Domain 会导致事件照常 Publish 但无任何订阅者，静默失效且不报错。
            services.AddMediatR(cfg =>
            {
                cfg.RegisterServicesFromAssembly(typeof(AccessHubAppServiceCollectionExtensions).Assembly);
                cfg.RegisterServicesFromAssembly(typeof(UserCreatedDomainEvent).Assembly);
            });
            /// Fluent Validators for Commands
            services.AddValidatorsFromAssembly(typeof(AccessHubAppServiceCollectionExtensions).Assembly);
            services.AddScoped<IDomainEventService, DomainEventService>();

            // 集成事件发布器：示例用日志实现；生产应替换为 Outbox + 消息队列实现
            services.AddScoped<IIntegrationEventPublisher, LoggingIntegrationEventPublisher>();

            // Behaviors
            services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
            services.AddTransient(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));

            return services;
        }
    }
}
