# 《TMS 运输管理系统 PRD》P2 需求增补（V2.0 草案）

> 状态：**草案已并入在线 PRD V2.0 附录 C，待产品评审生效**｜日期：2026-12-11
> 在线 PRD：https://docs.qq.com/doc/DQkF3U3hOYW1yTm9z?_fid=BAwSxNamrNos （封面已标注 V2.0 草案、修订记录已追加 V2.0 行）
> 依据：《TMS 运输管理系统 PRD · 评审定稿》V1.5 §四功能需求、§八里程碑；《P2模块排期方案》V1.0；《业务口径定稿》§1 指标 / §6 接口协议 / §8 责任人
> 约束：遵循「超范围先改 PRD 并评审」。PRD V1.5 中 P2 仅有 CAR-05、RPT-04 两个编号与"二期储备方向"描述，本稿为 M2/M3/M4 补写需求编号、字段、接口与验收标准，作为二期开发依据；评审通过后并入 PRD 正文并升级至 V2.0。
> 口径依赖：准时率 ≥92%、异常闭环率 ≥98%、回单及时率 ≥95%（沿用《业务口径定稿》§1 指标目标）；金额含税 9%、2 位小数；坐标 WGS84；数据范围按角色过滤（customer/carrier/driver 仅本范围）。

---

## 一、M1 承运商绩效（PRD P2 已定义编号）

### CAR-05 承运商绩效评分模型
- 需求：按**准时率、异常率、回单及时率**三个指标生成承运商综合评分，评分规则可解释、结果可导出。
- 评分区间与权重（本期固定口径，可在配置中调整）：
  - 准时率得分 = 准时送达运单数 / 已签收运单数 × 100，权重 **40%**
  - 异常率得分 = (1 − 异常运单数 / 运单总数) × 100，权重 **30%**
  - 回单及时率得分 = 回单时间 ≤ 签收时间 + 24h 的运单数 / 已签收运单数 × 100，权重 **30%**
  - 综合评分 = 三项得分 × 权重之和，四舍五入 1 位小数；等级 A≥90、B≥80、C≥70、D<70。
- 口径一致性：准时率与异常率计算必须复用 REP-02 `CarrierKpiAsync` 的结果，不得另起口径；回单及时率仅使用 `PodTime`/`SignedTime` 字段。
- 输出字段：`carrierId`、`carrierName`、`waybillCount`、`onTimeRate`、`exceptionRate`、`podTimelyRate`、`score`、`grade`、`explanation`（逐项得分×权重的可解释文本）、`ruleVersion`。
- 数据范围：dispatcher/admin/finance 可查看全部；carrier 仅本承运商；customer/driver 返回空集。

### RPT-04 承运商绩效排名看板
- 需求：按综合评分降序展示承运商排名，支持时间区间筛选、评分详情查看（下钻到三项指标）、CSV 导出。
- 排序字段：`score` / `onTimeRate` / `exceptionRate` / `podTimelyRate`；升降序可切换；同分时按运单量降序。
- 交互：点击承运商查看评分公式与逐项得分（可解释性要求）。

### M1 接口清单
| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/api/performance/ranking` | RPT-04 绩效排名（from/to/sortBy/desc） |
| GET | `/api/performance/explain/{carrierId}` | CAR-05 评分口径解释与逐项得分 |
| POST | `/api/performance/calculate` | CAR-05 按区间重算并保存评分快照 |
| GET | `/api/performance/export` | RPT-04 CSV 导出（UTF-8 BOM） |
| GET | `/api/performance/rules` | 权重/等级阈值/版本说明 |

### M1 验收标准
| 编号 | 验收场景 | 通过标准 |
|---|---|---|
| AC-CAR-05-01 | 评分计算 | 三项得分与权重乘积之和等于综合评分，保留 1 位小数 |
| AC-CAR-05-02 | 口径一致 | 准时率/异常率与 REP-02 同区间结果一致 |
| AC-CAR-05-03 | 等级划分 | A/B/C/D 边界值按 ≥90/≥80/≥70 正确归类 |
| AC-CAR-05-04 | 可解释性 | explanation 含三项得分与权重，逐项可见 |
| AC-RPT-04-01 | 排名排序 | 按评分降序，同分按运单量降序；区间筛选生效 |
| AC-RPT-04-02 | 角色范围 | carrier 仅本承运商，customer/driver 为空集 |
| AC-RPT-04-03 | CSV 导出 | UTF-8 BOM，中文不乱码，行数与排名一致 |

---

## 二、M2 客户门户（PRD 二期储备方向 → 本稿编号 POR）

### POR-01 货主自助下单
- 需求：货主角色（customer）在门户提交运输订单，字段与 `CreateOrderInput` 一致；幂等键必填；提交后状态 `PendingReview`。
- 数据范围：仅可查改本人创建（`Creator == 当前用户`）或与 `CustomerId` 关联的订单。

### POR-02 在线查单
- 需求：按订单号/状态/时间区间查询本人订单，列表含订单号、货物、线路、状态、创建时间；详情含关联运单。
- 跨范围查询返回空集，不报错（沿用 PRD 数据范围通用规则）。

### POR-03 轨迹查询
- 需求：货主按本人运单查看节点轨迹（复用 TRK-01 回放接口）与 TRK-01 定位点（复用 `/api/enhance/track/{id}/points`），地图展示走服务端天地图代理。
- 非本人运单返回 `AUTH_403`。

### POR-04 对账查询
- 需求：货主按本人订单关联运单查看费用明细（ FIN 已计算项）与对账单摘要；金额含税 9%、2 位小数。
- 输出：`waybillNo`、`feeTotal`、`statementNo`、`statementStatus`、`period`；无对账单时 `statementNo` 为空。

### M2 接口清单
| 方法 | 路径 | 说明 |
|---|---|---|
| POST | `/api/portal/orders` | POR-01 自助下单（幂等） |
| GET | `/api/portal/orders` | POR-02 订单查询 |
| GET | `/api/portal/orders/{id}` | POR-02 订单详情（含运单） |
| GET | `/api/portal/waybills/{id}/track` | POR-03 节点轨迹 |
| GET | `/api/portal/waybills/{id}/points` | POR-03 定位点 |
| GET | `/api/portal/waybills/{id}/fees` | POR-04 费用与对账摘要 |

### M2 验收标准
| 编号 | 验收场景 | 通过标准 |
|---|---|---|
| AC-POR-01 | 自助下单 | customer 提交成功、状态 PendingReview、幂等重复提交不产生第二单 |
| AC-POR-02 | 数据隔离 | customer 仅见本人订单；查询他人订单返回空集 |
| AC-POR-03 | 轨迹查询 | 节点按时间升序；非本人运单返回 AUTH_403 |
| AC-POR-04 | 对账查询 | 金额与 FIN 计费一致（含税 9%、2 位小数），无账单时字段为空 |

---

## 三、M3 智能调度（PRD 二期储备方向 → 本稿编号 SCH）

### SCH-01 多目标派车优化建议
- 需求：基于订单需求与候选车辆/承运商历史表现，按 **成本、时效、可靠性** 三目标加权给出派车建议与排序，不自动派车（人工确认后走既有 DIS-01 派车接口）。
- 候选项过滤：车辆类型匹配、载重/容积满足、证照有效（沿用 DIS-02 规则）、承运商状态 Active。
- 评分口径（本期固定，权重可配置）：
  - 成本分 = (候选基准报价最小值 / 本候选报价) × 100
  - 时效分 = (候选最大预计时长 − 本候选预计时长) / 区间跨度 × 100，全部相同时为 100
  - 可靠性分 = 承运商历史准时率 × 100
  - 综合分 = 成本分 × wCost + 时效分 × wTime + 可靠性分 × wReliability；默认 0.4/0.3/0.3，权重和必须为 1。
- 预计时长以 `距离 / 平均时速 60km/h + 等待 1h` 估算（演示口径）；距离无真实路径服务时按订单起终点地名哈希生成稳定值，保证可复现。
- 输出：`orderId`、`candidates[]`（carrier/vehicle/分数/各分项/理由）、`recommended`、`weights`、`explanation`。

### SCH-02 建议采纳
- 需求：调度员确认建议后，以建议的承运商/车辆调用既有 `DispatchService.DispatchAsync` 生成运单；幂等键必填；采纳后记录操作日志与通知。
- 若候选车辆已被占用或状态变化导致派车失败，返回原业务错误码（`CAR_003` 等），不得绕过资质/状态机校验。

### M3 接口清单
| 方法 | 路径 | 说明 |
|---|---|---|
| POST | `/api/scheduling/suggest` | SCH-01 生成多目标建议（`{orderId, wCost, wTime, wReliability}`） |
| POST | `/api/scheduling/adopt/{suggestionId}` | SCH-02 采纳建议并派车（幂等） |
| GET | `/api/scheduling/suggestions` | 建议历史列表 |

### M3 验收标准
| 编号 | 验收场景 | 通过标准 |
|---|---|---|
| AC-SCH-01 | 候选过滤 | 车型/载重/容积/证照/承运商状态全部满足；不合规车辆不出现 |
| AC-SCH-02 | 权重校验 | 权重和不为 1 返回 `SCH_PARAM_001` |
| AC-SCH-03 | 评分可解释 | 综合分=分项×权重之和，逐项可见，建议为最高分候选 |
| AC-SCH-04 | 幂等采纳 | 同一幂等键重复采纳只生成一张运单 |
| AC-SCH-05 | 状态机约束 | 订单非 Approved 时建议或采纳被拒绝，返回原状态机错误码 |

---

## 四、M4 发票与总账集成（PRD 二期储备方向 → 本稿编号 FIN）

### FIN-03 发票管理
- 需求：基于已确认/已付款对账单生成发票，字段：发票号（`INV-yyyyMMdd-XXXXXX`）、对账单、承运商、金额（含税 9%）、状态（Draft/Issued/Void）、开具时间。
- 同一对账单只能生成一张有效发票（幂等：按 statementId 唯一）；作废后允许重开。
- 状态：`Draft` → `Issued` → `Void`；写操作记录操作日志。

### FIN-04 总账对接
- 需求：已开具发票推送总账系统（Mock 适配器，复用 INT-01 财务接口配置），记录同步日志：发票号、目标系统、状态、响应、时间、幂等键；失败可重试。
- 未配置真实端点时走 Mock，返回成功回执；真实端点调用沿用 INT-05 的 `UseMock=false` 占位机制。

### M4 接口清单
| 方法 | 路径 | 说明 |
|---|---|---|
| POST | `/api/invoices` | FIN-03 由对账单生成发票（幂等） |
| GET | `/api/invoices` | 发票列表（可按状态筛选） |
| POST | `/api/invoices/{id}/issue` | FIN-03 开具发票 |
| POST | `/api/invoices/{id}/void` | FIN-03 作废发票 |
| POST | `/api/invoices/{id}/sync-ledger` | FIN-04 推送总账（幂等，可重试） |
| GET | `/api/invoices/{id}/sync-logs` | FIN-04 同步日志 |

### M4 验收标准
| 编号 | 验收场景 | 通过标准 |
|---|---|---|
| AC-FIN-03-01 | 发票生成 | 金额=对账单总额（含税 9%、2 位小数），同一账单仅一张有效发票 |
| AC-FIN-03-02 | 状态流转 | Draft→Issued→Void，非法流转被拒绝并留日志 |
| AC-FIN-03-03 | 权限 | 仅 finance/admin 可开具/作废，其他角色 AUTH_403 |
| AC-FIN-04-01 | 总账推送 | Mock 回执成功，写同步日志，含幂等键与耗时 |
| AC-FIN-04-02 | 幂等重试 | 同键重复推送不产生第二条成功日志；失败后可重试 |

---

## 五、新增实体与配置
- 实体：`CarrierPerformance`（绩效快照，唯一键 CarrierId+统计区间）、`DispatchSuggestion`（调度建议）、`Invoice`（发票）、`LedgerSyncLog`（总账同步日志）。
- 枚举：`PerformanceGrade`（A/B/C/D）、`InvoiceStatus`（Draft/Issued/Void）、`LedgerSyncStatus`（Pending/Success/Failed）。
- 配置（appsettings.json `TmsPerformance`）：
```json
"TmsPerformance": {
  "WeightOnTime": 0.4,
  "WeightException": 0.3,
  "WeightPod": 0.3,
  "GradeA": 90,
  "GradeB": 80,
  "GradeC": 70,
  "PodTimelyHours": 24
}
```

## 六、对 PRD 正文的改动点（评审时执行）
1. §四功能需求新增 P2 需求包：CAR-05/RPT-04（已有编号，细化为上文验收标准）、POR-01~04、SCH-01~02、FIN-03~04。
2. §五接口清单新增 M1~M4 全部接口。
3. §六数据章节新增 4 个实体与 3 个枚举。
4. §七验收用例清单新增 AC-CAR-05-01~04、AC-RPT-04-01~03、AC-POR-01~04、AC-SCH-01~05、AC-FIN-03-01~03、AC-FIN-04-01~02。
5. §八里程碑：二期 PRD 补写列为 W1 前置，S1 M1（W2–W3）、S2 M2（W3–W5）、S3 M4（W4–W6）、S4 M3（W5–W7）。
6. §九修订记录新增 V2.0 条目（2026-12-11）。
