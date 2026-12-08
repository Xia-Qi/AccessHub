using AccessHub.Domain;
using AccessHub.Infrastructure.Database;
using Domain.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AccessHub.Infrastructure
{
    public class UnitOfWork : IUnitOfWork
    {
        private readonly AccessHubDbContext _context;
        private readonly IDomainEventService _domainEventService;
        private IDbContextTransaction _transaction;

        public UnitOfWork(
            AccessHubDbContext context,
            IDomainEventService domainEventService)
        {
            _context = context;
            _domainEventService = domainEventService;
        }

        public async Task BeginTransactionAsync()
        {
            if (_transaction != null)
            {
                throw new InvalidOperationException("Transaction is already in progress.");
            }

            _transaction = await _context.Database.BeginTransactionAsync();
        }

        public async Task CommitTransactionAsync()
        {
            if (_transaction == null)
            {
                throw new InvalidOperationException("No transaction is in progress.");
            }

            try
            {
                await SaveChangesAsync();
                await _transaction.CommitAsync();
            }
            catch
            {
                await RollbackTransactionAsync();
                throw;
            }
            finally
            {
                await DisposeTransactionAsync();
            }
        }

        public async Task RollbackTransactionAsync()
        {
            if (_transaction == null)
            {
                throw new InvalidOperationException("No transaction is in progress.");
            }

            try
            {
                await _transaction.RollbackAsync();
            }
            finally
            {
                await DisposeTransactionAsync();
            }
        }

        public async Task<int> SaveChangesAsync()
        {
            // 1) 落库前先「收集并清空」事件：此刻实体状态完整，可安全取出待发布事件
            var domainEvents = CollectDomainEvents();

            // 2) 先持久化：保证事件处理器查询时能读到刚刚变更的数据
            int result;
            try
            {
                result = await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (IsDuplicateKey(ex))
            {
                // 唯一索引兜底：并发下"先查后插"无法避免重复，由数据库约束拦截后转成业务异常
                throw new DomainException("数据已存在，违反唯一性约束");
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new DomainException("数据已被其他请求修改，请刷新后重试");
            }

            // 3) 落库后再发布：处理器可安全查询聚合的最新状态
            await PublishDomainEventsAsync(domainEvents);

            return result;
        }

        /// <summary>
        /// 判断是否为 MySQL 唯一键冲突（错误码 1062）。
        /// </summary>
        private static bool IsDuplicateKey(DbUpdateException exception)
        {
            for (Exception? inner = exception.InnerException; inner != null; inner = inner.InnerException)
            {
                if (inner is MySqlConnector.MySqlException { Number: 1062 })
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 从 ChangeTracker 收集所有实现了 IEntityWithEvents 的实体上的领域事件，并立即清空，
        /// 避免同一次事务内重复派发。
        /// </summary>
        private List<IDomainEvent> CollectDomainEvents()
        {
            var entities = _context.ChangeTracker
                .Entries<IEntityWithEvents>()
                .Where(e => e.Entity.DomainEvents.Any())
                .Select(e => e.Entity)
                .ToList();

            var domainEvents = entities
                .SelectMany(e => e.DomainEvents)
                .ToList();

            entities.ForEach(e => e.ClearDomainEvents());

            return domainEvents;
        }

        private async Task PublishDomainEventsAsync(IEnumerable<IDomainEvent> domainEvents)
        {
            foreach (var domainEvent in domainEvents)
            {
                await _domainEventService.PublishAsync(domainEvent);
            }
        }

        private async Task DisposeTransactionAsync()
        {
            if (_transaction != null)
            {
                await _transaction.DisposeAsync();
                _transaction = null;
            }
        }
    }
}
