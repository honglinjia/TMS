"""PRD 表 4-12 P0 验收用例 AC-01~AC-15 端到端脚本。
运行前确保后端已在 http://localhost:5000 启动。
"""
import json
import time
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime, timedelta

BASE = 'http://localhost:5000/api'
SUFFIX = str(int(time.time()))
PASS, FAIL = [], []


def call(method, path, body=None, user='dispatcher', key=None, token=None):
    # GET 的附加参数按查询串编码（后端多为 [FromQuery]）；POST/PUT 仍是 JSON body
    if method == 'GET' and body is not None:
        query = urllib.parse.urlencode(body)
        path = path + ('&' if '?' in path else '?') + query
        body = None
    data = json.dumps(body).encode('utf-8') if body is not None else None
    headers = {'Content-Type': 'application/json', 'X-User-Id': user, 'X-Source': 'acceptance'}
    if key:
        headers['Idempotency-Key'] = key
    if token:
        headers['Authorization'] = 'Bearer ' + token
    req = urllib.request.Request(BASE + path, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=25) as r:
            raw = r.read().decode('utf-8')
            return r.status, json.loads(raw) if raw else None
    except urllib.error.HTTPError as e:
        raw = e.read().decode('utf-8')
        try:
            return e.code, json.loads(raw)
        except Exception:
            return e.code, raw


def check(code, name, ok, detail=''):
    (PASS if ok else FAIL).append(code)
    print(('PASS' if ok else 'FAIL'), code, name, detail)
    return ok


def err(payload):
    if isinstance(payload, dict):
        return payload.get('error', {}).get('code') or payload.get('code') or ''
    return ''


def dt(days=1, hour=9):
    return (datetime.now() + timedelta(days=days)).replace(hour=hour, minute=0, second=0, microsecond=0).isoformat()


print('=' * 70)
print('TMS P0 验收测试 | PRD 表 4-12 AC-01~AC-15')
print('=' * 70)

# ---- AC-01 创建订单 ----
order_payload = {
    'customerName': f'验收客户-{SUFFIX}', 'goodsName': '验收电子产品',
    'weight': 3.2, 'volume': 12.5, 'vehicleType': '厢式货车',
    'pickupAddress': '广州市天河区', 'pickupWindowStart': dt(1, 9), 'pickupWindowEnd': dt(1, 12),
    'deliveryAddress': '深圳市南山区', 'deliveryWindowStart': dt(1, 16), 'deliveryWindowEnd': dt(1, 20),
    'referenceRate': 1200, 'idempotencyKey': f'ac01-{SUFFIX}'
}
status, order = call('POST', '/orders', order_payload, 'customer')
check('AC-01', '手工创建订单生成草稿', status == 200 and order.get('status') == 'Draft', str(order.get('orderNo', '')))
order_id = order.get('id')

# ---- AC-02 重复单拦截 ----
status, dup = call('POST', '/orders', {**order_payload, 'idempotencyKey': None}, 'customer')
check('AC-02', '重复订单被拦截', status >= 400 and err(dup) == 'ORD_DUP_001', err(dup))

# ---- AC-03 审核通过进入运单池 ----
call('POST', f'/orders/{order_id}/submit', {}, 'customer', f'ac03-submit-{SUFFIX}')
status, reviewed = call('POST', f'/orders/{order_id}/review', {'approved': True}, 'customer', f'ac03-{SUFFIX}')
_, pool = call('GET', '/dispatch/pool', user='dispatcher')
in_pool = any(i.get('orderNo') == order.get('orderNo') for i in pool.get('items', []))
check('AC-03', '审核通过进入运单池', status == 200 and reviewed.get('status') == 'Approved' and in_pool)

# ---- AC-05 派车生成运单 ----
_, carriers = call('GET', '/master/carriers', user='admin')
_, vehicles = call('GET', '/master/vehicles', user='admin')
now_iso = datetime.now().isoformat()
carrier = next(c for c in carriers if c.get('status') == 'Active' and (c.get('licenseExpiry') or '9999') > now_iso)
vehicle = next(v for v in vehicles if v.get('carrierId') == carrier.get('id') and v.get('maxWeight') >= 3.2
               and (v.get('inspectionExpiry') or '9999') > now_iso and (v.get('insuranceExpiry') or '9999') > now_iso)
dispatch_payload = {'carrierId': carrier['id'], 'vehicleId': vehicle['id'], 'plannedArrivalTime': dt(1, 20), 'idempotencyKey': f'ac05-{SUFFIX}'}
status, wb = call('POST', f'/dispatch/{order_id}', dispatch_payload, 'dispatcher')
check('AC-05', '派车生成已派车运单', status == 200 and wb.get('status') == 'Dispatched', str(wb.get('waybillNo', '')))
wb_id = wb.get('id')

# ---- AC-15 派车幂等 ----
status, wb2 = call('POST', f'/dispatch/{order_id}', dispatch_payload, 'dispatcher')
check('AC-15', '重复派车只生成一条运单', status == 200 and wb2.get('id') == wb_id)

# ---- AC-04 已派车不可取消 ----
status, cancelled = call('POST', f'/orders/{order_id}/cancel', {'reason': '验收尝试取消'}, 'customer')
check('AC-04', '已派车订单取消被拒绝', status >= 400 and err(cancelled) == 'ORD_CANCEL_001', err(cancelled))

# ---- AC-14 越权访问 ----
status, outsider = call('POST', '/master/users', {
    'userName': f'outsider-{SUFFIX}', 'displayName': '外部用户', 'password': '123456',
    'role': 'Customer', 'organizationId': None
}, 'admin')
if status == 200:
    status, track = call('GET', f'/execution/track/{wb_id}', user=outsider['userName'])
    check('AC-14', '非授权用户访问运单被拒绝', status >= 400 or track == [], f'status={status}')
else:
    check('AC-14', '非授权用户访问运单被拒绝', False, '创建外部用户失败')

# ---- AC-06 司机接单 ----
_, drivers = call('GET', '/master/drivers', user='admin')
driver = next((d for d in drivers if d.get('carrierId') == carrier['id']), None)
status, accepted = call('POST', f'/dispatch/{wb_id}/accept', {'accept': True}, 'driver')
check('AC-06', '承运商/司机接单状态回写', status == 200 and accepted.get('acceptedTime') is not None)

# ---- AC-07 提货签到 ----
status, picked = call('POST', f'/execution/{wb_id}/pickup', {
    'nodeType': 'Pickup', 'occurTime': datetime.now().isoformat(),
    'locationText': '广州市天河区仓库', 'longitude': 113.36, 'latitude': 23.13
}, 'driver', f'ac07-{SUFFIX}')
_, nodes = call('GET', f'/execution/track/{wb_id}', user='dispatcher')
check('AC-07', '提货签到生成节点', status == 200 and picked.get('status') == 'PickedUp' and len(nodes) >= 1)

# ---- AC-08 节点上报并入看板 ----
status, transit = call('POST', f'/execution/{wb_id}/node', {
    'nodeType': 'Departure', 'occurTime': datetime.now().isoformat(), 'locationText': '出发'
}, 'driver', f'ac08-dep-{SUFFIX}')
call('POST', f'/execution/{wb_id}/node', {
    'nodeType': 'Arrival', 'occurTime': datetime.now().isoformat(), 'locationText': '到达深圳'
}, 'driver', f'ac08-arr-{SUFFIX}')
_, dash = call('GET', '/execution/dashboard', user='dispatcher')
check('AC-08', '在途节点上报且看板更新', status == 200 and transit.get('status') == 'InTransit' and dash.get('inTransit', 0) >= 1)

# ---- AC-09 异常上报自动生成工单 ----
status, ticket = call('POST', f'/execution/{wb_id}/exception', {
    'exceptionType': 'CargoDamage', 'description': '验收：发现货损', 'delayHours': 5, 'locationText': '深圳'
}, 'driver', f'ac09-{SUFFIX}')
check('AC-09', '异常上报自动生成工单并指派', status == 200 and ticket.get('status') == 'Pending' and bool(ticket.get('assignee')))
ticket_id = ticket.get('id')

# ---- AC-10 超时升级接口可用 ----
status, escalated = call('POST', '/execution/exceptions/escalate', {}, 'dispatcher')
check('AC-10', '超时升级任务可执行', status == 200 and isinstance(escalated, int))

# 关闭异常并恢复在途
call('POST', f'/execution/exceptions/{ticket_id}/assign', {'assignee': '调度主管', 'responseHours': 1, 'closeHours': 12}, 'dispatcher')
status, closed = call('POST', f'/execution/exceptions/{ticket_id}/close', {'measures': '更换包装并理赔', 'result': '已处理'}, 'dispatcher')
_, resumed = call('GET', '/master/waybills', user='dispatcher')
wbr = next(w for w in resumed if w.get('id') == wb_id)
check('EXE-05', '异常关闭后运单恢复在途', status == 200 and closed.get('status') == 'Closed' and wbr.get('status') == 'InTransit')

# ---- AC-11 签收与回单 ----
status, signed = call('POST', f'/execution/{wb_id}/sign', {'signer': '验收收货人', 'signTime': datetime.now().isoformat()}, 'customer')
status2, pod = call('POST', f'/execution/{wb_id}/pod', {
    'fileName': 'pod-acceptance.jpg', 'contentType': 'image/jpeg', 'size': 1024, 'storagePath': 'oss://tms/pod.jpg'
}, 'driver', f'ac11-{SUFFIX}')
check('AC-11', '签收并上传回单进入已回单', status == 200 and status2 == 200 and pod.get('status') == 'PodReceived')

# ---- AC-12 对账单逐笔核对 ----
status, stmt = call('POST', '/finance/statements', {
    'carrierId': carrier['id'],
    'periodStart': (datetime.now() - timedelta(days=1)).isoformat(),
    'periodEnd': (datetime.now() + timedelta(days=1)).isoformat(),
    'idempotencyKey': f'ac12-{SUFFIX}'
}, 'finance')
stmt_id = stmt.get('id')
status2, detail = call('GET', f'/finance/statements/{stmt_id}', user='finance')
check('AC-12', '对账单金额与明细逐笔一致', status == 200 and status2 == 200 and detail.get('consistent') is True)

# ---- AC-13 差异标注与处理 ----
status0, submitted = call('POST', f'/finance/statements/{stmt_id}/submit', {}, 'finance')
status, disputed = call('POST', f'/finance/statements/{stmt_id}/dispute', {'note': '验收：里程差异'}, 'carrier')
status2, resolved = call('POST', f'/finance/statements/{stmt_id}/resolve', {'note': '验收：财务已核减'}, 'finance')
status3, confirmed = call('POST', f'/finance/statements/{stmt_id}/confirm', {}, 'finance', f'ac13-{SUFFIX}')
status4, paid = call('POST', f'/finance/statements/{stmt_id}/paid', {}, 'finance', f'ac13-paid-{SUFFIX}')
check('AC-13', '差异留痕且状态流转完整',
      status0 == 200 and status == 200 and status2 == 200 and status3 == 200 and status4 == 200 and paid.get('status') == 'Paid')

# ---- SYS-04 操作日志可检索 ----
status, logs = call('GET', '/master/logs', {'objectType': 'Waybill', 'page': 1, 'size': 50}, 'admin')
check('SYS-04', '操作日志可按对象检索', status == 200 and logs.get('total', 0) >= 1)

# ==================== P1 增补验收（PRD V1.5）====================

# ---- REP-01 运营总览 ----
status, ov = call('GET', '/reports/overview', user='dispatcher')
check('REP-01', '运营总览指标可查询', status == 200 and 'orderCount' in ov and 'trend' in ov)

# ---- REP-02 承运商履约 KPI ----
status, kpis = call('GET', '/reports/carriers', {'sortBy': 'onTimeRate', 'desc': 'true'}, 'dispatcher')
check('REP-02', '承运商 KPI 可按指标排序', status == 200 and isinstance(kpis, list) and bool(kpis))

# ---- REP-03 费用分析 ----
status, fee_analysis = call('GET', '/reports/fees', {'dimension': 'carrier'}, 'dispatcher')
check('REP-03', '费用按维度聚合分析', status == 200 and isinstance(fee_analysis, list))

# ---- REP-04 报表导出 ----
status, exported = call('GET', '/reports/export', {'type': 'carrier'}, 'dispatcher')
check('REP-04', '报表可导出 CSV', status == 200 and bool(exported.get('content')) and exported.get('contentType') == 'text/csv')

# ---- TRK 准备：另造一条在途运单并上报两个远距离坐标节点 ----
status, o2 = call('POST', '/orders', {
    'customerName': f'轨迹验收-{SUFFIX}', 'goodsName': '轨迹测试件', 'weight': 1, 'volume': 1, 'vehicleType': '厢式货车',
    'pickupAddress': '广州', 'pickupWindowStart': dt(1, 9), 'pickupWindowEnd': dt(1, 12),
    'deliveryAddress': '北京', 'deliveryWindowStart': dt(1, 16), 'deliveryWindowEnd': dt(1, 20),
    'referenceRate': 1000, 'idempotencyKey': f'trk-order-{SUFFIX}'
}, 'customer')
call('POST', f"/orders/{o2.get('id')}/submit", {}, 'customer', f'trk-submit-{SUFFIX}')
call('POST', f"/orders/{o2.get('id')}/review", {'approved': True}, 'customer', f'trk-review-{SUFFIX}')
vehicle2 = next(v for v in vehicles if v.get('plateNo') == '粤B67890')
status, w2 = call('POST', f"/dispatch/{o2.get('id')}", {
    'carrierId': vehicle2.get('carrierId') or carrier['id'], 'vehicleId': vehicle2['id'],
    'plannedArrivalTime': dt(1, 20), 'idempotencyKey': f'trk-dispatch-{SUFFIX}'
}, 'dispatcher')
w2_id = w2.get('id')
# 先提货 → 在途，再上报两个节点（广州→北京，间隔 2 小时、直线约 1900km，触发停留+超速+偏航）
call('POST', f'/execution/{w2_id}/pickup', {
    'occurTime': dt(-1, 8), 'locationText': '广州仓库', 'longitude': 113.26, 'latitude': 23.13, 'remark': '轨迹验收'
}, 'driver', f'trk-pickup-{SUFFIX}')
call('POST', f'/execution/{w2_id}/node', {
    'nodeType': 'Departure', 'occurTime': dt(-1, 9), 'locationText': '广州出发',
    'longitude': 113.26, 'latitude': 23.13, 'remark': '轨迹验收'
}, 'driver', f'trk-dep-{SUFFIX}')
call('POST', f'/execution/{w2_id}/node', {
    'nodeType': 'Transit', 'occurTime': dt(-1, 11), 'locationText': '北京服务区',
    'longitude': 116.40, 'latitude': 39.90, 'remark': '轨迹验收'
}, 'driver', f'trk-transit-{SUFFIX}')

# ---- TRK-01 轨迹回放 ----
status, replay = call('GET', f'/track/{w2_id}/replay', user='dispatcher')
check('TRK-01', '轨迹回放返回按时间排序节点', status == 200 and replay.get('pointCount', 0) >= 2 and replay.get('hasCoordinate') is True)

# ---- TRK-02/03 预警扫描生成停留/超速/偏航 ----
status, scan1 = call('POST', '/track/warnings/scan', {}, 'dispatcher')
check('TRK-02', '扫描生成轨迹预警', status == 200 and scan1.get('created', 0) >= 1)
status, warns = call('GET', '/track/warnings', {'waybillId': w2_id}, 'dispatcher')
types = {w.get('warningType') for w in warns}
check('TRK-03', '停留/超速/偏航预警均生成', 'Stay' in types and 'OverSpeed' in types and 'Deviation' in types)

# ---- TRK-06 扫描幂等（重复扫描不重复生成） ----
status, scan2 = call('POST', '/track/warnings/scan', {}, 'dispatcher')
check('TRK-06', '重复扫描去重不重复生成', status == 200 and scan2.get('created', 0) == 0 and scan2.get('skipped', 0) >= 1)

# ---- TRK-04 预警确认与解决 ----
wid_warn = next(w for w in warns if w.get('warningType') == 'OverSpeed').get('id')
status, acked = call('POST', f'/track/warnings/{wid_warn}/ack', {}, 'dispatcher')
status2, resolved = call('POST', f'/track/warnings/{wid_warn}/resolve?note=' + urllib.parse.quote('验收处理'), {}, 'dispatcher')
check('TRK-04', '预警确认并解决状态流转', status == 200 and status2 == 200 and acked.get('status') == 'Acknowledged' and resolved.get('status') == 'Resolved')

# ---- INT-01 接口列表 ----
status, eps = call('GET', '/integrations', user='admin')
check('INT-01', '外部接口注册表可查询', status == 200 and isinstance(eps, list) and len(eps) >= 4)

# ---- INT-02 Mock 同步成功（先把 ERP 接口恢复为正常 Mock，避免历史状态污染） ----
_, ok_ep = call('POST', '/integrations', {
    'name': 'ERP 订单/对账同步', 'system': 'ERP', 'direction': 'Outbound', 'endpoint': 'https://erp.example.com/api/tms',
    'protocol': 'HTTPS/JSON · OAuth2', 'frequency': '变更触发 + 每日 02:00 全量对账', 'owner': 'ERP 提供方',
    'useMock': True, 'mockFail': False
}, 'admin')
status, synced = call('POST', f"/integrations/{ok_ep['id']}/sync?idempotencyKey=int-{SUFFIX}", '{"order":"INT-TEST"}', 'admin')
check('INT-02', 'Mock 模式同步成功', status == 200 and synced.get('success') is True and bool(synced.get('logId')))

# ---- INT-05 同步幂等 ----
status, synced2 = call('POST', f"/integrations/{ok_ep['id']}/sync?idempotencyKey=int-{SUFFIX}", '{"order":"INT-TEST"}', 'admin')
check('INT-05', '相同幂等键同步返回首次结果', status == 200 and synced2.get('logId') == synced.get('logId'))

# ---- INT-03 失败重试链路 ----
status, logs = call('GET', '/integrations/logs', user='admin')
check('INT-03', '同步日志完整记录', status == 200 and isinstance(logs, list) and any(l.get('status') == 'Success' for l in logs))
# 把 ERP 接口设为 MockFail，造一条失败日志再重试
_, fail_ep = call('POST', '/integrations', {
    'name': 'ERP 失败测试', 'system': 'ERP', 'direction': 'Outbound', 'endpoint': 'https://fail.example.com',
    'protocol': 'HTTPS/JSON', 'frequency': '测试', 'owner': '测试', 'useMock': True, 'mockFail': True
}, 'admin')
_, fail_sync = call('POST', f"/integrations/{fail_ep['id']}/sync?idempotencyKey=intfail-{SUFFIX}", '{}', 'admin')
fail_log_id = fail_sync.get('logId') if isinstance(fail_sync, dict) else None
if fail_log_id:
    _, retried = call('POST', f'/integrations/logs/{fail_log_id}/retry', {}, 'admin')
    check('INT-04', '失败日志可重试并记录次数', retried.get('retryCount', 0) >= 1 if isinstance(retried, dict) else False)
else:
    check('INT-04', '失败日志可重试并记录次数', False)
# ============================================================
# 一期增强补齐（P1 剩余项）：DIS-04 / TRK-01 / TRK-02 / FIN-02 / RPT-05
# ============================================================

# ---- DIS-04 多点配载校验 ----
# 载重/容积超限 + 时间窗冲突应被阻断；调整后通过
status, bad_plan = call('POST', '/enhance/loadplan/validate', {
    'vehicleId': vehicle['id'],
    'stops': [
        {'name': 'A点', 'longitude': 113.26, 'latitude': 23.13, 'weight': 999, 'volume': 999,
         'timeWindowStart': dt(1, 9), 'timeWindowEnd': dt(1, 12)},
        {'name': 'B点', 'longitude': 116.40, 'latitude': 39.90, 'weight': 1, 'volume': 1,
         'timeWindowStart': dt(1, 10), 'timeWindowEnd': dt(1, 13)}
    ]
}, 'dispatcher')
check('ENH-01', '多点配载超载/容积/时间窗冲突被阻断',
      status == 200 and bad_plan.get('valid') is False and len(bad_plan.get('violations', [])) >= 1 and len(bad_plan.get('conflicts', [])) >= 1)

status, good_plan = call('POST', '/enhance/loadplan/validate', {
    'vehicleId': vehicle['id'],
    'stops': [
        {'name': 'A点', 'longitude': 113.26, 'latitude': 23.13, 'weight': 1, 'volume': 1,
         'timeWindowStart': dt(1, 9), 'timeWindowEnd': dt(1, 11)},
        {'name': 'B点', 'longitude': 116.40, 'latitude': 39.90, 'weight': 1, 'volume': 1,
         'timeWindowStart': dt(1, 14), 'timeWindowEnd': dt(1, 16)}
    ]
}, 'dispatcher')
check('ENH-02', '合规配载通过且线路顺序可调整',
      status == 200 and good_plan.get('valid') is True and len(good_plan.get('orderedStops', [])) == 2)

# ---- TRK-01 定位接入：30秒点上报 + 幂等 ----
status, point = call('POST', f'/enhance/track/{w2_id}/point', {
    'longitude': 113.30, 'latitude': 23.15, 'speed': 60, 'occurTime': dt(-1, 10),
    'locationText': '高速服务区', 'idempotencyKey': f'enh-point-{SUFFIX}'
}, 'driver', f'enh-point-{SUFFIX}')
check('ENH-03', '定位点上报成功', status == 200 and bool(point.get('id')))
status, point2 = call('POST', f'/enhance/track/{w2_id}/point', {
    'longitude': 113.30, 'latitude': 23.15, 'speed': 60, 'occurTime': dt(-1, 10),
    'locationText': '高速服务区', 'idempotencyKey': f'enh-point-{SUFFIX}'
}, 'driver', f'enh-point-{SUFFIX}')
check('ENH-04', '定位点幂等去重', status == 200 and point2.get('id') == point.get('id'))
status, points = call('GET', f'/enhance/track/{w2_id}/points', user='dispatcher')
check('ENH-05', '轨迹点按时间存储可查', status == 200 and isinstance(points, list) and len(points) >= 1)

# ---- TRK-02 电子围栏：建围栏 + 进入/离开事件 ----
status, fence = call('POST', f'/enhance/geofence/{w2_id}', {
    'name': f'验收围栏-{SUFFIX}', 'centerLng': 113.26, 'centerLat': 23.13, 'radiusMeters': 5000,
    'triggerNode': 'Pickup'
}, 'dispatcher')
check('ENH-06', '电子围栏创建成功', status == 200 and bool(fence.get('id')) and fence.get('radiusMeters') == 5000)
status, enter_ev = call('POST', f'/enhance/geofence/{w2_id}/check', {
    'longitude': 113.26, 'latitude': 23.13, 'occurTime': dt(-1, 10), 'idempotencyKey': f'enh-fence-in-{SUFFIX}'
}, 'driver', f'enh-fence-in-{SUFFIX}')
check('ENH-07', '进入围栏触发 Enter 事件', status == 200 and any(e.get('event') == 'Enter' for e in enter_ev))
status, exit_ev = call('POST', f'/enhance/geofence/{w2_id}/check', {
    'longitude': 120.00, 'latitude': 30.00, 'occurTime': dt(-1, 11), 'idempotencyKey': f'enh-fence-out-{SUFFIX}'
}, 'driver', f'enh-fence-out-{SUFFIX}')
check('ENH-08', '离开围栏触发 Exit 事件', status == 200 and any(e.get('event') == 'Exit' for e in exit_ev))

# ---- FIN-02 费用试算对比 ----
status, est = call('POST', '/enhance/estimate', {
    'orderId': o2.get('id'), 'waybillId': w2_id, 'stage': 'waybill',
    'distance': 1900, 'waitingHours': 2, 'weight': 1
}, 'dispatcher')
check('ENH-09', '费用试算快照生成', status == 200 and float(est.get('estimatedAmount', 0)) > 0)
status, cmp = call('POST', f"/enhance/estimate/{est.get('id')}/compare?finalAmount=2000", {}, 'finance')
check('ENH-10', '试算与最终费用差异可解释',
      status == 200 and float(cmp.get('difference', -1)) == round(2000 - float(est.get('estimatedAmount', 0)), 2) and bool(cmp.get('reason')))

# ---- RPT-05 周期邮件订阅 ----
status, sub = call('POST', '/enhance/subscriptions', {
    'name': f'验收订阅-{SUFFIX}', 'reportType': 'carrier', 'frequency': 'Weekly',
    'recipients': 'ops@example.com', 'carrierId': carrier['id']
}, 'dispatcher')
check('ENH-11', '周期报表订阅创建', status == 200 and bool(sub.get('id')) and sub.get('frequency') == 'Weekly')
status, subs = call('GET', '/enhance/subscriptions', user='dispatcher')
check('ENH-12', '订阅列表可查询', status == 200 and isinstance(subs, list) and any(s.get('id') == sub.get('id') for s in subs))
status, sent = call('POST', '/enhance/subscriptions/send-due?force=true', {}, 'admin')
check('ENH-13', '到期订阅可手动触发发送', status == 200 and sent.get('dueCount', 0) >= 1 and sent.get('sentCount', 0) >= 1)

# 收尾：把 ERP 接口恢复为正常 Mock，避免污染 Web 演示状态
call('POST', '/integrations', {
    'name': 'ERP 订单/对账同步', 'system': 'ERP', 'direction': 'Outbound', 'endpoint': 'https://erp.example.com/api/tms',
    'protocol': 'HTTPS/JSON · OAuth2', 'frequency': '变更触发 + 每日 02:00 全量对账', 'owner': 'ERP 提供方',
    'useMock': True, 'mockFail': False
}, 'admin')

# ============================================================
# P2 二期（PRD V2.0 增补）：M1 绩效 / M2 门户 / M3 调度 / M4 财务集成
# ============================================================
perf_from = (datetime.now() - timedelta(days=30)).isoformat()
perf_to = (datetime.now() + timedelta(days=1)).isoformat()
qperf = {'from': perf_from, 'to': perf_to}

# ---- M1 CAR-05 评分计算与快照 ----
status, calculated = call('POST', '/performance/calculate?' + urllib.parse.urlencode(qperf), {}, 'dispatcher')
score_ok = status == 200 and isinstance(calculated, list) and bool(calculated)
if score_ok:
    x = calculated[0]
    expect = round(float(x['onTimeRate']) * 0.4 + (100 - float(x['exceptionRate'])) * 0.3 + float(x['podTimelyRate']) * 0.3, 1)
    score_ok = abs(float(x['score']) - expect) <= 0.15 and '×' in x['explanation']
check('CAR-05-01', '绩效评分按权重可解释计算', score_ok, str(calculated[0].get('score', '')) if calculated else '')

status, rules = call('GET', '/performance/rules', user='dispatcher')
grade_ok = status == 200 and isinstance(calculated, list) and all(
    (x['grade'] == 'A' and x['score'] >= rules['gradeA']) or
    (x['grade'] == 'B' and rules['gradeB'] <= x['score'] < rules['gradeA']) or
    (x['grade'] == 'C' and rules['gradeC'] <= x['score'] < rules['gradeB']) or
    (x['grade'] == 'D' and x['score'] < rules['gradeC']) for x in calculated)
check('CAR-05-02', '评分等级按阈值边界归类', grade_ok)

# ---- M1 RPT-04 排名 / 口径一致 / 角色范围 / 导出 ----
status, ranking = call('GET', '/performance/ranking', {**qperf, 'sortBy': 'score', 'desc': 'true'}, 'dispatcher')
scores = [x['score'] for x in ranking] if isinstance(ranking, list) else []
check('RPT-04-01', '绩效排名按评分降序', status == 200 and scores == sorted(scores, reverse=True))

_, rep_kpis = call('GET', '/reports/carriers', qperf, 'dispatcher')
kpi_map = {k['carrierId']: k['onTimeRate'] for k in rep_kpis}
consistent = isinstance(ranking, list) and all(abs(float(x['onTimeRate']) - float(kpi_map.get(x['carrierId'], -999))) < 0.01 for x in ranking)
check('RPT-04-02', '绩效口径与 REP-02 一致', consistent)

status, carrier_rank = call('GET', '/performance/ranking', qperf, 'carrier')
status2, customer_rank = call('GET', '/performance/ranking', qperf, 'customer')
check('RPT-04-03', '角色数据范围隔离', status == 200 and status2 == 200 and
      len(carrier_rank) <= 1 and len(customer_rank) == 0)

status, perf_csv = call('GET', '/performance/export', qperf, 'dispatcher')
check('RPT-04-04', '绩效排名可导出 CSV', status == 200 and perf_csv.get('content', '').startswith('\ufeff') and '承运商' in perf_csv.get('content', ''))

# ---- M2 POR-01 自助下单（幂等）----
pkey = f'portal-{SUFFIX}'
por_body = {
    'customerName': f'门户客户-{SUFFIX}', 'goodsName': '门户下单测试', 'weight': 1, 'volume': 1,
    'vehicleType': '厢式货车', 'pickupAddress': '广州', 'pickupWindowStart': dt(1, 9), 'pickupWindowEnd': dt(1, 12),
    'deliveryAddress': '深圳', 'deliveryWindowStart': dt(1, 16), 'deliveryWindowEnd': dt(1, 20),
    'referenceRate': 1000, 'idempotencyKey': pkey
}
status, por_order = call('POST', '/portal/orders', por_body, 'customer', pkey)
status2, por_order2 = call('POST', '/portal/orders', por_body, 'customer', pkey)
check('POR-01', '货主自助下单且幂等', status == 200 and status2 == 200 and
      por_order.get('status') == 'PendingReview' and por_order.get('id') == por_order2.get('id'))

status, por_list = call('GET', '/portal/orders', user='customer')
_, outsider_list = call('GET', '/portal/orders', user=outsider['userName'])
check('POR-02', '门户订单仅本人可见', status == 200 and any(o['id'] == por_order['id'] for o in por_list) and len(outsider_list) == 0)

status, por_track = call('GET', f'/portal/waybills/{wb_id}/track', user='customer')
status2, forbidden_track = call('GET', f'/portal/waybills/{wb_id}/track', user=outsider['userName'])
check('POR-03', '门户轨迹查询与越权拦截', status == 200 and por_track.get('count', 0) >= 1 and
      status2 >= 400 and err(forbidden_track) == 'AUTH_403')

status, por_fee = call('GET', f'/portal/waybills/{wb_id}/fees', user='customer')
check('POR-04', '门户费用对账查询', status == 200 and float(por_fee.get('feeTotal', 0)) > 0 and por_fee.get('waybillNo') == wb.get('waybillNo'))

# ---- M3 SCH-01~02 智能调度（新造已审核订单）----
sched_order_payload = {**order_payload, 'customerName': f'调度验收-{SUFFIX}',
                       'idempotencyKey': f'sched-order-{SUFFIX}'}
status, sched_order = call('POST', '/orders', sched_order_payload, 'customer')
call('POST', f"/orders/{sched_order.get('id')}/submit", {}, 'customer', f'sched-sub-{SUFFIX}')
call('POST', f"/orders/{sched_order.get('id')}/review", {'approved': True}, 'customer', f'sched-review-{SUFFIX}')

status, bad_weights = call('POST', '/scheduling/suggest', {
    'orderId': sched_order['id'], 'weightCost': 0.5, 'weightTime': 0.5, 'weightReliability': 0.5
}, 'dispatcher')
check('SCH-01', '权重和校验拦截', status >= 400 and err(bad_weights) == 'SCH_PARAM_001')

skey = f'sched-sug-{SUFFIX}'
status, sug = call('POST', '/scheduling/suggest', {
    'orderId': sched_order['id'], 'weightCost': 0.4, 'weightTime': 0.3, 'weightReliability': 0.3,
    'idempotencyKey': skey
}, 'dispatcher', skey)
cands = sug.get('candidates', []) if isinstance(sug, dict) else []
invalid_plates = {'粤C11111'}
clean = status == 200 and bool(cands) and all(c['plateNo'] not in invalid_plates for c in cands)
check('SCH-02', '候选运力资质/容量过滤', clean)

score_calc_ok = bool(cands) and all(
    abs(float(c['score']) - round(float(c['costScore']) * 0.4 + float(c['timeScore']) * 0.3 + float(c['reliabilityScore']) * 0.3, 1)) <= 0.15
    for c in cands) and sug.get('recommended', {}).get('score') == max(c['score'] for c in cands)
check('SCH-03', '多目标评分可解释且推荐最高分', score_calc_ok)

askey = f'sched-adopt-{SUFFIX}'
rec = sug.get('recommended') or {}
adopt_body = {'carrierId': rec.get('carrierId'), 'vehicleId': rec.get('vehicleId'),
              'plannedArrivalTime': dt(1, 20), 'idempotencyKey': askey}
status, adopted = call('POST', f"/scheduling/adopt/{sug.get('id')}", adopt_body, 'dispatcher', askey)
status2, adopted2 = call('POST', f"/scheduling/adopt/{sug.get('id')}", adopt_body, 'dispatcher', askey)
check('SCH-04', '采纳建议幂等生成唯一运单', status == 200 and status2 == 200 and adopted.get('id') == adopted2.get('id'))

status, after_sug = call('POST', '/scheduling/suggest', {
    'orderId': sched_order['id'], 'idempotencyKey': f'sched-after-{SUFFIX}'
}, 'dispatcher', f'sched-after-{SUFFIX}')
check('SCH-05', '已派车订单不可重复生成建议', status >= 400 and err(after_sug) == 'DIS_DUP_001')

# ---- M4 FIN-03~04 发票与总账 ----
ikey = f'inv-{SUFFIX}'
status, inv = call('POST', '/invoices', {'statementId': stmt_id, 'idempotencyKey': ikey}, 'finance', ikey)
_, inv_dup = call('POST', '/invoices', {'statementId': stmt_id, 'idempotencyKey': f'inv-dup-{SUFFIX}'}, 'finance', f'inv-dup-{SUFFIX}')
amount_ok = status == 200 and abs(float(inv.get('amount', 0)) - float(detail.get('checkedAmount', 0))) < 0.01
check('FIN-03-01', '发票金额与对账一致且防重复', amount_ok and err(inv_dup) == 'FIN_DUP_001')

status, issue = call('POST', f"/invoices/{inv.get('id')}/issue", {}, 'finance')
_, issue_again = call('POST', f"/invoices/{inv.get('id')}/issue", {}, 'finance')
_, denied = call('POST', '/invoices', {'statementId': stmt_id, 'idempotencyKey': f'inv-denied-{SUFFIX}'}, 'dispatcher', f'inv-denied-{SUFFIX}')
check('FIN-03-02', '发票状态流转与角色权限',
      status == 200 and issue.get('status') == 'Issued' and err(issue_again) == 'FIN_STATE_002' and err(denied) == 'AUTH_403')

lkey = f'ledger-{SUFFIX}'
status, sync1 = call('POST', f"/invoices/{inv.get('id')}/sync-ledger?idempotencyKey={lkey}", {}, 'finance')
status2, sync2 = call('POST', f"/invoices/{inv.get('id')}/sync-ledger?idempotencyKey={lkey}", {}, 'finance')
check('FIN-04-01', '总账推送成功且幂等', status == 200 and status2 == 200 and
      sync1.get('status') == 'Success' and sync1.get('id') == sync2.get('id'))

status, sync_logs = call('GET', f"/invoices/{inv.get('id')}/sync-logs", user='finance')
check('FIN-04-02', '总账同步日志可检索', status == 200 and len(sync_logs) >= 1 and bool(sync_logs[0].get('response')))

# ---- P3 生产化增强：JWT 鉴权 / 路径规划 / 运维探针 ----
try:
    import base64 as _b64
    status, login = call('POST', '/auth/login', {'userName': 'admin', 'password': '123456'}, user='')
    token = login.get('token') if isinstance(login, dict) else None
    jwt_shape = bool(token) and len(token.split('.')) == 3
    check('P3-AUTH-01', '登录签发三段式 JWT', status == 200 and jwt_shape)

    # Bearer token 调用业务接口（不依赖 X-User-Id，传空 user）
    status, _ = call('GET', '/orders', user='', token=token)
    check('P3-AUTH-02', 'Bearer JWT 可访问业务接口', status == 200)

    # 伪造 token：签名校验失败后回退 X-User-Id（RequireJwt=false），链路可用
    status, _ = call('GET', '/orders', user='dispatcher', token='a.b.c')
    check('P3-AUTH-03', '无效 JWT 回退 header 不阻断演示', status == 200)
except Exception as e:
    check('P3-AUTH-01', '登录签发三段式 JWT', False, str(e))
    check('P3-AUTH-02', 'Bearer JWT 可访问业务接口', False, str(e))
    check('P3-AUTH-03', '无效 JWT 回退 header 不阻断演示', False, str(e))

status, live = call('GET', '/health/live', user='')
check('P3-OPS-01', '存活探针 UP', status == 200 and live.get('status') == 'UP')
status, ready = call('GET', '/health/ready', user='')
check('P3-OPS-02', '就绪探针数据库连通', status == 200 and ready.get('status') == 'READY' and ready.get('database') is True)
status, info = call('GET', '/ops/info', user='')
check('P3-OPS-03', '部署信息含技术栈与模块', status == 200 and 'stack' in info and 'modules' in info)
status, metrics = call('GET', '/ops/metrics', user='')
check('P3-OPS-04', '运营指标可查询', status == 200 and 'waybills' in metrics and 'orders' in metrics)

status, cfg = call('GET', '/map/config', user='')
status2, route = call('GET', '/map/route', {'from': '北京市朝阳区', 'to': '上海市浦东新区'}, user='')
check('P3-MAP-01', '路径规划开关可见且结果可用',
      status == 200 and 'useRealRoute' in cfg and status2 == 200 and float(route.get('distanceKm', 0)) > 0)

# ============================================================
# P4 生产化增强第二阶段：真实 HTTP 调用 / 真实邮件投递 / 角色校验
# ============================================================
real_cfg = json.dumps({
    'method': 'POST', 'timeoutMs': 5000,
    'headers': {'X-TMS-Marker': f'P4-{SUFFIX}'}
}, ensure_ascii=False)
status, real_ep = call('POST', '/integrations', {
    'name': 'ERP 真实 HTTP 联调', 'system': 'ERP', 'direction': 'Outbound',
    'endpoint': 'http://localhost:5000/api/integrations/echo',
    'protocol': 'HTTPS/JSON · HTTP 适配器', 'frequency': '联调', 'owner': 'TMS',
    'isEnabled': True, 'useMock': False, 'mockFail': False, 'configJson': real_cfg
}, 'admin')
check('P4-HTTP-01', '真实端点配置可保存', status == 200 and real_ep.get('useMock') is False)
status, real_sync = call('POST', f"/integrations/{real_ep['id']}/sync?idempotencyKey=p4real-{SUFFIX}",
                         '{"ping":"p4"}', 'admin')
check('P4-HTTP-02', '真实 HTTP 调用成功并回显自定义头',
      status == 200 and real_sync.get('success') is True and f'P4-{SUFFIX}' in (real_sync.get('responseBody') or ''))

status, bad_ep = call('POST', '/integrations', {
    'name': 'WMS 非法端点联调', 'system': 'WMS', 'direction': 'Inbound',
    'endpoint': 'not-a-url', 'protocol': 'HTTPS/JSON · API Key',
    'frequency': '联调', 'owner': 'TMS', 'isEnabled': True, 'useMock': False,
    'mockFail': False, 'configJson': json.dumps({'method': 'POST'})
}, 'admin')
status, bad_sync = call('POST', f"/integrations/{bad_ep['id']}/sync?idempotencyKey=p4bad-{SUFFIX}", '{}', 'admin')
check('P4-HTTP-03', '非法真实端点失败并记录原因',
      status == 200 and bad_sync.get('success') is False and
      ('REAL_ENDPOINT_INVALID' in (bad_sync.get('responseBody') or '') or
       'REAL_ENDPOINT_INVALID' in (bad_sync.get('errorMessage') or '')))

status, denied = call('POST', f"/integrations/{real_ep['id']}/sync?idempotencyKey=p4deny-{SUFFIX}", '{}', 'driver')
check('P4-SEC-01', '司机角色调用集成写操作被拒绝', status >= 400 and err(denied) == 'AUTH_403')

status, p4_sub = call('POST', '/enhance/subscriptions', {
    'name': f'P4投递订阅-{SUFFIX}', 'reportType': 'overview', 'frequency': 'Daily',
    'recipients': 'p4@example.com'
}, 'dispatcher')
status, p4_sent = call('POST', '/enhance/subscriptions/send-due?force=true', {}, 'admin')
check('P4-MAIL-01', '周期报表以真实邮件通道投递',
      status == 200 and p4_sent.get('channel') == 'File' and
      any('.eml' in m and f'P4投递订阅-{SUFFIX}' in m for m in p4_sent.get('messages', [])))
status, outbox = call('GET', '/ops/mail-outbox', user='')
check('P4-MAIL-02', '发件箱可查询 .eml 文件',
      status == 200 and outbox.get('mode') == 'File' and outbox.get('count', 0) >= 1)

# 收尾：恢复演示环境的 Mock 状态
call('POST', '/integrations', {
    'name': 'ERP 订单/对账同步', 'system': 'ERP', 'direction': 'Outbound',
    'endpoint': 'https://erp.example.com/api/tms', 'protocol': 'HTTPS/JSON · OAuth2',
    'frequency': '变更触发 + 每日 02:00 全量对账', 'owner': 'ERP 提供方',
    'isEnabled': True, 'useMock': True, 'mockFail': False
}, 'admin')
call('POST', '/integrations', {
    'name': 'WMS 出入库事件', 'system': 'WMS', 'direction': 'Inbound',
    'endpoint': 'https://wms.example.com/api/events', 'protocol': 'HTTPS/JSON · API Key',
    'frequency': '事件实时推送', 'owner': '仓储提供方',
    'isEnabled': True, 'useMock': True, 'mockFail': False
}, 'admin')

print('=' * 70)
print(f'通过 {len(PASS)} 项 / 失败 {len(FAIL)} 项')
if FAIL:
    print('失败用例：', ', '.join(FAIL))
print('=' * 70)
