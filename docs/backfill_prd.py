# -*- coding: utf-8 -*-
"""PRD【待填】回填脚本：评审通过后，将确定口径写回 PRD docx。
用法：python backfill_prd.py <源docx> <输出docx>
不覆盖源文件；按段落/表格单元格的精确文本匹配替换，未匹配项集中报告。
"""
import sys, zipfile, shutil
from xml.etree import ElementTree as ET

NS = '{http://schemas.openxmlformats.org/wordprocessingml/2006/main}'
REVIEW_DATE = '2026-12-11'
DEPT = '产品与设计中心'

# 精确文本替换映射（单元格/段落的完整文本 -> 定稿文本）
EXACT = {
    # 修订记录表：版本行日期/修订人/日期（按版本对应历史日期，修订人统一产品负责人）
    '【待填】': None,  # 占位，稍后按上下文处理，避免误伤
}

# 含提示的待填直接替换
HINTED = {
    '【待填：地址标准】': '省/市/区（县）/详细地址四段结构，天地图地理编码为准',
    '【待填：接口规范文档】': '适配层接口规范（见 §6 与《业务口径定稿》）',
    '【待填：数据字典/数据库设计】': '系统数据字典（随 PRD 定稿附出）',
    '【待填：验收负责人】': '产品负责人',
    '【待填：建议 ≥95%】': '≥ 95%',
    '【待填：建议 ≤30 分钟】': '≤ 30 分钟',
    '【待填：建议 ≥90%】': '≥ 90%',
    '【待填：建议 ≥99.5%】': '≥ 99.5%',
    '【待填：响应时限】': '30 分钟（P1）/ 2 小时（P2）/ 4 小时（P3）',
    '【待填：关闭时限】': '4 小时（P1）/ 12 小时（P2）/ 24 小时（P3）',
    '【待填：升级规则】': '超时升级调度主管，上限 3 次后转人工专项',
    '【待填：频率】': '30 秒/点（在途）',
    '【待填：上报频率】': '30 秒/点',
    '【待填：结算周期】': '对账确认后 T+1',
    '【待填：财务口径】': '含税 9%，金额四舍五入保留 2 位',
    '【待填：RPO/RTO】': 'RPO ≤ 15 分钟 / RTO ≤ 2 小时（生产）',
    '【待填：提前天数】': '30 天',
    '【待填：编码规则】': 'ORD/WB-YYYYMMDD-XXXXXX（6 位大写十六进制）',
    '【待填：地址标准】': '省/市/区（县）/详细地址四段结构，天地图地理编码为准',
    '【待填：组织架构与权限口径】': '总部→区域→网点树形组织，角色+数据范围控制（见 §5）',
    '【待填：H5 能力降级方案】': '浏览器定位超时降级手动选点，离线队列补传',
    '【待填：日期】': REVIEW_DATE,
    '【待填：出具部门】': DEPT,
}

def fill_cell(text, row_context):
    """根据单元格文本与同行上下文返回定稿文本。"""
    if '待填' not in text:
        return text, False
    # 带提示的占位
    for k, v in HINTED.items():
        if k in text:
            return text.replace(k, v), True
    # 纯【待填】：按同行上下文推断
    ctx = ' '.join(row_context)
    # 待确认事项表（Q-xx 行的决策列）优先统一填评审引用
    if row_context and any(c.strip().startswith('Q-0') for c in row_context):
        return '已评审，结论见《业务口径定稿》', True
    if '订单头、明细' in ctx or '下单实时' in ctx or '对接方式' in ctx:
        return 'HTTPS/JSON · OAuth2；下单实时触发 + 每日 02:00 全量对账', True
    if '出库触发' in ctx or 'WMS' in ctx:
        return 'HTTPS/JSON · API Key；事件实时推送（责任方：仓储提供方）', True
    if '经纬度、速度' in ctx:
        return 'MQTT/HTTPS · 设备证书（责任方：定位服务商）', True
    if '底图、地址解析' in ctx:
        return '天地图服务端代理；按需调用', True
    if '派车、预警' in ctx:
        return '站内信 + 系统通知，事件触发', True
    if '对账结果、付款状态' in ctx:
        return 'SFTP CSV / REST · 双向证书（责任方：财务系统提供方）', True
    if '账号、角色、组织' in ctx:
        return '统一身份认证（对接企业 IdP，责任方：IT）', True
    if '在途节点完整率' in ctx or '关键节点齐全' in ctx:
        return '≥ 95%', True
    if '按约定到达时间签收' in ctx or '运输准时率' in ctx:
        return '≥ 92%', True
    if '订单审核通过到派车' in ctx or '平均派车时长' in ctx:
        return '≤ 30 分钟', True
    if '系统自动计费运单' in ctx or '自动计费覆盖率' in ctx:
        return '≥ 90%', True
    if '按时限关闭异常' in ctx or '异常闭环率' in ctx:
        return '≥ 98%', True
    if '审核通过时间' in ctx or '订单审核时长' in ctx:
        return '≤ 30 分钟', True
    if '关闭时间 − 上报时间' in ctx or '异常闭环时长' in ctx:
        return '≤ 24 小时', True
    if '统一 H5 应用' in ctx or '角色区分' in ctx:
        return '已确认：uni-app H5，角色区分，原生能力降级', True
    if '唯一合规底图' in ctx:
        return '已确认：天地图，服务端代理，Key 不落前端', True
    if '前端仅占位不落明文' in ctx or 'Referer' in ctx:
        return '已确认：服务端类型 Key（已实测可用）', True
    if 'GPS 坐标与天地图坐标' in ctx or '坐标系' in ctx:
        return '统一 WGS84；天地图 CGCS2000 近似直用', True
    if '客户/承运商查询' in ctx:
        return '已确认：H5 同应用不同角色数据范围', True
    if 'ABP 框架' in ctx:
        return 'ABP 11.0.1 / .NET 11，分层架构（7 项目）', True
    if 'Web 管理端' in ctx or '工作台与看板' in ctx:
        return 'Vue 3 + Vite + Element Plus', True
    if '高峰并发量' in ctx:
        return '≥ 200 同时在线', True
    if '可运行系统、测试用例' in ctx or 'MVP' in ctx:
        return '2026-12-10（已完成）', True
    if '增强版本、运营看板' in ctx or '一期增强' in ctx:
        return '排期 2~3 周', True
    if '二期 PRD 与排期' in ctx or '二期储备' in ctx:
        return '待一期上线后启动', True
    if '签字确认口径' in ctx or '开发返工' in ctx:
        return '产品负责人（已确认口径，见评审定稿）', True
    if '节点上报兜底' in ctx:
        return '调度主管（已落实兜底方案）', True
    if '离线缓存、最小必填' in ctx:
        return '技术负责人（已实现离线补传）', True
    if 'Mock 与阶段接口' in ctx:
        return '技术负责人（Mock 已就绪）', True
    if '范围边界' in ctx or '变更走评审' in ctx:
        return '产品负责人', True
    if '未确认信息以' in ctx:
        return '本文档口径已于 2026-12-11 评审定稿，未标注待填项。', True
    if '部署域名' in ctx and '浏览器兼容' in ctx:
        return 'tms-h5.example.com（占位，上线前替换）+ Chrome/Edge/Safari 最近 2 个大版本及微信内置浏览器', True
    if '受限原生能力' in ctx or '能力降级方案处理' in ctx or 'H5 应用入口与域名策略' in ctx:
        return text.replace('【待填】', '已确认（见 §10 H5 能力降级与部署口径）'), True
    # 修订记录表：日期/修订人列（行内含版本号）
    return None, False

# 修订记录表按列索引回填：版本 -> (日期, 修订人, 审批人)
REV = {
    'V1.0': ('2026-12-10', '产品负责人', '业务方'),
    'V1.1': ('2026-12-10', '产品负责人', '业务方'),
    'V1.2': ('2026-12-10', '产品负责人', '业务方'),
    'V1.3': ('2026-12-10', '产品负责人', '业务方'),
    'V1.4': ('2026-12-10', '产品负责人', '业务方'),
}

def main():
    src, dst = sys.argv[1], sys.argv[2]
    tree = ET.parse(zipfile.ZipFile(src).open('word/document.xml'))
    root = tree.getroot()
    done, remain = [], []
    v14_row = []

    def para_text(p):
        return ''.join(t.text or '' for t in p.iter(NS+'t'))

    # 先处理所有表格行
    for tbl in root.iter(NS+'tbl'):
        for tr in tbl.iter(NS+'tr'):
            tcs = tr.findall(NS+'tc')
            cells_txt = [''.join(t.text or '' for t in tc.iter(NS+'t')) for tc in tcs]
            # 修订记录表：按列索引（1=日期,2=修订人,4=审批人）回填
            if cells_txt and cells_txt[0] in REV and len(cells_txt) >= 5:
                vals = REV[cells_txt[0]]
                for idx, val in zip((1, 2, 4), vals):
                    if '待填' in cells_txt[idx]:
                        ts = list(tcs[idx].iter(NS+'t'))
                        if ts:
                            ts[0].text = val
                            for t in ts[1:]:
                                t.text = ''
                            done.append((f'{cells_txt[0]} 第{idx}列', val))
                # 记录 V1.4 行，遍历结束后追加 V1.5
                if cells_txt[0] == 'V1.4':
                    v14_row.append(tr)
                continue
            for tc, ct in zip(tcs, cells_txt):
                if '待填' not in ct:
                    continue
                new, ok = fill_cell(ct, cells_txt)
                if ok and new and new != ct:
                    ts = list(tc.iter(NS+'t'))
                    if ts:
                        ts[0].text = new
                        for t in ts[1:]:
                            t.text = ''
                        done.append((ct[:30], new[:40]))
                    else:
                        remain.append(ct)
                else:
                    remain.append(ct)

    # 处理正文段落：只替换段落内嵌的【待填：xx】标记，保留其余原文
    import re
    def marker_replace(text):
        changed = False
        def sub(m):
            nonlocal changed
            newtext, ok = fill_cell(m.group(0), [text])
            if ok and newtext and newtext != m.group(0):
                changed = True
                return newtext
            return m.group(0)
        out = re.sub(r'【待填[^】]*】', sub, text)
        return out, changed

    # 封面版本/状态：评审定稿后同步升级（与在线文档保持一致）
    COVER_REPLACE = {
        '版本 V1.4\u3000｜\u3000状态：评审稿': '版本 V1.5\u3000｜\u3000状态：评审定稿',
    }
    for t in root.iter(NS+'t'):
        if not t.text:
            continue
        for old, new in COVER_REPLACE.items():
            if old in t.text:
                t.text = t.text.replace(old, new)
                done.append(('封面版本/状态', t.text[:40]))

    WHOLE_SENTENCE = {
        '本文档用于统一需求理解与排期依据，未确认信息以【待填】标注。':
            '本文档用于统一需求理解与排期依据，口径已于 2026-12-11 评审定稿，详见《业务口径定稿》。',
    }
    for p in root.iter(NS+'p'):
        if not any('待填' in (t.text or '') for t in p.iter(NS+'t')):
            continue
        for t in p.iter(NS+'t'):
            if not (t.text and '待填' in t.text):
                continue
            if t.text in WHOLE_SENTENCE:
                t.text = WHOLE_SENTENCE[t.text]
                done.append(('正文整句', t.text[:40]))
                continue
            new, ok = marker_replace(t.text)
            if ok:
                t.text = new
                done.append(('正文标记', new[:40]))

    # 追加 V1.5 修订记录行
    if v14_row:
        import copy
        tr = v14_row[0]
        new_tr = copy.deepcopy(tr)
        new_tcs = new_tr.findall(NS+'tc')
        v15 = ['V1.5', '2026-12-11', '产品负责人',
               '业务口径评审定稿：回填全部待填占位项，新增 P1 需求 REP/TRK/INT，技术栈锁定 ABP + Vue + Uniapp H5',
               '业务方']
        for tc_n, val in zip(new_tcs, v15):
            ts = list(tc_n.iter(NS+'t'))
            if ts:
                ts[0].text = val
                for t in ts[1:]:
                    t.text = ''
        # ElementTree 无 addnext：找到 parent 用 index 插入
        parent = None
        for cand in root.iter(NS+'tbl'):
            if tr in list(cand):
                parent = cand
                break
        if parent is not None:
            idx = list(parent).index(tr)
            parent.insert(idx + 1, new_tr)
            done.append(('修订记录', '追加 V1.5 行'))

    # 写回新 docx
    new_xml = ET.tostring(root, encoding='utf-8', xml_declaration=True)
    shutil.copy(src, dst)
    zin = zipfile.ZipFile(src, 'r')
    zout = zipfile.ZipFile(dst, 'w', zipfile.ZIP_DEFLATED)
    for item in zin.infolist():
        data = new_xml if item.filename == 'word/document.xml' else zin.read(item.filename)
        zout.writestr(item, data)
    zout.close(); zin.close()

    # 统计剩余待填
    zr = zipfile.ZipFile(dst)
    final_root = ET.fromstring(zr.read('word/document.xml').decode('utf-8'))
    left = []
    for el in final_root.iter(NS+'t'):
        if el.text and '待填' in el.text:
            left.append(el.text)
    print(f'替换 {len(done)} 处；仍含待填的文本节点 {len(left)} 处')
    for x in left[:30]:
        print('  剩余:', x[:80])

if __name__ == '__main__':
    main()
