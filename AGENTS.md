# AGENTS.md

面向 AI 编码助手的项目约定。开始任务前先读本文件；待办与已知缺陷见 `ToDoList.md`。

## 1. 项目概览

- AccessHub：基于 ASP.NET Core 8 + OpenIddict 7.2 的 OAuth 2.0 / OIDC 认证授权中心。
- 解决方案：`AccessHub.sln`，共 8 个项目。
- 项目依赖方向（只允许向下引用）：

```text
AccessHub.API ──→ AccessHub.Application ──→ AccessHub.Domain ──→ Domain.Base
      │                                          ↑
      └──────────→ AccessHub.Infrastructure ─────┘
```

- `AccessHub.Application` 不引用 `AccessHub.Infrastructure`。
- 前端 `pure-admin-thin` 是同级目录下的独立仓库 `../pure-admin-thin/`，不在本仓库内。

## 2. 常用命令

```bash
# 编译（提交前必须通过）
dotnet build AccessHub.sln

# 运行后端（HTTPS 5700）
dotnet run --project AccessHub.API

# 新增迁移（启动时会自动 Migrate，不要执行 database update）
dotnet ef migrations add <Name> -p AccessHub.Infrastructure -s AccessHub.API
```

- 当前没有测试项目，改动后以 solution 编译通过为最低验证标准。
- Swagger 仅在 Development 环境启用：`https://localhost:5700/swagger/index.html`。

## 3. 配置与运行前置

- .NET 8 SDK，版本由 `global.json` 约束。
- MySQL 8；连接串读取 `AccessHub.API/appsettings.json` 的 `ConnectionStrings:Mysql`。
- `ConnectionStrings:DefaultConnection` 是已停用的 SQL Server 配置，修改它不会生效。
- 前端启动：`../pure-admin-thin` 下 `pnpm install && pnpm dev`，地址 `https://localhost:8848`。

## 4. 代码约定

- 编码 UTF-8 无 BOM、换行 LF、缩进 4 空格，以根目录 `.editorconfig` 为准。
- 全部项目启用 `Nullable`、`ImplicitUsings`；C# 文件使用 file-scoped namespace。
- I/O 一律 `async/await`，禁止 `.Result`、`.Wait()`。
- Controller 不得直接访问 `DbContext` 或仓储，业务逻辑走 Application 层。
- 异常约定（`ToDoList #12` 最终收口前）：
  - 业务规则不满足 → `DomainException`
  - 数据不存在 → `DomainException`
  - 不要用 `InvalidOperationException` 表示业务失败。
- 聚合封装（`ToDoList #04`）：不要从外部直接 `Add/Clear` 聚合内的集合，通过聚合方法变更。
- 事务写法以 `CreateUserCommandHandler` 为准：`Begin → try → Commit → catch Rollback`。`CreateRoleCommandHandler` 目前只有 `Begin/Commit`、没有 `catch`，属于 `ToDoList #11` 待统一项，不要照抄。

## 5. 授权相关（改 API 必读）

- Controller 级挂 scope 策略，Action 级挂权限策略：

```csharp
[Authorize(Policy = "ahb.usermgmt")]
public class UserController : ControllerBase
{
    [Authorize(Policy = "perm.user.read")]
    public async Task<IActionResult> Get(string username) { ... }
}
```

- 新增权限：在 `DbInitializer.cs` 的 `permissionDefs` 增加定义。
- 新增 scope：在 `OpenIddictSetup.EnsureScopesAsync` 注册 `ahb.<模块>`。
- 策略由 `AccessHubPolicyProvider` 按命名约定动态解析，**不要**往 `Program.cs` 里加策略。
- `*.*`（顶级）与 `<模块>.all`（模块级）会短路所有具体 permission 校验。

## 6. 已知坑

- 首次启动自动执行迁移 + 种子（`admin` / `123`），不要手动 `database update`，也不要再生成 `InitialCreate`。
- 部分历史文件曾以 GBK 保存导致中文乱码（`ToDoList #19`），编辑后确认保存为 UTF-8。
- 软删除存在两套机制：`DbContext` 拦截 `Deleted` 与 `User.SoftDelete()`。不要新增第三种语义，`ToDoList #10` 收口前保持现状。
- `appsettings.json` 含明文数据库密码；不要提交真实生产凭据。
- `UserRepository` 等存在跨聚合 `Include`（`ToDoList #02`），修改查询前先读该条，避免继续加深聚合穿透。

## 7. 完成定义

- `dotnet build AccessHub.sln` 通过。
- 修复 `ToDoList.md` 条目时，同步更新其状态与完成日期。
- 不提交 `bin/`、`obj/`、`AccessHub.API/keys/` 及真实密码。
- 行为、接口、启动方式发生变化时同步更新 `README.md`。

## 8. 文档分工

- `README.md`：项目定位、运行步骤、接入方式。
- `ToDoList.md`：待办、已知缺陷、DDD 优化项（权威任务源）。
- `Openiddict.md`：OpenIddict 配置说明。
