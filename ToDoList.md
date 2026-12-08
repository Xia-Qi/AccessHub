# AccessHub DDD 优化 Todo 清单

最后更新：2026-12-08
状态图例：✅ 已完成  ·  ⬜ 待处理  ·  🚧 进行中  ·  ⛔ 阻塞
优先级：P0 运行时 Bug / 架构缺陷 → P1 设计规范 → P2 清理与一致性

---

## 一、DDD 架构优化

### 已完成

| # | 项目 | 优先级 | 完成日 | 备注 |
|---|------|--------|--------|------|
| 01 | 修复 PhoneNumber 值对象（GetEqualityComponents 抛 NotImplementedException / IsValid 死代码 / IsPhoneNumber 恒 true） | P0 | 2026-08-24 | 值对象骨架已修复（`GetEqualityComponents` 已实现、死代码已删）。**2026-12-08 复核发现正则校验被注释**，已于同日 #29 恢复，现已真正校验中国手机号格式 |
| 03 | 仓储内部直接 `_dbContext.SaveChangesAsync()` — 双重 SaveChanges 风险（RoleRepository.AssignPermissionsToRoleAsync / UserRepository.AssignRolesToUserAsync） | P0 | 2026-08-31 | 去掉仓储方法内的 SaveChanges，持久化交回 Handler/UoW 统一提交 |
| 16 | 种子数据问题（明文密码 / 非法 email / 非法 phoneNumber） | P2 | 2026-09-04 | DbInitializer 重写：admin 用户用 DefaultPasswordHasher 哈希、email 规范、phoneNumber 规范；脏数据自愈机制 |
| 17 | 种子数据角色-权限、用户-角色关联未建立 | P2 | 2026-09-04 | admin 用户 → admin 角色 → *.* 权限（顶级通配，PolicyProvider 短路所有 permission 校验） |
| 04 | 聚合集合暴露为可变 `public ICollection<>`，外部绕过聚合直接改内部 | P0 | 2026-12-08 | `User.UserRoles`、`Role.RolePermissions` 改为私有 `List` 字段 + `IReadOnlyCollection` 只读视图；新增聚合方法 `AddRole/ReplaceRoles`、`AddPermission/ReplacePermissions`（同日改为差量同步 `SyncRoles/SyncPermissions`，见 #28）；仓储与 `DbInitializer` 的 6 处 `Add/Clear` 改为调用聚合方法。**关键前提**：`IReadOnlyCollection` 必须配 backend field（`_userRoles`/`_rolePermissions`）且属性返回字段本身，否则 EF 无法填充集合。<br>`Role.UserRoles` 按用户要求保留原样未改；`Permission.RolePermissions` 仍为可变 `ICollection<>`（属 #02 死导航保留项，未纳入封装）。<br>EF 已验证 `has-pending-model-changes` → 无模型变更，无需迁移 |
| 26 | **并发问题专项修复（5 项）** | P0 | 2026-12-08 | ①**账户锁定可被并发绕过**：`UserDomainService.ValidateUserAsync` 与 `Login.cshtml.cs` 的「读→内存自增→整体 UPDATE」在并行爆破下丢失更新，失败次数永远达不到阈值。改为 `IUserRepository.RecordFailedAccessAttemptAsync`，用 `ExecuteUpdateAsync` 在数据库侧原子 `AccessFailedCount = AccessFailedCount + 1`，再以条件 UPDATE 写 `LockoutEnd`；删除内存版 `User.RecordFailedAccessAttempt()`<br>②**唯一性无数据库约束（TOCTOU）**：`Role.Name/Code`、`Permission.Name/Code` 加唯一索引；`User` 用 `(Name, IsDeleted)` / `(Email, IsDeleted)` 组合唯一索引（软删除后可重建同名账号）；迁移 `20261208072308_AddUniqueIndexesForConcurrencySafety`；`UnitOfWork` 捕获 MySQL 1062 转 `DomainException`<br>③**`UpdateAsync` 全列覆盖**：改为仅在 `Detached` 时 `Update()`，已跟踪实体依赖变更追踪，消除丢失更新；同时修掉 `Login.cshtml.cs` 漏 `await`<br>④**Version 并发令牌**：见 #09<br>⑤**`DbInitializer` 多实例启动竞态**：`InitializeDatabase` 用 MySQL `GET_LOCK('accesshub:db-init', 60)` 串行化「迁移 + 种子」，`finally` 中 `RELEASE_LOCK` |
| 28 | `ReplaceRoles/ReplacePermissions` 先 Clear 再 `new` 同主键关联实例 → EF 跟踪冲突 | P1 | 2026-12-08 | 聚合经 `Include(UserRoles/RolePermissions)` 加载后，旧关联被标记 `Deleted` 仍留在 ChangeTracker；新实例主键（`UserId+RoleId` / `RoleId+PermissionId`）相同时抛 `another instance with the same key value is already being tracked`。改为差量同步 `User.SyncRoles` / `Role.SyncPermissions`：倒序移除目标外关联，`HashSet.Add` 判断补缺；仅实际增删才 `IncrementVersion()`，相同集合不再空转 UPDATE。原 `Replace*` 已删除 |

---

### 待处理

#### P0 — 运行时 Bug / 架构缺陷

| # | 项目 | 影响文件 | 问题要点 | 修复建议 | 状态 |
|---|------|----------|----------|----------|------|
| 02 | 聚合边界被打破，三聚合根互相深层 Include | `UserRepository.cs` L69-99 / `Role.cs` / `Permission.cs` / `UserRole.cs` / `RolePermission.cs` | `User/Role/Permission` 均为 AggregateRoot，但仓储 `GetByIdAsync` 仍 `Include→ThenInclude→ThenInclude` 穿透三个聚合根 | **2026-12-08 决策：暂缓，待出现实际性能问题再改。** `Role.UserRoles` 明确保留不动。<br>分析结论备查：<br>(a) `UserRepository` 三处 `ThenInclude(r => r.RolePermissions)`（L71/L85/L99）**无任何消费方**（权限走 `GetPermissionsAsync` 投影查询），纯笛卡尔积浪费，属可安全删除项<br>(b) `Role.UserRoles` / `Permission.RolePermissions` 是死导航，但用户决定保留<br>(c) 若将来要改，优先低风险止血：删无用 ThenInclude + 分页查询加 `AsSplitQuery()`，无需 EF Migration<br>(d) 原方案彻底拆分（去导航、只留 ID）成本高不建议 | ⏸️ 暂缓 |
| 23 | S17 升级哈希格式后，DbInitializer 自愈逻辑失效，每次启动重写 admin 密码（#16 与 S17 交互回归） | `DbInitializer.cs:EnsureSeedUser/IsHashLike`、`DefaultPasswordHasher.cs` L39-45 | S17 把哈希输出改为 `pbkdf2_sha256$<iter>$<salt>$<hash>`（含 `$`），但 `IsProperHash` 仍用 `Convert.FromBase64String` 判断 → 新格式解码抛 `FormatException` → 被 catch 返回 false → `EnsureSeedUser` 误判为脏数据，每次启动都 `UpdatePassword` 覆盖 admin 哈希。后果：①每次启动无谓写库；②管理员通过 API 改的 admin 密码会被种子重置回 "123" | ~~`IsProperHash` 复用 `hasher.ShouldRehash(...)`~~（否决：`ShouldRehash` 对旧格式合法哈希也返回 true，会把未改过密码的历史 admin 重置为 `123`）<br>**✅ 2026-12-08 按方案 B 已修**：`IsProperHash` 改为 `IsHashLike`，同时识别新格式（`pbkdf2_sha256$iter$salt$hash`：4 段 + 算法名 + 两段可 base64 解码）与旧格式（纯 base64 ≥ 48 字节）；只有两者都不像的脏数据（如明文 `123`）才 `UpdatePassword` 自愈，旧格式合法哈希交给登录时的惰性升级（`UserDomainService.ShouldRehash`，用真实密码重哈希）。同时把 `HashPassword` 移入真正需要写入的分支，避免每次启动白跑 600k 次 PBKDF2 | ✅ |
| 24 | **`AccessHubDbContext` 只重写了同步 `SaveChanges()`，未重写 `SaveChangesAsync()` → 软删除拦截在异步路径完全失效** | `AccessHubDbContext.cs`（历史：仅重写同步 `SaveChanges()`；现为 L33-48） | 软删除逻辑（`Deleted` → `Modified` + `IsDeleted = true`）只写在同步重写里；而 `UnitOfWork.SaveChangesAsync` 调用的是 `_context.SaveChangesAsync()`，走基类实现 → **拦截被跳过**。后果：任何 `_dbContext.Users.Remove(user)` 经异步路径都是**物理删除**。当前因 `DeleteUserCommandHandler` 走 `user.SoftDelete()` 领域方法而未暴露，但属于随时会踩的隐患 | 把 `SaveChanges()` 的拦截逻辑抽成私有方法，同时重写 `SaveChanges()` 与 `SaveChangesAsync(CancellationToken)`（注意 `base.SaveChanges(acceptAllChangesOnSuccess)` 参数要一起传递）。与 #10 一并收口<br>**✅ 2026-12-08 已修**：`SaveChanges()` 的拦截逻辑抽为 `ApplySoftDelete()`，并新增 `SaveChangesAsync(CancellationToken)` 重写调用同一逻辑 + `ApplyConcurrencyTokens()`，异步路径不再绕过软删除 | ✅ |

---

#### P1 — 设计规范 / 死代码激活

| # | 项目 | 影响文件 | 问题要点 | 修复建议 | 状态 |
|---|------|----------|----------|----------|------|
| 05 | 领域事件机制"接了线没通电"，AddDomainEvent 仍注释 | `User.cs`（构造函数 & `SoftDelete()` 两处 `AddDomainEvent`）、`UserCreatedDomainEvent.cs`、`UserCreatedDomainEventHandler.cs`、`UnitOfWork.cs:DispatchDomainEvents` | UoW 分发逻辑正确，但实际从未产生任何事件 | **✅ 2026-12-08 按方案 A 激活**：①MediatR 增加扫描 Domain 程序集（原仅扫 Application → Domain 层 Handler 永不注册、Publish 静默无效果）②`UnitOfWork.SaveChangesAsync` 时序改为「收集清空 → SaveChanges → 发布」，避免处理器读到未落库数据 ③打开 `User` 构造与 `SoftDelete` 的 `AddDomainEvent` ④补 `UserDeletedDomainEvent` 类型（原为幽灵引用，取消注释即编译失败）⑤`UserCreated`/`UserDeleted` Handler 实现审计日志。`AccessHub.Domain` 新增引用 `Microsoft.Extensions.Logging.Abstractions 9.0.3` | ✅ |
| 06 | `CreateUser` 应用层未做唯一性前置校验（CreateRole/CreatePermission 已做） | `CreateUserCommandHandler.cs` / `IUserRepository.ExistsAsync` | `ExistsAsync` 已定义但创建前未调用。**功能风险已被 #26② 兜底**：`(Name,IsDeleted)`/`(Email,IsDeleted)` 唯一索引 + 1062→DomainException，不会写入重复数据；但错误提示是通用的"数据已存在，违反唯一性约束"，无法区分用户名还是邮箱冲突 | 创建前 `await _userRepository.ExistsAsync(request.Username, request.Email)`，按冲突字段抛更明确的 DomainException（"用户名已存在"/"邮箱已被注册"） | ⬜ |
| 07 | Permission.UpdateXxx 没有任何校验，领域不变式缺失 | `Permission.cs:UpdateCode/UpdateName/UpdateDescription` L26/31/36 | Role/User 的 Update 有非空校验，Permission 三方法直接赋值 | 同 Role 风格，对 Code/Name 做 `IsNullOrWhiteSpace` 校验并抛 DomainException，可选加长度上限 | ⬜ |
| 08 | AuthCommand 直接返回域实体 `User?`，领域模型穿透到表现层 | `AuthCommand.cs` / `AuthCommandHandler.cs` / `AuthController.cs` | Handler `return await _userDomainService.ValidateUserAsync(...)` 返回实体，Controller 直读 user.Id/Name | 新增 `AuthUserDto`（只含 Id/Name/Email 等必要字段），Handler 返回 DTO | ⬜ |
| 09 | AggregateRoot.Version / IncrementVersion 死代码 + 未配并发令牌 | `AggregateRoot.cs` L7/L9、所有实体变更方法 | `IncrementVersion` 无人调用，Version 仅默认值 1 且非并发令牌 | 二选一：<br>(a) 启用乐观锁：变更方法末尾 IncrementVersion()，EF 配 `[ConcurrencyToken]`/`IsRowVersion()`<br>(b) 删除 Version 字段与 IncrementVersion 避免误导<br>**✅ 2026-12-08 采用 (a)**：`AggregateRootPropertyBuild` 增加 `.IsConcurrencyToken()`；`IncrementVersion()` 提升为 `IAggregateRoot` 公开方法；`AccessHubDbContext.ApplyConcurrencyTokens()` 对 `State==Modified` 的聚合根统一递增；`AddRole/SyncRoles/AddPermission/SyncPermissions`（只改子集合、不碰自身列）内部显式递增。冲突经 `UnitOfWork` 转 `DomainException("数据已被其他请求修改，请刷新后重试")` | ✅ |
| 10 | 软删除两套机制并存，语义混乱 | `AccessHubDbContext.ApplySoftDelete`（已删除）、`User.SoftDelete()`、`UserRepository.DeleteAsync` | 一套手动 `SoftDelete()` 置位，一套 `_dbContext.Remove()` 被拦截转软删。**#05 激活领域事件后新增风险**：`user.SoftDelete()` 会发 `UserDeletedDomainEvent`，而 `ApplySoftDelete` 只改状态、**不发事件，也不做重复删除校验**；`UserRepository.DeleteAsync` 一旦被调用，删除事件将静默丢失 | 统一保留 `SoftDelete()` 领域方法，**删除** `ApplySoftDelete` 拦截，并让 `UserRepository.DeleteAsync` 改为调用 `SoftDelete()`<br>**✅ 2026-12-08 已修**：移除 `ApplySoftDelete` 及两个 `SaveChanges` 重写中的调用；`UserRepository.DeleteAsync` 改为 `aggregate.SoftDelete()`（Detached 时才 `Update` 兜底）；全局查询过滤器保留；Role/Permission 维持硬删并在 Delete 命令加注释说明 | ✅ |
| 11 | 事务样板风格不一致（大部分没有 try/catch rollback） | `CreateUserCommandHandler.cs`、`DeleteUserCommand.cs`（有 try/catch）vs 其余 9 个：`UpdateUserCommand.cs`、`AssignUserRolesCommand.cs`、`CreateRoleCommand.cs`、`UpdateRoleCommand.cs`、`DeleteRoleCommand.cs`、`AssignRolePermissionsCommand.cs`、`CreatePermissionCommand.cs`、`UpdatePermissionCommand.cs`、`DeletePermissionCommand.cs`（仅 Begin/Commit） | 11 个命令 Handler 中仅 2 个有显式 `catch → Rollback`。**复核更正**：原清单把 CreateRole 列为"已有 catch"，实际没有。风险说明：`CommitTransactionAsync` 内部已对 SaveChanges/Commit 失败回滚；真正裸露的是"Commit 之前抛异常"（领域校验、不存在的实体等）时事务靠作用域 Dispose 隐式回滚——不丢数据，但语义不统一 | 统一所有 Handler：要么全部 try/catch/rollback，要么抽成 Behavior/装饰器（推荐），避免逐个复制 | ⬜ |
| 12 | 异常类型混用：DomainException 与 InvalidOperationException | `AssignUserRolesCommand.cs` L35、`AssignRolePermissionsCommand.cs` L35、`UserRepository.cs` L211、`RoleRepository.cs` L119 | "not found / 不存在" 在不同地方用不同异常，上层无法统一分类处理 | 规则：业务规则不满足 → DomainException；数据找不到 → EntityNotFoundException:DomainException 或统一 DomainException；不合法程序调用 → InvalidOperationException。AssignUserRoles 等不存在应归 DomainException | ⬜ |
| 27 | **前端未处理业务异常约定，`{code, error}` 被当成成功** | `pure-admin-thin/src/utils/http/index.ts`（响应拦截器成功分支）、`views/user/index.vue`、`views/permission/page/index.vue`、`views/client/index.vue`（各 catch） | 后端 `Program.cs` L222-249 的全局异常处理把 `DomainException` 返回为 **HTTP 200 + `{code:1001, error}`**；但 axios 响应拦截器成功分支直接 `return response.data`，**未校验 `code`**，视图随后无条件 `ElMessage.success("创建成功")`。后果：唯一键冲突、并发冲突等所有 DomainException 被静默吞掉，用户看到"创建成功"而实际失败。#26 的 ①②④ 修复全部依赖这条通道向用户反馈，因此当前等于**修了后端但用户看不到错误** | 在 axios 响应拦截器成功分支统一校验 `data?.code`：`code === 1001` 时 `ElMessage.error(data.error)` 并 `return Promise.reject(...)`；视图层保留 `catch` 兜底。改完回归：重复用户名创建、并发修改同一用户、重复角色编码<br>**✅ 2026-12-08 已修**：拦截器成功分支校验 `code === 1001` 后 `Promise.reject`（不弹提示，避免与视图重复）；新增导出 `withErrorMessage(title, error)` 统一把 `e.message` 拼到提示词后；`views/user` / `views/permission/page` / `views/client` 共 18 处 `catch` 改为 `ElMessage.error(withErrorMessage("…失败", e))`。`tsc --noEmit` 通过 | ✅ |
| 29 | PhoneNumber 正则校验被注释，格式校验形同虚设 | `PhoneNumber.cs` L13/L19-22 | `PhonePattern` 已定义，但 `if (!PhonePattern.IsMatch(value)) throw ...` 被 `// TODO: testing` 注释，构造只校验非空；叠加 #21（Validator 无手机号规则），非法号码可直接入库，说明 #01 的"正则校验"并未真正生效 | 恢复正则校验；同步补 #21 的 Validator 规则，两层都做（应用层友好提示 + 领域层最后防线）<br>**✅ 2026-12-08 已修**：取消注释恢复 `^1[3-9]\d{9}$` 校验，非法号码抛 `DomainException("手机号格式不正确：…")`，空值提示改为中文。**上线前核查已完成（2026-12-08）**：库内 1 条 `test` 账号（`1511111111`）已修正为 `15111111111`，复查已无非法号码 | ✅ |
| 30 | 其余命令完全没有 Validator（#21 扩展） | `CreateRoleCommand`/`UpdateRoleCommand`/`CreatePermissionCommand`/`UpdatePermissionCommand`/`AssignUserRolesCommand`/`AssignRolePermissionsCommand` | 上述命令此前无任何应用层校验：角色/权限名称编码可为空或超长；两个 Assign 的集合参数为 null 时 Handler 内 `Select` 直接 NRE | **✅ 2026-12-08 已修**：补齐 6 个 Validator（名称/编码 `NotEmpty` + `MaximumLength(50)`，描述 `MaximumLength(200)`，ID `NotEmpty`，集合参数 `NotNull` 但允许空集合表示清空）；统一由 `ValidationBehavior` 转 `DomainException` → HTTP 200 + `{code:1001}` | ✅ |

---

#### P2 — 死代码清理 & 一致性 & 编码

| # | 项目 | 影响文件 | 问题要点 | 修复建议 | 状态 |
|---|------|----------|----------|----------|------|
| 13 | `IRepository<T>.GetByIdAsync` 返回非空 `Task<TAggregate>`，但实现返回 null | `Domain.Base/IRepository.cs` L9 / 所有实现 | 签名 `Task<TAggregate> GetByIdAsync(TId id)` 误导，调用方不 null 检查会 NRE | 改成 `Task<TAggregate?> GetByIdAsync(TId id)`，Handler 调用点保留 null 判断或用 `!` 标注 | ⬜ |
| 14 | 未使用的仓储方法 | `IUserRepository.GetUserRolesAsync/GetByEmailAsync`、`IRoleRepository.GetRolePermissionsAsync/GetByNameAsync/GetByCodeAsync`、`IPermissionRepository.GetPermissionsByCodesAsync` | 定义并实现但 Application 层无人调用。**复核更正**：`IPermissionRepository.GetByCodeAsync/GetByNameAsync` 实际被 `UpdatePermissionCommand.cs` L39/L43 使用，不应列入未使用 | 扫一遍确认真无人用的删除；保留但计划用的 `[Obsolete]` 或 TODO 标记 | ⬜ |
| 15 | Handler 注入了未使用的依赖（两处） | `CreateUserCommandHandler.cs`（`UserDomainService`）、`CreateRoleCommand.cs` L19/L28（`IPermissionRepository _permissionRepository`） | 构造注入了但 Handle 内从未访问；CreateRole 的 `PermissionCodes` 关联功能也未实现（L42-45 注释占位） | 删掉对应字段与构造参数；`CreateRoleCommand.PermissionCodes` 要么实现关联逻辑，要么暂时移除该参数 | ⬜ |
| 18 | CQRS 文件命名/命名空间混乱 | `UpdateUserCommand.cs` / `DeleteUserCommand.cs` | 两文件**无 namespace 声明**，Command+Handler 同文件，与 CreateUser 拆分 + namespace 风格不一致 | 统一：要么都拆分（Command/Handler/Validator 独立文件 + namespace `AccessHub.Application.Commands.Users`），要么都合并，至少命名空间一致 | ⬜ |
| 19 | 文件编码 / BOM 不一致 | `Permission.cs`、`UserRole.cs`、`RolePermission.cs`、`RolePermissionConfiguration.cs`、`AuditableEntitySaveChangesInterceptor.cs` 等 | **2026-12-08 复核：已无乱码文本**（原 `User.cs`/`Role.cs` 等已清理，全项目未检出替换字符）；剩余问题是部分文件首行带 UTF-8 BOM，而 AGENTS.md 要求"UTF-8 无 BOM" | 统一去掉 BOM（纯格式改动，无功能影响）；可顺便统一换行符为 LF | ⬜ |
| 20 | DbInitializer.Seed 是同步方法，用 `context.SaveChanges()` 同步阻塞 | `DbInitializer.cs`（`Seed` 内 4 处 + `EnsureSeedUser` 1 处，共 5 处 `SaveChanges()`）、`Program.cs`（同步调用 `InitializeDatabase`） | ASP.NET Core 启动流程里同步 SaveChanges 易线程池饥饿；`InitializeDatabase` 也同步 | 改为 `SeedAsync` / `InitializeDatabaseAsync`，Program.cs 里 `await` 调用 | ⬜ |
| 21 | Validator 覆盖不全：CreateUser 缺手机号规则，UpdateUser 完全没有 Validator | `CreateUserCommandValidator.cs`、`UpdateUserCommand.cs` | CreateUser 仅 Username/Email/Password 规则，无 PhoneNumber；UpdateUser 连 Validator 都没有，非法 Email/手机号直接由领域层抛 `DomainException`，不是字段级校验提示 | ①CreateUser 加 `RuleFor(v => v.PhoneNumber).NotEmpty().Matches(@"^1[3-9]\d{9}$")`（与领域层正则一致）；②新增 `UpdateUserCommandValidator` 校验 Email/PhoneNumber<br>**✅ 2026-12-08 已修**：CreateUser 增加手机号 `NotEmpty + Matches`；新增 `UpdateUserCommandValidator`（Email + PhoneNumber）；同时把 `ValidationBehavior` 改为抛 `DomainException`（原先抛 `ValidationException` 会被全局异常处理当成未处理异常返回 500），现在校验错误走 HTTP 200 + `{code:1001, error}`，前端可显示具体字段原因。所有校验消息改为中文 | ✅ |
| 22 | Source 目录下的源码 / 测试项目未纳入审查 | `/workspace/accesshub/AccessHub/Source`、`TokenTest`、`ClientSample` | 本清单只覆盖 AccessHub.sln 主工程 | 主项目上述完成后，单独跑一遍附带项目 | ⬜ |
| 25 | 集成事件 CAP / Outbox 接入 | `AccessHub.Application/IntegrationEvents/`（示例已建）、`UnitOfWork.cs`、`AccessHubInfraServiceCollectionExtensions.cs` | **⏸️ 2026-12-08 决策：暂缓，等出现下游服务再接入。** 已完成集成事件示例并编译通过：`IIntegrationEvent` / `UserDeletedIntegrationEvent`（扁平契约，`TopicName=accesshub.user.deleted`）/ `IIntegrationEventPublisher` / `LoggingIntegrationEventPublisher`（仅日志，投递不可靠）/ `PublishUserDeletedIntegrationEventHandler`（领域事件→集成事件转换，位于 Application 层）。**架构无阻碍**：`UnitOfWork` 在事务内「先 SaveChanges 后发布事件」，正是 CAP outbox 写入的正确位置；应用层只依赖抽象，实现可下沉 Infrastructure。暂缓原因：当前无下游消费者，引入 RabbitMQ + 2 张 `cap.*` 表 + 轮询/重试是净负担 | 接入时 5 步（**业务代码零改动**）：<br>1) 加包 `DotNetCore.CAP` + `.MySql` + `.RabbitMQ`（可选 `.Dashboard`）<br>2) 新增 scoped `ITransactionAccessor`，由 `UnitOfWork` 在 Begin/Dispose 写入/清空<br>3) `CapIntegrationEventPublisher : IIntegrationEventPublisher` 放 Infrastructure，从 accessor 取事务传给 `ICapPublisher.PublishAsync`<br>4) 注册**必须**用 `x.UseEntityFramework<AccessHubDbContext>()`；**不要**用 `UseMySql(connStr)`，否则 CAP 自建连接 → 事务传不进去 → 退化为 dual-write 不一致<br>5) 换 DI 注册一行（`AccessHubAppServiceCollectionExtensions` L35）<br>**触发条件**：出现第二个可部署服务，或需通知外部系统（如用户禁用后踢掉下游会话） | ⏸️ 暂缓 |

---

## 二、安全与部署优化

### 已完成

| # | 项目 | 完成日 | 备注 |
|---|------|--------|------|
| S01 | 数据保护密钥持久化 | 2026-09-05 | `PersistKeysToFileSystem` + `SetApplicationName("AccessHub")`，重启不踢人 |
| S02 | Identity cookie 安全标志 | 2026-09-05 | SecurePolicy=Always + HttpOnly + SameSite=Lax |
| S03 | 反向代理 ForwardedHeaders | 2026-09-05 | `UseForwardedHeaders` 透传 X-Forwarded-Proto/For，修正 issuer 与 https 重定向 |
| S04 | Authorize 端点校验用户状态 | 2026-09-05 | IsActive/IsDeleted 校验，失效身份清除 cookie 重新登录 |
| S05 | EF Core 版本统一 | 2026-09-05 | 全项目统一 9.0.3，消除降级警告 |
| S06 | 敏感日志清理 | 2026-09-05 | 全项目无明文 password/secret 日志 |
| S07 | CSRF 防护（antiforgery） | 2026-09-05 | antiforgery cookie Secure+SameSite=None + X-CSRF-TOKEN header，登录表单注入 token |
| S08 | 限流 | 2026-09-05 | /connect/token 10/min/IP、/Account/Login 5/min/IP 防暴力枚举 |
| S09 | 健康检查 + 结构化日志 | 2026-09-05 | /health（含 DbContext 检查）+ 生产 JSON 控制台日志 |
| S10 | scope/permission 三层分离重构 | 2026-09-07 | scope（模块级 ahb.*）+ permission（资源.动作 perm.*）+ role；动态 PolicyProvider，新增 API 不碰 Program.cs |
| S11 | CORS 配置化 | 2026-09-07 | origins 移到 appsettings.json `Cors:AllowedOrigins`，生产按需改配置 |
| S12 | 自签 https 证书 | 2026-09-04 | SAN 含 localhost/127.0.0.1/LAN IP，前后端共用，消除混合内容拦截 |
| S13 | OpenIddict 种子客户端迁移到运行时 API + JSON 种子 | 2026-09-04 | `seeds/*.json` upsert，配置演进无需改代码 |
| S14 | 种子 admin 用户 + *.* 权限 | 2026-09-04 | admin → admin 角色 → *.* 权限（顶级通配，PolicyProvider 短路） |
| S15 | 安全响应头 | 2026-09-05 | X-Content-Type-Options=nosniff / X-Frame-Options=DENY / Referrer-Policy / X-XSS-Protection=0 |
| S16 | Critical 漏洞修复（4 项） | 2026-09-05 | 登录密码校验 + admin 后门移除 + scope 越权（交集校验）+ CSRF |
| S17 | 密码哈希迭代升级 | 2026-09-07 | 100k → **600k**(OWASP 2023);版本化哈希格式 `pbkdf2_sha256$iter$salt$hash`;`ShouldRehash` 惰性升级旧哈希 |
| S18 | 账户锁定 Lockout | 2026-09-07 | User.AccessFailedCount + LockoutEnd;5 次失败锁定 15 分钟;登录成功重置计数 |

---

### 待处理

| # | 项目 | 影响文件 | 问题要点 | 修复建议 | 状态 |
|---|------|----------|----------|----------|------|
| S19 | 生产 OpenIddict 证书 | `AccessHubInfraServiceCollectionExtensions.cs` L100-102 | 用开发证书 + `DisableAccessTokenEncryption()`，生产 access token 不加密 | 生产换 X509 正式证书（`AddEncryptionCertificate`/`AddSigningCertificate`），删除 `DisableAccessTokenEncryption()` | ⬜ |
| S20 | CSP 安全头未实现 | `Program.cs` L265 TODO | 无 `Content-Security-Policy`，SPA 易受 XSS 注入 | 配置 CSP（SPA 内联脚本需 nonce 或 `'unsafe-inline'`，或用严格 CSP） | ⬜ |
| S21 | Logout id_token_hint 强制校验 | `ConnectController.cs` Logout | 仅依赖前端可选传 id_token_hint，公共客户端无强制校验 | 公共客户端建议强制要求 id_token_hint 或 state 校验，防 CSRF 注销 | ⬜ |
| S22 | HSTS 配置未细化 | `Program.cs` L252-255 | 仅 `UseHsts()` 默认 30 天，未配 `max-age`/`preload`/`includeSubDomains` | 生产配置 Hsts.MaxAge(1y).IncludeSubDomains().Preload() | ⬜ |
| S23 | ForwardedHeaders KnownProxies 未配 | `Program.cs` L74-80 | 注释提示生产需配，当前未配允许客户端伪造转发头 | 生产配置 `KnownProxies.Add(IPAddress.Parse(...))` 限定代理 IP | ⬜ |
| S24 | Refresh Token 滚动/重用检测 | `ConnectController.cs` 刷新逻辑 | 未显式做 token rotation/recycling，依赖 OpenIddict 默认行为 | 评估是否需要显式 token recycling（刷新时签发新 refresh，旧 refresh 失效） | ⬜ |
| S25 | UserInfo 端点未按 scope 过滤字段 | `ConnectController.cs` Userinfo | 当前全量返回 name/email/roles/scope，未按请求 scope 过滤 | 按 token scope 决定返回字段（如无 email scope 不返回 email） | ⬜ |

---

## 三、建议执行顺序（批次化）

> 一次做一批，每批能独立编译通过，降低风险。

- **批次 1（DDD 必改 P0）**：#06（应用层唯一性提示）+ #07（Permission 校验）+ #15（删无用注入）。#21/#23/#29/#30 已于 2026-12-08 完成
- **批次 2（DDD 设计回归 P1）**：已全部完成（#04、#05、#09、#10，2026-12-08）
- **批次 3（DDD 大重构 P0）**：#02（聚合边界）— ⏸️ **已暂缓（2026-12-08 决策）**，待出现实际性能问题再评估；如需紧急止血，优先只删 `UserRepository` 三处无消费方的 `ThenInclude(r => r.RolePermissions)` + 分页查询加 `AsSplitQuery()`，无需 EF Migration
- **批次 4（DDD 一致性 P1）**：#08（Auth 改 DTO）+ #11（事务样板统一）+ #12（异常类型统一）+ #18（命名空间/文件风格）
- **批次 5（DDD 清理与编码 P2）**：#13 + #14 + #19 + #20
- **批次 6（安全基线 部署前必做）**：S19（生产证书）（S17 密码迭代 + S18 账户锁定 已完成）
- **批次 7（安全加固）**：S20（CSP）+ S21（Logout 强校验）+ S22（HSTS）+ S23（KnownProxies）
- **批次 8（可选）**：S24（Refresh Token 旋转）+ S25（UserInfo scope 过滤）
- **已完成（2026-12-08）**：#04、#05、#09、#10、#21、#23、#24、#27、#28、#29、#30；#02 / #25 暂缓。

---

## 备注

- 任何改动后跑：`dotnet build AccessHub.API/AccessHub.API.csproj -c Debug`（确认 0 错误）+ `dotnet ef migrations script`（确认 EF 模型未被误改）。
- 涉及实体关系 (#02/#04/#17) 改动后需要评估是否需要新增 EF Migration。
- 安全项（S 系列）改动后建议用 curl 跑一遍 OAuth 全流程（authorize → token → userinfo → refresh）确认无回归。
- 重构后端重启即可生效的范围：种子（JSON/seeds）、CORS（appsettings.json `Cors:AllowedOrigins`）、issuer（appsettings.json `OpenIddict:Issuer`）。
