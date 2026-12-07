# AccessHub

> 基于 ASP.NET Core + OpenIddict 的统一认证授权中心，为分散式系统提供 OAuth 2.0 / OpenID Connect 单点登录、API 资源保护与用户权限管理。

[![Watch the demo](Source/Readme/登录.gif)](Source/Readme/SSO登录.mp4)

---

## AccessHub 是什么

AccessHub 是一个**身份提供商（IdP）**，扮演企业/组织内的"中央登录入口 + 令牌签发中心"角色：

- **对终端用户**：一次登录，所有接入系统通用（SSO）。
- **对接入的客户端应用**：代为校验账号密码、签发 access_token / refresh_token / id_token。
- **对受保护的 API 资源**：提供令牌校验端点，API 无需自建密码表，只验令牌即可识别用户身份与权限。

系统由两个独立仓库组成：

| 组件 | 目录 | 角色 |
|------|------|------|
| **AccessHub 后端** | 本仓库根目录 | OAuth/OIDC 授权服务器 + 受保护 API + 用户/角色/权限管理 API |
| **pure-admin-thin 前端** | `../pure-admin-thin/`（独立仓库，需单独克隆） | 管理后台 SPA（用户/角色/权限/客户端管理） |

---

## 应用场景

### 1. 企业单点登录（SSO）

多个内部系统（OA、HR、报表、工单）接入同一个 AccessHub。员工在任一系统登录一次，访问其它系统无需重复登录。

### 2. 服务间调用鉴权

后端微服务通过 **客户端凭据流（client_credentials）** 拿到机器 token，调用彼此 API；无需用户参与，scope 限定可访问的 API 模块。

### 3. 第三方应用接入

外部 SaaS / 合作方应用作为**已注册客户端**，通过**授权码 + PKCE** 引导用户跳到 AccessHub 登录，拿到授权码换 token，访问用户授权范围内的 API。

### 4. 设备登录

智能电视、CLI 工具等无键盘设备通过**设备授权流**显示一个短码，用户在手机上完成授权，设备轮询拿到 token。

### 5. 统一用户/权限后台

管理员通过 pure-admin-thin 管理用户、角色、细粒度权限、注册新客户端并授予 scope，所有接入系统共用同一套身份数据源。

---

## 用户怎么用

### 终端用户视角

1. 访问某个接入系统 → 被重定向到 `https://<accesshub>/connect/authorize?client_id=...&redirect_uri=...`
2. 在 AccessHub 登录页输入用户名密码
3. 登录成功 → 重定向回接入系统，带上 `?code=...`
4. 接入系统后端用 `code` 换 access_token，调 API 时带 `Authorization: Bearer <token>`
5. token 过期用 refresh_token 静默续签

### 管理员视角

1. 访问 pure-admin-thin（默认 `https://localhost:8848`）
2. 用 admin 账号登录（种子账号见下文）
3. 在管理页完成：
   - **用户管理**：增删改用户、分配角色
   - **角色管理**：建角色、给角色分配细粒度权限（如 `user.read`、`client.write`）
   - **权限管理**：查看/维护权限定义（资源.动作模型）
   - **客户端管理**：注册新接入应用、配置 redirect_uri、授予 scope、启停

### 接入系统开发者视角

1. 在管理后台**注册一个客户端**，拿到 `client_id`（Public SPA 用 PKCE，机密服务用 `client_secret`）
2. 接入系统实现 OAuth 重定向 → 登录 → 换 token 的标准流程
3. 调用受保护 API 时带 `Authorization: Bearer <access_token>`
4. 按业务申请 scope（如 `ahb.usermgmt`），后端 Controller 按 scope + permission 双层校验

---

## 核心技术

### 技术栈

| 层 | 技术 | 版本 |
|----|------|------|
| Web 框架 | ASP.NET Core | 8.0 |
| OAuth/OIDC | OpenIddict | 7.2.0 |
| ORM | EF Core + Pomelo MySQL | 9.0.3 / 9.0.0 |
| 数据库 | MySQL | 8.0 |
| 应用层 | MediatR + FluentValidation | 12.4.1 / 11.11.0 |
| 前端 | Vue 3 + Vite + Pinia + Element Plus | — |

### 支持的 OAuth 流程

| 流程 | 端点 | 适用场景 |
|------|------|----------|
| 授权码 + PKCE | `/connect/authorize` → `/connect/token` | SPA / 移动端（公开客户端） |
| 客户端凭据 | `/connect/token` | 服务间调用（无用户） |
| 刷新令牌 | `/connect/token` | 续签 access_token |
| 设备授权 | `/connect/device` → `/connect/verify` | 无键盘设备 |
| 注销 | `/connect/logout` | 单点登出 |
| 用户信息 | `/connect/userinfo` | 按 token 取用户资料 |

### 三层授权模型（核心设计）

AccessHub 把"谁能做什么"拆成三个正交维度，避免常见的 scope 与角色混淆：

| 维度 | Claim | 命名 | 校验谁 | 例子 |
|------|-------|------|--------|------|
| **scope** | `scope` | `ahb.<模块>` | **客户端**被授权访问哪个 API 模块 | `ahb.usermgmt`、`ahb.clientmgmt` |
| **permission** | `permission` | `<资源>.<动作>` | **用户**被授权做哪个动作 | `user.read`、`client.write`、`role.delete` |
| **role** | `role` | 角色名 | 用户聚合多权限的身份 | `admin` |

**通配规则**：`*.*`（顶级，超管）、`<模块>.all`（模块通配）会短路所有具体 permission 校验。

**Controller 双层授权**（示例）：

```csharp
[Authorize(Policy = "ahb.usermgmt")]        // 客户端必须有 usermgmt scope
public class UserController : ControllerBase
{
    [Authorize(Policy = "perm.user.read")]   // 用户必须有 user.read 权限
    public async Task<IActionResult> Get(Guid id) { ... }
}
```

**动态策略**：策略按命名约定由 `AccessHubPolicyProvider` 运行时解析，**新增 API 资源无需改 `Program.cs`**，只在 Controller 写 `[Authorize(Policy="...")]` 即可。

### 安全特性

| 特性 | 实现 |
|------|------|
| 密码哈希 | PBKDF2-SHA256，600k 迭代；旧哈希惰性升级（`ShouldRehash`） |
| 账户锁定 | 连续失败 5 次锁 15 分钟 |
| CSRF | antiforgery token + SameSite cookie |
| 限流 | `/connect/token` 10/min/IP，`/Account/Login` 5/min/IP |
| 安全头 | `X-Content-Type-Options` / `X-Frame-Options` / `Referrer-Policy` |
| 数据保护密钥持久化 | 文件系统持久化，重启不踢人 |
| 反向代理转发头 | `ForwardedHeaders` 透传，修正 issuer 与 HTTPS 重定向 |
| 健康检查 | `/health`（含 DbContext 连通性） |

---

## 开发者怎么集成

### 环境要求

- .NET 8.0 SDK
- MySQL 8.0
- Node.js 18+ / pnpm
- Git

### 快速启动

1. **准备数据库**

```bash
mysql -u root -p
CREATE DATABASE accesshub CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
```

2. **配置连接**：编辑 `AccessHub.API/appsettings.json`

```json
"ConnectionStrings": {
  "Mysql": "Server=localhost;Port=3306;Database=accesshub;User ID=appuser;Password=你的密码;AllowPublicKeyRetrieval=True;SslMode=None;"
},
"OpenIddict": {
  "Issuer": "https://<你的可访问地址>:5700"
},
"Cors": {
  "AllowedOrigins": [ "https://<你的前端地址>:8848" ]
}
```

> 连接串键名必须是 `Mysql`。文件里的 `DefaultConnection` 是已停用的 SQL Server 配置，修改它不会生效。

3. **启动后端**（首次启动自动迁移 + 种子）

```bash
cd AccessHub
dotnet run --project AccessHub.API
```

种子数据（启动时自动注入）：
- **用户**：`admin` / `123`（首次登录后请立即改密）
- **角色**：`admin`（含 `*.*` 顶级通配权限）
- **客户端**：`userManageWebClient`（pure-admin-thin 用，PKCE 公开客户端）

4. **启动前端**

前端是与本仓库同级的独立仓库，需先克隆：

```bash
# 在 AccessHub 的同级目录执行
git clone git@github.com:Xia-Qi/pure-admin-thin.git

cd pure-admin-thin
pnpm install
pnpm dev
```

5. **访问**

- 管理后台：`https://localhost:8848`
- 后端 API：`https://localhost:5700`
- Swagger：`https://localhost:5700/swagger/index.html`
- 健康检查：`https://localhost:5700/health`

> 前后端都使用开发自签 HTTPS 证书（后端 `AccessHub.API/certs/dev.crt|dev.key`，前端 `pure-admin-thin/certs/`）。后端证书 SAN 覆盖 `localhost` / `127.0.0.1` / `192.168.52.129`，用于支持 `crypto.subtle`（PKCE SHA-256）并消除混合内容拦截；浏览器首次访问需手动信任。

### 接入新客户端应用

**方式 A：通过管理后台 UI 注册**（推荐）
在 pure-admin-thin「客户端管理」页新建客户端，配置 redirect_uri 并勾选授予的 scope。

**方式 B：通过 JSON 种子文件**（适合基础设施即代码）
在 `AccessHub.API/seeds/` 放一个 `<clientId>.json`，启动时自动 upsert：

```json
{
  "clientId": "my-spa-app",
  "displayName": "我的 SPA 应用",
  "clientType": "Public",
  "redirectUris": [ "https://my-app.example.com/callback" ],
  "postLogoutRedirectUris": [ "https://my-app.example.com/login" ],
  "permissions": [
    "ept:authorization", "ept:token", "ept:end_session",
    "gt:authorization_code", "gt:refresh_token",
    "rst:code", "ft:pkce",
    "scp:openid", "scp:profile", "scp:email", "scp:offline_access",
    "scp:ahb.usermgmt"
  ],
  "requirements": [ "ft:pkce" ]
}
```

重启后端即生效，无需改代码或删库。

### 接入系统实现登录（授权码 + PKCE）

1. 前端生成 `code_verifier` 与 `code_challenge`（SHA-256 + Base64URL）
2. 重定向到：
   ```
   https://<accesshub>/connect/authorize?
     client_id=<你的client_id>&
     redirect_uri=<你的回调>&
     response_type=code&
     scope=openid profile email roles offline_access ahb.usermgmt&
     state=<随机state>&
     code_challenge=<code_challenge>&
     code_challenge_method=S256
   ```
3. 用户登录后回到回调地址，拿到 `?code=...`
4. 后端用 code + code_verifier 换 token：
   ```
   POST https://<accesshub>/connect/token
   Content-Type: application/x-www-form-urlencoded

   grant_type=authorization_code
   code=<上一步的code>
   redirect_uri=<同上回调>
   client_id=<你的client_id>
   code_verifier=<第1步的verifier>
   ```
5. 拿到 `access_token` / `refresh_token` / `id_token`

### 新增 API 资源并保护

1. 在 `DbInitializer.cs` 的 `permissionDefs` 加权限定义（如 `report.read`）
2. 在角色管理页给对应角色分配该权限
3. 在 Controller 上挂双层授权：
   ```csharp
   [Authorize(Policy = "ahb.reportmgmt")]
   public class ReportController : ControllerBase
   {
       [Authorize(Policy = "perm.report.read")]
       public async Task<IActionResult> Get() { ... }
   }
   ```
4. 在 `OpenIddictSetup.EnsureScopesAsync` 注册 `ahb.reportmgmt` scope
5. 给需要访问的客户端授予 `scp:ahb.reportmgmt`

无需改 `Program.cs`，`AccessHubPolicyProvider` 会按命名约定动态解析策略。

### 生产部署清单

- [ ] 替换自签证书为正式 HTTPS 证书（前后端共用）
- [ ] OpenIddict 换正式 X509 加密/签名证书，删除 `DisableAccessTokenEncryption()`
- [ ] `OpenIddict:Issuer` 改为对外可达的固定 URL
- [ ] `Cors:AllowedOrigins` 改为生产前端域名
- [ ] `ForwardedHeadersOptions.KnownProxies` 配置已知代理 IP
- [ ] 配置 CSP / HSTS（`max-age=1y` + `includeSubDomains` + `preload`）
- [ ] admin 账号改强密码
- [ ] 日志接入 ELK / Loki（生产已输出 JSON 控制台日志）

---

## 项目结构

```text
AccessHub/                       # 本仓库（后端）
├── AccessHub.API/               # 表现层：Controllers, Pages(Login), Program.cs
│   ├── Authorization/           #   动态 PolicyProvider
│   ├── Controllers/             #   Connect/Auth/User/Role/Permission/Client
│   ├── Pages/Account/           #   Razor 登录页
│   ├── seeds/                   #   客户端种子 JSON（运行时 upsert）
│   └── certs/                   #   开发自签 HTTPS 证书
├── AccessHub.Application/       # 应用层：CQRS Commands/Handlers/Validators
├── AccessHub.Domain/            # 领域层：实体、值对象、领域服务、仓储接口
├── AccessHub.Infrastructure/    # 基础设施：EF Core、仓储实现、OpenIddict 配置、迁移
├── Domain.Base/                 # 领域基础：AggregateRoot/IRepository/IUnitOfWork
├── ClientSample/                # 接入示例：ApiSource1（资源服务）/ WebClient1（客户端）
├── TokenTest/                   # 令牌调试控制台
├── Source/Readme/               # README 演示素材（GIF / MP4 / 截图）
├── AccessHub.sln
├── .editorconfig                # 统一编码与排版
└── .gitattributes               # 换行与二进制文件规则

../pure-admin-thin/              # 同级独立仓库（前端管理后台，需单独克隆）
```

## 持续更新

- **监控、日志、网关**：可参考 [APIGatewaySample](https://github.com/Xia-Qi/APIGatewaySample) 集成。
- **其它授权模式**：按需扩展。
- **基础功能**：人员、权限、角色、权限范围的管理。

---

## 许可证

MIT License。
