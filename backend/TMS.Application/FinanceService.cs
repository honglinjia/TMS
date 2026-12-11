using Microsoft.AspNetCore.Http;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace TMS.Application;

/// <summary>PRD 表 4-5 / 4-21：FIN-01~05（计费规则、试算、对账、差异、付款回写）</summary>
public class FinanceService : TmsServiceBase
{
    public FinanceService(TmsDbContext db, IHttpContextAccessor http) : base(db, http) { }

    private static decimal ParseDecimal(JsonElement obj, string name, decimal fallback = 0)
        => obj.TryGetProperty(name, out var v) && v.TryGetDecimal(out var d) ? d : fallback;

    /// <summary>FIN-01/02 计费引擎：规则版本化，命中规则有说明，金额 2 位小数。</summary>
    public async Task<CalculateOutput> CalculateAsync(FeeCalculateInput input)
    {
        var wb = await db.Waybills.FindAsync(input.WaybillId) ?? throw new TmsBusinessException("FIN_404", "运单不存在", "请刷新后重试。");
        var rules = await db.PricingRules.Where(r => r.IsActive && r.EffectiveFrom <= DateTime.Now &&
            (r.EffectiveTo == null || r.EffectiveTo >= DateTime.Now)).ToListAsync();
        var lines = new List<FeeLineDto>();

        var flat = rules.FirstOrDefault(r => r.FeeType == FeeType.LineFlat);
        if (flat is not null)
        {
            using var doc = JsonDocument.Parse(flat.ConfigJson);
            var cfg = doc.RootElement;
            var from = cfg.TryGetProperty("from", out var f) ? f.GetString() : null;
            var to = cfg.TryGetProperty("to", out var t) ? t.GetString() : null;
            if ((string.IsNullOrEmpty(from) || input.From is null || input.From.Contains(from)) &&
                (string.IsNullOrEmpty(to) || input.To is null || input.To.Contains(to)))
            {
                var amount = ParseDecimal(cfg, "amount");
                lines.Add(new FeeLineDto(FeeType.LineFlat, $"v{flat.Version}", 1, amount, BizRules.Amount(amount), flat.TaxIncluded,
                    $"命中线路包干规则「{flat.Name}」：{from ?? "任意起点"} → {to ?? "任意终点"}，固定 {amount:0.00} 元"));
            }
        }

        var weightRule = rules.FirstOrDefault(r => r.FeeType == FeeType.Weight);
        if (weightRule is not null && !input.UseTiered)
        {
            using var doc = JsonDocument.Parse(weightRule.ConfigJson);
            var price = ParseDecimal(doc.RootElement, "pricePerTon");
            var amount = BizRules.Amount(input.Weight * price);
            lines.Add(new FeeLineDto(FeeType.Weight, $"v{weightRule.Version}", BizRules.Weight(input.Weight), price, amount, weightRule.TaxIncluded,
                $"重量计费：{input.Weight:0.000} 吨 × {price:0.00} 元/吨"));
        }

        var tiered = rules.FirstOrDefault(r => r.FeeType == FeeType.Tiered);
        if (tiered is not null && input.UseTiered)
        {
            using var doc = JsonDocument.Parse(tiered.ConfigJson);
            decimal price = 0; string? hit = null;
            foreach (var tier in doc.RootElement.EnumerateArray())
            {
                var min = ParseDecimal(tier, "min"); var max = ParseDecimal(tier, "max");
                if (input.Weight >= min && input.Weight < max) { price = ParseDecimal(tier, "price"); hit = $"{min:0.000}–{max:0.000} 吨"; break; }
            }
            var amount = BizRules.Amount(input.Weight * price);
            lines.Add(new FeeLineDto(FeeType.Tiered, $"v{tiered.Version}", BizRules.Weight(input.Weight), price, amount, tiered.TaxIncluded,
                $"阶梯价命中区间「{hit ?? "未命中"}」：{input.Weight:0.000} 吨 × {price:0.00} 元/吨"));
        }

        var mileage = rules.FirstOrDefault(r => r.FeeType == FeeType.Mileage);
        if (mileage is not null && input.Distance > 0)
        {
            using var doc = JsonDocument.Parse(mileage.ConfigJson);
            var price = ParseDecimal(doc.RootElement, "pricePerKm");
            var amount = BizRules.Amount(input.Distance * price);
            lines.Add(new FeeLineDto(FeeType.Mileage, $"v{mileage.Version}", input.Distance, price, amount, mileage.TaxIncluded,
                $"里程计费：{input.Distance:0.0} km × {price:0.00} 元/km"));
        }

        var waiting = rules.FirstOrDefault(r => r.FeeType == FeeType.Waiting);
        if (waiting is not null && input.WaitingHours > 0)
        {
            using var doc = JsonDocument.Parse(waiting.ConfigJson);
            var price = ParseDecimal(doc.RootElement, "pricePerHour");
            var amount = BizRules.Amount(input.WaitingHours * price);
            lines.Add(new FeeLineDto(FeeType.Waiting, $"v{waiting.Version}", input.WaitingHours, price, amount, waiting.TaxIncluded,
                $"等待费：{input.WaitingHours:0.00} 小时 × {price:0.00} 元/小时"));
        }

        if (lines.Count == 0)
            lines.Add(new FeeLineDto(FeeType.LineFlat, "default", 1, wb.TotalFee, wb.TotalFee, true, $"未命中规则，按运单参考运费 {wb.TotalFee:0.00} 元计"));
        var total = BizRules.Amount(lines.Sum(l => l.Amount));
        wb.TotalFee = total;
        await db.SaveChangesAsync();
        return new CalculateOutput(total, lines);
    }

    /// <summary>FIN-01 正式计费：试算结果落费用明细，规则版本可追溯。</summary>
    public async Task<CalculateOutput> SettleAsync(Guid waybillId, FeeCalculateInput input)
    {
        var result = await CalculateAsync(input with { WaybillId = waybillId });
        foreach (var l in result.Lines)
            db.FeeDetails.Add(new FeeDetail
            {
                WaybillId = waybillId, FeeType = l.FeeType, RuleVersion = l.RuleVersion,
                Quantity = l.Quantity, UnitPrice = l.UnitPrice, Amount = l.Amount,
                TaxIncluded = l.TaxIncluded, Description = l.Description, Creator = UserName
            });
        await db.SaveChangesAsync();
        await LogAsync("Waybill", waybillId.ToString(), "SettleFee", null, new { result.Total, Lines = result.Lines.Count });
        await NotifyAsync("FeeSettled", "finance", "费用已计算", $"运单费用合计 {result.Total:0.00} 元，请核对。", waybillId);
        return result;
    }

    /// <summary>FIN-03 对账单：按周期与承运商生成，金额与运单明细逐笔可核。</summary>
    public Task<ReconciliationStatement> GenerateStatementAsync(StatementInput input) =>
        IdempotentAsync("statement.generate", input.IdempotencyKey, async () =>
        {
            await EnsurePermissionAsync(UserRole.Finance, UserRole.Admin);
            var wbQuery = db.Waybills.Where(w => w.CarrierId == input.CarrierId && w.PodTime != null && w.PodTime >= input.PeriodStart && w.PodTime <= input.PeriodEnd);
            var waybills = await wbQuery.ToListAsync();
            if (waybills.Count == 0)
                throw new TmsBusinessException("FIN_STMT_001", "该周期内没有可结算运单", "请调整结算周期或承运商。");
            var stmt = new ReconciliationStatement
            {
                StatementNo = NextNo("ST", Guid.NewGuid()), CarrierId = input.CarrierId,
                PeriodStart = input.PeriodStart, PeriodEnd = input.PeriodEnd,
                Status = StatementStatus.Draft, Creator = UserName, IdempotencyKey = input.IdempotencyKey
            };
            db.Statements.Add(stmt);
            await db.SaveChangesAsync();
            decimal total = 0;
            foreach (var wb in waybills)
            {
                var details = await db.FeeDetails.Where(f => f.WaybillId == wb.Id && f.StatementId == null).ToListAsync();
                if (details.Count == 0)
                {
                    db.FeeDetails.Add(new FeeDetail
                    {
                        WaybillId = wb.Id, StatementId = stmt.Id, FeeType = FeeType.LineFlat,
                        RuleVersion = "v1", Quantity = 1, UnitPrice = wb.TotalFee, Amount = wb.TotalFee,
                        TaxIncluded = true, Description = $"运单 {wb.WaybillNo} 参考运费", Creator = UserName
                    });
                    total += wb.TotalFee;
                }
                else
                {
                    foreach (var d in details) { d.StatementId = stmt.Id; total += d.Amount; }
                }
            }
            stmt.TotalAmount = BizRules.Amount(total);
            await db.SaveChangesAsync();
            await LogAsync("Statement", stmt.Id.ToString(), "Generate", null, new { stmt.StatementNo, stmt.TotalAmount });
            await NotifyAsync("Statement", "carrier", "对账单待确认", $"对账单 {stmt.StatementNo} 金额 {stmt.TotalAmount:0.00} 元，请确认。", stmt.Id);
            return stmt;
        });

    /// <summary>对账单提交：草稿 → 待确认（PRD 表 3-2 状态机）</summary>
    public async Task<ReconciliationStatement> SubmitAsync(Guid statementId)
    {
        var s = await db.Statements.FindAsync(statementId) ?? throw new TmsBusinessException("FIN_404", "对账单不存在", "请刷新后重试。");
        StateMachine.EnsureStatement(s.Status, StatementStatus.PendingConfirm);
        var before = new { s.Status };
        s.Status = StatementStatus.PendingConfirm;
        await db.SaveChangesAsync();
        await LogAsync("Statement", statementId.ToString(), "Submit", before, new { s.Status });
        await NotifyAsync("Statement", "carrier", "对账单待确认", $"对账单 {s.StatementNo} 已提交，请确认。", s.Id);
        return s;
    }

    public async Task<ReconciliationStatement> ConfirmAsync(Guid statementId, string? idempotencyKey = null) =>
        await IdempotentAsync("statement.confirm", idempotencyKey, async () =>
        {
            await EnsurePermissionAsync(UserRole.Finance, UserRole.Carrier, UserRole.Admin);
            var s = await db.Statements.FindAsync(statementId) ?? throw new TmsBusinessException("FIN_404", "对账单不存在", "请刷新后重试。");
            StateMachine.EnsureStatement(s.Status, StatementStatus.Confirmed);
            var before = new { s.Status };
            s.Status = StatementStatus.Confirmed; s.ConfirmedTime = DateTime.Now;
            await db.SaveChangesAsync();
            await LogAsync("Statement", statementId.ToString(), "Confirm", before, new { s.Status });
            return s;
        });

    /// <summary>FIN-04 差异处理：状态流转完整，已确认明细不受影响。</summary>
    public async Task<ReconciliationStatement> DisputeAsync(Guid statementId, DisputeInput input)
    {
        var s = await db.Statements.FindAsync(statementId) ?? throw new TmsBusinessException("FIN_404", "对账单不存在", "请刷新后重试。");
        StateMachine.EnsureStatement(s.Status, StatementStatus.Disputed);
        var before = new { s.Status, s.DisputeNote };
        s.Status = StatementStatus.Disputed; s.DisputeNote = input.Note;
        await db.SaveChangesAsync();
        await LogAsync("Statement", statementId.ToString(), "Dispute", before, new { s.Status, input.Note });
        await NotifyAsync("Dispute", "finance", "对账差异", $"对账单 {s.StatementNo} 存在异议：{input.Note}", s.Id);
        return s;
    }

    public async Task<ReconciliationStatement> ResolveDisputeAsync(Guid statementId, DisputeInput input)
    {
        await EnsurePermissionAsync(UserRole.Finance, UserRole.Admin);
        var s = await db.Statements.FindAsync(statementId) ?? throw new TmsBusinessException("FIN_404", "对账单不存在", "请刷新后重试。");
        if (s.Status == StatementStatus.Confirmed || s.Status == StatementStatus.Paid)
            throw new TmsBusinessException("FIN_DISPUTE_001", "已确认账单不可再处理差异", "请新建调整单处理。");
        s.DisputeNote = input.Note;
        await db.SaveChangesAsync();
        await LogAsync("Statement", statementId.ToString(), "ResolveDispute", null, new { s.DisputeNote });
        return s;
    }

    /// <summary>FIN-05 付款状态回写：已付款账单不可被重复标记。</summary>
    public async Task<ReconciliationStatement> MarkPaidAsync(Guid statementId, string? idempotencyKey = null)
    {
        await EnsurePermissionAsync(UserRole.Finance, UserRole.Admin);
        var s = await db.Statements.FindAsync(statementId) ?? throw new TmsBusinessException("FIN_404", "对账单不存在", "请刷新后重试。");
        if (s.Status == StatementStatus.Paid)
            throw new TmsBusinessException("FIN_PAID_001", "该账单已付款，不可重复标记", "请核对付款记录。");
        StateMachine.EnsureStatement(s.Status, StatementStatus.Paid);
        var before = new { s.Status };
        s.Status = StatementStatus.Paid; s.PaidTime = DateTime.Now;
        await db.SaveChangesAsync();
        await LogAsync("Statement", statementId.ToString(), "MarkPaid", before, new { s.Status, s.PaidTime });
        return s;
    }

    public async Task<object> StatementDetailAsync(Guid statementId)
    {
        var s = await db.Statements.FindAsync(statementId) ?? throw new TmsBusinessException("FIN_404", "对账单不存在", "请刷新后重试。");
        var lines = await db.FeeDetails.Where(f => f.StatementId == statementId)
            .Select(f => new { f.WaybillId, f.FeeType, f.RuleVersion, f.Quantity, f.UnitPrice, f.Amount, f.Description }).ToListAsync();
        var sum = BizRules.Amount(lines.Sum(l => l.Amount));
        if (sum != s.TotalAmount)
            throw new TmsBusinessException("FIN_CHECK_001", "对账单金额与明细不一致", "请财务核对后重新生成账单。");
        return new { statement = s, lines, checkedAmount = sum, consistent = true };
    }
}
