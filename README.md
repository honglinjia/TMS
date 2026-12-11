# TMS 运输管理系统 · 演示工程

本工程按《TMS 运输管理系统 PRD》V2.0（P2 增补草案）开发，技术栈锁定为 **ABP + Vue + Uniapp（uni-app H5）**，实现 PRD 中 P0 核心闭环（订单 → 审核进池 → 派车 → 接单 → 提货/节点 → 异常 → 签收回单 → 计费对账）、P1 三项增强（REP 报表看板、TRK 轨迹预警、INT 接口对接）、一期增强补齐（DIS-04/TRK-01/02/FIN-02/RPT-05）、**P2 二期四模块**（M1 承运商绩效 CAR-05/RPT-04、M2 客户门户 POR-01~04、M3 智能调度 SCH-01~02、M4 发票与总账 FIN-03~04）及 **P3/P4 生产化增强**（JWT 登录鉴权、天地图真实路径规划、运维健康探针、真实 HTTP 接口调用、真实邮件投递、角色权限校验）。代码严格对应需求编号、状态机、字段校验与接口清单。

## 目录结构

后端按 **ABP 标准分层架构**（Layered Architecture）拆分为 7 个项目，依赖方向自下而上：

```
tms/backend/
├── TMS.Domain.Shared/        领域共享：枚举、业务异常（无上层依赖）
├── TMS.Domain/               领域层：实体、状态机、业务规则
├── TMS.Application.Contracts/ 应用契约：DTO / Input / Output
├── TMS.EntityFrameworkCore/  基础设施：DbContext、数据种子、SQLite 持久化
├── TMS.Application/          应用服务：订单/派车/执行/财务/主数据/地图代理/报表/轨迹预警/接口对接
├── TMS.HttpApi/              HTTP API：REST 控制器
├── TMS.HttpApi.Host/         宿主：Program、模块装配、异常中间件、appsettings
└── TMS.slnx                  .NET 11 解决方案（7 个项目）

tms/
├── web/              Vue 3 + Vite + Element Plus 工作台（localhost:5173）
├── h5/               uni-app（H5 平台）司机端（localhost:8080）
├── docs/             业务口径定稿、PRD P1/P2 需求增补、PRD 回填脚本、P2 排期方案
└── tests/            端到端验收脚本 acceptance.py（P0 17 + P1 14 + 一期增强 13 + P2 19 + P3 8 + P4 6 = 77 项）
```

每层各有独立 `AbpModule`，通过 `[DependsOn]` 声明依赖；整体编译 `dotnet build tms/backend/TMS.slnx` 验证。

## 快速启动

前置条件：.NET 11 SDK、Node.js 22+、Python 3。

```bash
# 1. 后端（localhost:5000）
dotnet run --project tms/backend/TMS.HttpApi.Host/TMS.HttpApi.Host.csproj --no-launch-profile

# 2. Web 工作台（localhost:5173）
cd tms/web && npm install && npm run dev

# 3. H5 司机端（localhost:8080）
cd tms/h5 && npm install && npm run dev:h5

# 4. P0 验收（需后端已启动）
python3 tms/tests/acceptance.py
```

数据库为 `backend/tms.db`（SQLite），首次启动自动建库并初始化主数据与演示账号。

## 演示账号

账号：`admin` / `dispatcher` / `customer` / `carrier` / `driver` / `finance`，密码统一 `123456`。  
Web 工作台右上角可切换角色，验证 PRD 权限矩阵与数据范围隔离；H5 使用 `driver` 登录。

## 通用请求头

| 请求头               | 用途                              |
| ----------------- | ------------------------------- |
| `X-User-Id`       | 当前用户标识（演示环境以此模拟登录态，非生产鉴权）       |
| `Idempotency-Key` | 幂等键；建单、派车、接单、节点上报、对账确认/支付等写操作必填 |
| `X-Source`        | 来源标识（如 `acceptance`）            |

## API 接口清单

| 模块   | 主要接口                                                                                                                                                                                                                   |
| ---- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 认证   | `POST /api/auth/login`、`GET /api/auth/health`                                                                                                                                                                          |
| 订单   | `GET /api/orders`、`POST /api/orders`、`POST /api/orders/{id}/submit`、`/review`、`/cancel`、`/batch-review`、`GET /export`                                                                                                  |
| 调度   | `GET /api/dispatch/pool`、`GET /api/dispatch/recommend/{orderId}`、`POST /api/dispatch/{orderId}`、`/{id}/reassign`、`/{id}/accept`、`GET /tasks`                                                                           |
| 执行   | `POST /api/execution/{id}/pickup`、`/{id}/node`、`/{id}/sign`、`/{id}/pod`、`/{id}/exception`；`GET /exceptions`、`/dashboard`、`/track/{id}`；`POST /exceptions/{id}/assign`、`/close`、`POST /exceptions/escalate`、`/warnings` |
| 财务   | `POST /api/finance/calculate`、`/settle`、`/statements`；`GET /statements`、`/statements/{id}`；`POST /statements/{id}/submit`、`/confirm`、`/dispute`、`/resolve`、`/paid`                                                     |
| 主数据  | `GET /api/master/{kind}`（carriers/vehicles/drivers/organizations/users/rules…）、`/waybills`、`/logs`、`/dicts`；`POST /carriers`、`/vehicles`、`/drivers`、`/rules`、`/users`、`/dicts` 等                                       |
| 地图代理 | `GET /api/map/config`、`/geocode?address=…`、`/proxy?url=…`                                                                                                                                                              |
| 报表看板 | `GET /api/reports/overview`、`/carriers`、`/fees`、`/export?type=carrier`                                                                                                                                                |
| 轨迹预警 | `GET /api/track/{waybillId}/replay`、`/warnings`；`POST /warnings/scan`、`/warnings/{id}/ack`、`/warnings/{id}/resolve`                                                                                                  |
| 接口对接 | `GET /api/integrations`、`/logs`；`POST /api/integrations`、`/{id}/toggle`、`/{id}/sync`、`/logs/{id}/retry`                                                                                                              |
| 一期增强 | `POST /api/enhance/loadplan/validate`（DIS-04 配载）；`POST /api/enhance/track/{id}/point`、`GET /track/{id}/points`（TRK-01 定位）；`POST /api/enhance/geofence/{id}`、`/check`、`GET /events`（TRK-02 围栏）；`POST /api/enhance/estimate`、`/{id}/compare`（FIN-02 试算）；`POST /api/enhance/subscriptions`、`/send-due`（RPT-05 订阅） |
| P2 承运商绩效 | `GET /api/performance/ranking`、`/explain/{carrierId}`、`/rules`、`/export`；`POST /calculate`（CAR-05/RPT-04） |
| P2 客户门户 | `POST /api/portal/orders`；`GET /orders`、`/orders/{id}`、`/waybills/{id}/track`、`/points`、`/fees`（POR-01~04） |
| P2 智能调度 | `POST /api/scheduling/suggest`、`/adopt/{suggestionId}`；`GET /suggestions`（SCH-01~02） |
| P2 发票与总账 | `POST/GET /api/invoices`、`/{id}/issue`、`/{id}/void`、`/{id}/sync-ledger`、`GET /{id}/sync-logs`（FIN-03~04） |
| P3 鉴权 | `POST /api/auth/login`（签发 HS256 JWT，前端以 `Authorization: Bearer` 携带）；无效 token 回退 `X-User-Id` |
| P3 地图/运维 | `GET /api/map/route?from=&to=`（驾车路径，失败回退估算）；`GET /api/health/live`、`/health/ready`、`/ops/info`、`/ops/metrics` |
| P4 真实通道 | `POST /api/integrations/echo`（联调回显）；`GET /api/ops/mail-outbox`（.eml 发件箱）；`UseMock=false` 的 `/api/integrations/{id}/sync` 走真实 HTTP(S) 适配器 |

## 验收结果

`python3 tms/tests/acceptance.py` 覆盖：
- **P0** AC-01～AC-15 + EXE-05（异常关闭恢复在途）+ SYS-04（操作日志检索），17 项
- **P1** REP-01~04（报表/导出）、TRK-01~04+06（回放/预警/幂等/流转）、INT-01~05（注册表/Mock 同步/幂等/日志/重试），14 项
- **一期增强补齐** ENH-01~13（配载校验/定位上报幂等/围栏进出/试算对比/周期订阅），13 项
- **P2 二期** CAR-05-01~02 / RPT-04-01~04（评分与排名）、POR-01~04（门户下单/查单/轨迹/对账）、SCH-01~05（调度权重/候选/评分/采纳幂等/状态机）、FIN-03-01~02 + FIN-04-01~02（发票/总账），19 项
- **P3 生产化增强** P3-AUTH-01~03（JWT 签发 / Bearer 鉴权 / header 兼容回退）、P3-OPS-01~04（存活/就绪/部署信息/运营指标）、P3-MAP-01（路径规划开关与结果），8 项
- **P4 真实通道** P4-HTTP-01~03（真实端点配置 / HTTP 回显 / 非法端点失败原因）、P4-SEC-01（集成写操作角色拦截）、P4-MAIL-01~02（真实邮件投递 / 发件箱查询），6 项

共 **77 项全部通过**。P1 需求见 `docs/PRD-P1需求增补.md`；P2 需求编号与验收标准见 `docs/PRD-P2需求增补.md`；业务口径见 `docs/业务口径定稿.md`；P2 排期见 `docs/P2模块排期方案.md`。

## 天地图 Key 配置

- **仓库不含任何真实 Key**：`backend/TMS.HttpApi.Host/appsettings.json` 的 `TmsMap:Key` 为空占位；真实 Key 放在被 `.gitignore` 忽略的 `appsettings.local.json`（从 `appsettings.local.example.json` 复制后填写），也可用环境变量 `TmsMap__Key` 注入。加载优先级：环境变量 > `appsettings.local.json` > `appsettings.json`。**不要把真实 Key 写入任何会被提交的文件**。
- Key 仅在服务端使用，**不写入任何前端代码**。前端统一调用 `/api/map/config`、`/api/map/geocode`、`/api/map/proxy`、`/api/map/route` 走服务端代理；代理拒绝非天地图域名与非 HTTPS 地址。
- 当前开发环境已配置**服务端类型 Key**，`GET /api/map/config` 返回 `configured: true`；`/api/map/geocode` 经服务端代理实测返回天地图 `status: 0`（成功），无需浏览器 Referer。克隆本仓库后需自行配置 Key 才能调用真实地图能力。
- 历史问题记录：早期浏览器端类型 Key 会在服务端代理返回 `403 / 301012`（`Key权限类型为:浏览器端`）；已通过更换为服务端类型 Key 解决。若后续 Key 失效或到期，按同样方式在天地图控制台申请服务端（IP 白名单）类型 Key，配置服务器出口 IP，只更新本地 `appsettings.local.json` 或环境变量后重启后端。
- 无论 Key 是否就绪，前端都只走服务端代理，不会绕过合规约束把 Key 下放到浏览器。

## 业务口径（2026-12-11 已评审定稿）

PRD 全部【待填】项已评审定稿并回填，生成 `output/.../stage3/TMS运输管理系统PRD-评审定稿.docx`（全文待填清零）。定稿口径见 `tms/docs/业务口径定稿.md`，要点：

- 计费：**含税 9%、不拆税额**，金额 2 位四舍五入；异常时限分级（P1 30 分钟/4 小时、P2 2 小时/12 小时、P3 4 小时/24 小时），超时升级上限 3 次
- 指标目标：准时率 ≥92%、异常闭环率 ≥98%、派车及时率 ≥90%、自动计费覆盖 ≥90%、轨迹覆盖 ≥95%
- 编码 `ORD/WB-YYYYMMDD-XXXXXX`；坐标统一 WGS84；H5 占位域名 `tms-h5.example.com` + HTTPS/CORS，拿到正式域名后替换
- 技术栈 ABP 11.0.1/.NET 11 + Vue 3/Element Plus + uni-app H5（与现有实现一致）
- 接口协议：ERP HTTPS/JSON·OAuth2、WMS API Key 事件推送、GPS MQTT/HTTPS 30 秒点、财务 SFTP CSV/REST T+1

> 唯一仍待外部提供的是 H5 **正式域名**（当前占位）；其余口径已确定。回填可复现：`python tms/docs/backfill_prd.py <源PRD> <输出PRD>`。

## P1 功能说明

- **报表看板（REP）**：Web「分析与集成 → 报表看板」页，运营总览 KPI、承运商履约 KPI（按指标排序）、费用多维聚合（承运商/月份/车型）、CSV 导出；支持日期区间筛选。
- **轨迹预警（TRK）**：Web「轨迹预警」页，节点轨迹回放（含坐标），扫描生成长时间停留/超速/偏航预警（fingerprint 幂等去重），预警确认→解决流转；阈值在 `appsettings.json` 的 `TmsTrack` 节点配置（停留 30 分钟 / 超速 120 km/h / 偏航 5 km，口径 WGS84）。
- **扩展接口对接（INT）**：Web「接口对接」页，ERP/WMS/GPS/财务四类接口注册表、Mock 同步、指数退避重试（1/5/15/60/300 分钟）、同步日志与幂等；`UseMock=false` 时预留真实端点调用位，生产按待填协议接入。
- **一期增强补齐（P1 剩余项）**：Web「分析与集成 → 一期增强」页，5 个 Tab——DIS-04 多点配载校验、TRK-01 定位点上报、TRK-02 电子围栏、FIN-02 费用试算对比、RPT-05 周期邮件订阅。
- **P2 二期四模块**：Web「分析与集成」新增四个页面——承运商绩效（评分排名、口径解释、CSV 导出）、客户门户（自助下单、查单、轨迹与对账）、智能调度（三目标加权建议、人工采纳派车）、发票与总账（开票、状态流转、总账 Mock 推送与日志）；H5 新增客户门户页（查单、轨迹、对账）。
- **P3 生产化增强**：登录接口签发 HS256 JWT，Web/H5 登录后以 `Authorization: Bearer` 携带；服务层优先解析 JWT，失败回退 `X-User-Id`，`TmsAuth:RequireJwt=true` 可切换为强制鉴权。智能调度接入天地图驾车路径规划，按起终点只算一次，`TmsMap:UseRealRoute=true` 启用真实里程/时长，网络失败回退稳定哈希估算并在建议中标注来源。新增 `/api/health/live`、`/api/health/ready`、`/api/ops/info`、`/api/ops/metrics` 供部署探活与巡检。
- **P4 真实通道**：接口注册表 `UseMock=false` 时走真实 HTTP(S) 适配，`ConfigJson` 支持 `method`/`headers`/`authHeader`/`authValue`/`timeoutMs`，同步结果返回响应体与错误码；`/api/integrations/echo` 用于联调回显。周期订阅默认以 `TmsMail:Mode=File` 生成 RFC822 `.eml` 到发件箱（可配置为 `Smtp` 直发或 `Mock`），`/api/ops/mail-outbox` 可巡检。接口写操作按 Admin/Dispatcher/Finance 角色拦截，越权返回 `AUTH_403`。

## 已知限制

- 当前仍是演示实现：SQLite 本地库，默认允许 `X-User-Id` 回退以兼容既有验收；生产请将 `TmsAuth:RequireJwt` 置为 `true` 并接入 ABP Identity 与企业级数据库。
- H5 受浏览器能力限制，持续后台定位、高精度定位、离线补传需按待填的降级方案实现。
- 轨迹预警的偏航判定以「相邻节点位移超容忍半径」近似，非严格的路线多边形匹配，口径待业务评审后细化。
- 扩展接口默认种子仍是 Mock；`UseMock=false` 已支持真实 HTTP(S) 调用与通用 Header/Bearer 配置，但 ERP/WMS/GPS/财务各自的报文映射、证书与 OAuth2 取 token 仍需按厂商协议补齐。
- P2 四模块已完成演示实现（M1~M4），但绝对日期/人力配置仍待业务确认；`docs/PRD-P2需求增补.md` 为 V2.0 草案，已并入在线 PRD「附录 C」并标注待评审，评审通过后正式生效：[在线 PRD](https://docs.qq.com/doc/DQkF3U3hOYW1yTm9z?_fid=BAwSxNamrNos)。
- 智能调度已具备天地图真实路径规划能力，但 `TmsMap:UseRealRoute` 默认 `false`（保持验收确定性），回退为按起终点名称哈希生成的稳定估算值（30~200km）；生产开启后需保证服务端 Key 有效与出口 IP 白名单。
- 总账对接与在线客户门户下单为演示级 Mock，生产需接入真实总账协议与货主注册/鉴权。
- 周期邮件订阅默认 `TmsMail:Mode=File`，生成标准 `.eml` 到发件箱目录（生产可由 MTA/SMTP 中继投递）；`Mode=Smtp` 需配置 `SmtpHost`/端口/账号并按实际邮件服务商调优。

