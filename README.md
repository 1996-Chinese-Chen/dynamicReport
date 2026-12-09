# Dynamic Report System · 多租户动态通用报表平台

一套可直接运行、可自行验证的报表平台：多租户隔离、动态数据源、SQL 模板、参数化执行、Excel 导出、AI 生成 SQL，并内置 MCP Server 供 AI 客户端调用。

- 后端：.NET 10 + Clean Architecture（Domain / Application / Infrastructure / Api）+ MediatR CQRS + SqlSugar
- 前端：Vue 3 + TypeScript + Vite + Naive UI + Monaco Editor
- 系统库：PostgreSQL；业务库：PostgreSQL / MySQL / SQL Server / Oracle / SQLite / 达梦 / 人大金仓
- 集成：官方 ModelContextProtocol.AspNetCore SDK（`/mcp`）、EPPlus 8 导出

---

## 一、快速启动（Docker，一条命令）

```bash
docker compose up -d --build
```

启动后：

| 内容 | 地址 |
| --- | --- |
| 前端 + API | http://localhost:5000 |
| 健康检查 | http://localhost:5000/health |
| OpenAPI 文档 | http://localhost:5000/openapi/v1.json |
| MCP Server | http://localhost:5000/mcp |
| PostgreSQL | localhost:5432（report / report123） |

首次启动会自动执行 `init-db/` 下的脚本：建表、种子账号、演示业务库 `demo_business`、演示数据源与两张报表模板。

### 默认账号

| 角色 | 账号 | 密码 | 说明 |
| --- | --- | --- | --- |
| 平台超级管理员 | admin@system.local | admin123 | 可管理租户，无租户上下文 |
| 租户管理员 | tenantadmin@system.local | admin123 | 默认租户，带演示数据源与模板 |
| 演示租户管理员 | demo_admin@demo.local | admin123 | E2E 脚本创建，可忽略 |

> 建议用 `tenantadmin@system.local` 体验完整流程（已有数据）；用 `admin@system.local` 体验租户管理。

---

## 二、本地开发

### 1. 启动系统库

```bash
docker compose up -d postgres
```

### 2. 启动后端

```bash
dotnet build DynamicReport.slnx -c Debug
dotnet src/DynamicReport.Api/bin/Debug/net10.0/DynamicReport.Api.dll
```

> 在仓库根目录执行（内容根目录 = 仓库根，`wwwroot/exports` 导出文件才能正常访问）。
> 默认监听 5000；如需换端口：`set ASPNETCORE_URLS=http://localhost:5000`。

### 3. 启动前端

```bash
cd web
npm install
npm run dev
```

打开 http://localhost:5173 ，Vite 已代理 `/api`、`/exports`、`/mcp` 到 `http://localhost:5000`。

前端构建：`npm run build`（vue-tsc 类型检查 + vite 打包）。

---

## 三、核心功能与验证路径

用 `tenantadmin@system.local / admin123` 登录后：

1. **工作台**：数据源 / 模板 / 执行次数统计。
2. **数据源**：已内置「演示业务库 (demo_business)」，可「测试连接」「刷新元数据」「查看元数据树」。
3. **报表模板**：内置「区域销售汇总」「销售订单明细」；进入编辑器可用 Monaco 编写 SQL，左侧元数据树默认折叠表、点击展开字段，可插入表 / 字段 / 视图 / 函数 / 存储过程。
   - **参数用法**：在 SQL 中直接写 `@参数名` 即可，保存时会自动识别并同步到「参数」页签（日期类参数自动给当天默认值）。
   - 手工改过 SQL 后直接保存也不会漏参数；历史模板若缺参数定义，执行时会提示到编辑器点「从 SQL 同步」并保存。
4. **运行报表**：选择模板 → 填参数 → 执行 → 表格结果 → 导出 Excel / CSV。
5. **执行日志**：每次执行都有记录（状态、行数、耗时、错误信息）。
6. **成员管理**：新增成员、改角色、重置密码；平台超管可为成员指定所属租户（表格含「所属租户」列）。
7. **AI 配置**：为当前租户配置 OpenAI / DeepSeek / Ollama / 自定义（OpenAI 兼容），可一键「获取模型」从服务商拉取模型列表并选择，也可手动填写；可测试连通性，配置后模板编辑器可用自然语言生成 SQL。
8. **MCP 集成**：查看内置 MCP 端点与 8 个工具，配置外部 MCP Server。

用 `admin@system.local` 登录还可进入**租户管理**：新建租户（自动创建该租户的管理员账号）、启停租户。

> 用户与租户怎么绑定：新建租户时填写的「管理员登录邮箱 / 初始密码」会自动创建一个归属该租户的管理员；之后在「成员管理」新增成员时选择「所属租户」即可。平台超管本人不隶属任何租户，用右上角租户切换器进入某个租户视角。

### 异步导出说明

导出的 Excel 保存在 `wwwroot/exports/`，通过 `/exports/xxx.xlsx` 直接下载；Docker 中该目录挂载为 `exports` 卷。

---

## 四、MCP 接入（给 AI 客户端用）

内置 MCP Server 使用官方 `ModelContextProtocol.AspNetCore` SDK，Streamable HTTP（Stateless）。

端点：`http://localhost:5000/mcp`，鉴权：**租户 API Key**（`X-Api-Key: dr_xxx`，或 `Authorization: Bearer dr_xxx`）。
不再接受登录 JWT；Key 在前端「API 密钥」页面创建，可限制模板范围与 QPS/日配额。

工具列表：

| 工具 | 作用 |
| --- | --- |
| `list_datasources` | 列出当前租户数据源 |
| `get_metadata` | 读取表 / 字段元数据 |
| `execute_sql_preview` | 预览执行 SELECT（限制行数） |
| `list_templates` | 检索报表模板 |
| `get_template_detail` | 获取模板 SQL 与参数 |
| `create_template` | 创建模板 |
| `update_template` | 更新模板 |
| `test_datasource` | 测试数据源连通性 |

客户端配置示例（Claude Desktop / Cursor）：

```json
{
  "mcpServers": {
    "dynamic-report": {
      "type": "http",
      "url": "http://localhost:5000/mcp",
      "headers": { "X-Api-Key": "dr_xxxxxxxx" }
    }
  }
}
```

> API Key 通过前端「API 密钥」页面创建（`POST /api/api-keys`），创建时只返回一次。
> 工具调用以该 Key 的租户身份与模板范围执行，自动做租户隔离；超限返回 429。

---

## 五、多租户与权限

- 所有业务表带 `tenant_id`，通过 MediatR `TenantBehavior` 行级隔离。
- 角色：`SuperAdmin`（tenant_id 为空）/ `TenantAdmin` / `User` / `Viewer`。
- 密码使用 PBKDF2-SHA256（100000 次迭代）存储。
- JWT 中携带 `tenant_id` / `role`，控制器统一 `[Authorize]`。

### 平台超管的租户上下文

`SuperAdmin` 本身不属于任何租户，而数据源、模板、AI 配置、MCP、执行日志都需要租户上下文。
因此顶栏为超管提供了**租户切换器**：

- 选中租户后，前端每个请求自动带 `X-Tenant-Id: <租户ID>`，后端只对 `SuperAdmin` 生效（租户用户传该头会被忽略，无法越权）。
- 数据源、模板、运行报表、AI 配置、MCP 集成都按所选租户工作，可以像该租户管理员一样操作。
- 执行日志对超管是**跨租户视图**：默认展示全部租户，表格含“租户”列，可按租户下拉筛选。
- 未选择租户时，需要租户上下文的接口返回 `NO_TENANT`，前端顶部会先自动落在第一个可用租户上。

---

## 六、演示业务库

`init-db/99-demo-db.sql` + `99-demo-data.sql` 会在系统库同一实例创建 `demo_business` 库：

- `sales_orders`（600 行）
- `products`（6 行）
- `customers`（6 行）

演示数据源连接串中的 `{PGHOST}` / `{PGPORT}` 占位符由服务端按环境变量解析：

| 运行方式 | REPORT_PG_HOST |
| --- | --- |
| 本机运行 API | `localhost`（默认） |
| Docker Compose | `postgres`（compose 已注入） |

---

## 七、多数据库实测

已用 Docker 实测 5 种数据库的完整链路（建数据源 → 测试连接 → 刷新元数据 → 建模板 → 执行 → 导出 Excel）：

| 数据库 | 镜像 | 连接串 |
| --- | --- | --- |
| PostgreSQL | postgres:16 | `Host=localhost;Port=5432;Database=demo_business;Username=report;Password=report123` |
| MySQL 8.4 | mysql:8 | `Server=localhost;Port=3306;Database=sample_business;Uid=report;Pwd=report123;` |
| SQL Server 2022 | mcr.microsoft.com/mssql/server:2022-latest | `Server=localhost,1433;Database=sample_business;User Id=sa;Password=Report123!Strong;TrustServerCertificate=True;` |
| Oracle 23ai Free | gvenzl/oracle-free:23-slim | `Data Source=localhost:1521/FREEPDB1;User Id=report;Password=report123;` |
| SQLite 3 | 本地文件 | `Data Source=<仓库目录>/data/demo_sqlite.db` |

### 启动与导入演示数据

```bash
docker compose --profile multidb up -d

# MySQL
docker cp init-db/multi-db/mysql.sql drs-mysql-test:/tmp/seed.sql
docker exec drs-mysql-test sh -c "mysql -ureport -preport123 sample_business < /tmp/seed.sql"

# SQL Server
docker exec drs-mssql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "Report123!Strong" -C -Q "IF NOT EXISTS (SELECT * FROM sys.databases WHERE name='sample_business') CREATE DATABASE sample_business"
docker cp init-db/multi-db/sqlserver.sql drs-mssql:/tmp/seed.sql
docker exec drs-mssql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "Report123!Strong" -C -d sample_business -i /tmp/seed.sql

# Oracle（等日志出现 DATABASE IS READY TO USE 再执行）
docker cp init-db/multi-db/oracle.sql drs-oracle:/tmp/seed.sql
docker exec drs-oracle sqlplus -S report/report123@//localhost/FREEPDB1 "@/tmp/seed.sql"

# SQLite（生成 data/demo_sqlite.db，120 行）
node --experimental-sqlite tools/make-sqlite-demo.cjs
```

### 一键验证

```powershell
powershell -ExecutionPolicy Bypass -File tools/verify-multidb.ps1
# 只验某几个：-Types "MySQL,Oracle"
```

共 28 项检查（每库 7 项），当前全部通过。

### 跨库实现要点

- 模板 SQL 统一写 `@参数名`；Oracle 在执行时自动改写为 `:参数名` 并开启 `BindByName`。
- 参数名在库中统一存为 `@Name`，绑定时去掉前缀；外部传参按裸名（`StartDate`）或带 `@` 都能识别。
- 日期形态字符串（`yyyy-MM-dd`）在 PostgreSQL / Oracle 上先转 `DateTime` 再绑定，避免隐式转换失败。
- 元数据按方言读取：PG 用 `pg_tables`，MySQL / SQL Server 用 `information_schema`，Oracle 用 `user_tables` / `user_tab_columns`，SQLite 用 `sqlite_master` / `PRAGMA table_info`。

### 达梦 / 人大金仓

这两类需要厂商镜像与授权，本次未实测。代码当前按 PostgreSQL 协议连接（人大金仓兼容 PG 协议，理论上可用）；达梦需要替换为 `DmProvider` 驱动，接入点只有 [DatasourceFactory.cs](src/DynamicReport.Infrastructure/Persistence/DatasourceFactory.cs) 一处。

> 如果 API 跑在容器里，连接串中的 `localhost` 要换成宿主机 `host.docker.internal`，或同一 compose 网络里的服务名（`mysql-test` / `mssql-test` / `oracle-test`）。

---

## 八、目录结构

```
src/
  DynamicReport.Domain/         实体与枚举
  DynamicReport.Application/    CQRS 命令/查询、校验器、Pipeline Behaviors
  DynamicReport.Infrastructure/ SqlSugar 上下文、数据源工厂、导出、JWT
  DynamicReport.Api/            Controllers、MCP 工具、中间件、Program
web/                            Vue 3 前端
init-db/                        数据库初始化脚本（按文件名顺序执行）
init-db/multi-db/               MySQL / SQL Server / Oracle 演示数据
tools/verify-e2e.ps1            后端端到端验证脚本（28 项）
tools/verify-multidb.ps1        多数据库端到端验证脚本（28 项）
tools/make-sqlite-demo.cjs      生成 SQLite 演示库
data/                           SQLite 演示库文件（生成产物）
sdk/csharp/                     C# SDK（密钥鉴权、模板/预览/运行/下载）
sdk/typescript/                 TypeScript / JavaScript SDK
docker-compose.yml              postgres + api 一键启动
Dockerfile                      前端 + 后端一体化镜像
```

---

## 九、自检脚本

后端 28 项端到端验证（登录、租户、数据源、元数据、模板、执行、导出、MCP、AI 配置、用户、越权）：

```powershell
powershell -ExecutionPolicy Bypass -File tools/verify-e2e.ps1
```

要求 API 运行在 `http://localhost:5000`。

---

## 十、API 密钥与开放接口（SDK）

第三方系统用租户自己生成的密钥调用报表，无需登录账号。

1. 登录后左侧「API 密钥」→「生成密钥」：填写名称、勾选允许调用的报表模板（不选=全部）、可选过期时间。
2. 完整密钥只在创建时显示一次（`dr_` 开头），请立即复制保存；列表里只保留前缀。
3. 调用时请求头带 `X-Api-Key: dr_xxx`；密钥禁用/过期返回 401，调用未授权模板返回 403（`API_KEY_SCOPE_DENIED`）。

| 方法 | 路径 | 说明 |
| --- | --- | --- |
| GET | `/api/open/templates` | 密钥可调用的模板及参数定义 |
| POST | `/api/open/reports/{id}/preview` | 预览数据（`parameters` + `maxRows`，最多 500 行） |
| POST | `/api/open/reports/{id}/run` | `format=json` 返回数据；`format=xlsx/csv` + `delivery=file` 直接返回文件；`delivery=url` 返回签名下载链接 |
| GET | `/api/open/download?token=...` | 通过签名链接下载（默认 30 分钟有效，无需密钥） |

SDK 与完整示例见 [sdk/README.md](sdk/README.md)。

```powershell
# 最小调用示例
curl.exe -H "X-Api-Key: dr_xxx" http://localhost:5000/api/open/templates
```

签名下载链接有效期可用配置 `ApiKey:DownloadUrlMinutes`（1–1440）调整；生产环境建议单独配置 `ApiKey:DownloadSecret`，未配置时回退使用 `Jwt:Secret`。
