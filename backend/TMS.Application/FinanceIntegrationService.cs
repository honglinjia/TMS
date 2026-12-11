using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;

namespace TMS.Application;

/// <summary>
/// P2 M4（PRD V2.0 增补）：FIN-03 发票管理 + FIN-04 总账对接（Mock 适配器，复用 INT 财务接口配置）。
/// </summary>
public class FinanceIntegrationService : TmsServiceBase
{
    public FinanceIntegrationService(TmsDbContext db, IHttpContextAccessor http) : base(db, http) { }

    /// <summary>FIN-03 对账确认/付款后生成发票；同一对账单仅一张有效发票。</summary>
    public Task<InvoiceDto> CreateAsync(InvoiceInput input) =>
        IdempotentAsync("invoice.create", input.IdempotencyKey, async () =>
        {
            await EnsurePermissionAsync(UserRole.Finance, UserRole.Admin);
            var statement = await db.Statements.FindAsync(input.StatementId)
                ?? throw new TmsBusinessException("FIN_404", "对账单不存在", "请刷新对账单列表后重试。");
            if (statement.Status is not (StatementStatus.Confirmed or StatementStatus.Paid))
                throw new TmsBusinessException("FIN_STATE_001", "仅已确认或已付款对账单可开具发票", "请先完成对账确认。");
            if (await db.Invoices.AnyAsync(i => i.StatementId == statement.Id && i.Status != InvoiceStatus.Void))
                throw new TmsBusinessException("FIN_DUP_001", "该对账单已存在有效发票", "请勿重复开票；如需重开请先作废。");
            var carrier = await db.Carriers.FindAsync(statement.CarrierId);
            var inv = new Invoice
            {
                InvoiceNo = NextNo("INV", Guid.NewGuid()), StatementId = statement.Id,
                CarrierId = statement.CarrierId, Amount = Math.Round(statement.TotalAmount, 2),
                Status = InvoiceStatus.Draft, IdempotencyKey = input.IdempotencyKey, Creator = UserName
            };
            db.Invoices.Add(inv);
            await db.SaveChangesAsync();
            await LogAsync("Invoice", inv.Id.ToString(), "Create", null, new { inv.InvoiceNo, inv.Amount });
            return ToDto(inv, carrier?.Name ?? "—");
        });

    public async Task<List<InvoiceDto>> InvoicesAsync(InvoiceStatus? status)
    {
        var q = db.Invoices.AsQueryable();
        if (status.HasValue) q = q.Where(i => i.Status == status.Value);
        var names = await db.Carriers.ToDictionaryAsync(c => c.Id, c => c.Name);
        var list = await q.OrderByDescending(i => i.CreationTime)
            .Select(i => new InvoiceDto(i.Id, i.InvoiceNo, i.StatementId, i.CarrierId, "", i.Amount, i.Status, i.IssuedTime))
            .ToListAsync();
        return list.Select(x => x with { CarrierName = names.GetValueOrDefault(x.CarrierId, "—") }).ToList();
    }

    public async Task<InvoiceDto> IssueAsync(Guid id)
    {
        await EnsurePermissionAsync(UserRole.Finance, UserRole.Admin);
        var inv = await db.Invoices.FindAsync(id)
            ?? throw new TmsBusinessException("FIN_404", "发票不存在", "请刷新后重试。");
        if (inv.Status != InvoiceStatus.Draft)
            throw new TmsBusinessException("FIN_STATE_002", "仅草稿发票可开具", "请检查发票当前状态。");
        inv.Status = InvoiceStatus.Issued; inv.IssuedTime = DateTime.Now;
        inv.LastModificationTime = DateTime.Now; inv.LastModifier = UserName;
        await db.SaveChangesAsync();
        await LogAsync("Invoice", inv.Id.ToString(), "Issue", new { Status = InvoiceStatus.Draft }, new { inv.Status, inv.IssuedTime });
        var carrier = await db.Carriers.FindAsync(inv.CarrierId);
        return ToDto(inv, carrier?.Name ?? "—");
    }

    public async Task<InvoiceDto> VoidAsync(Guid id)
    {
        await EnsurePermissionAsync(UserRole.Finance, UserRole.Admin);
        var inv = await db.Invoices.FindAsync(id)
            ?? throw new TmsBusinessException("FIN_404", "发票不存在", "请刷新后重试。");
        if (inv.Status == InvoiceStatus.Void)
            throw new TmsBusinessException("FIN_STATE_002", "发票已作废", "请勿重复作废。");
        var before = inv.Status;
        inv.Status = InvoiceStatus.Void;
        inv.LastModificationTime = DateTime.Now; inv.LastModifier = UserName;
        await db.SaveChangesAsync();
        await LogAsync("Invoice", inv.Id.ToString(), "Void", new { Status = before }, new { inv.Status });
        var carrier = await db.Carriers.FindAsync(inv.CarrierId);
        return ToDto(inv, carrier?.Name ?? "—");
    }

    /// <summary>FIN-04 推送总账：Mock 回执，成功记录一次；幂等键重复直接返回首次结果。</summary>
    public Task<LedgerSyncDto> SyncLedgerAsync(Guid invoiceId, string? idempotencyKey) =>
        IdempotentAsync("invoice.ledger.sync", idempotencyKey, async () =>
        {
            await EnsurePermissionAsync(UserRole.Finance, UserRole.Admin);
            var inv = await db.Invoices.FindAsync(invoiceId)
                ?? throw new TmsBusinessException("FIN_404", "发票不存在", "请刷新后重试。");
            if (inv.Status != InvoiceStatus.Issued)
                throw new TmsBusinessException("FIN_STATE_003", "仅已开具发票可推送总账", "请先开具发票。");
            var start = DateTime.UtcNow;
            var log = new LedgerSyncLog
            {
                InvoiceId = inv.Id, InvoiceNo = inv.InvoiceNo, Target = "finance-ledger",
                Status = LedgerSyncStatus.Success,
                Response = System.Text.Json.JsonSerializer.Serialize(new { ok = true, invoiceNo = inv.InvoiceNo, amount = inv.Amount, receivedAt = DateTime.Now }),
                IdempotencyKey = idempotencyKey, Creator = UserName
            };
            db.LedgerSyncLogs.Add(log);
            await db.SaveChangesAsync();
            log.DurationMs = (long)(DateTime.UtcNow - start).TotalMilliseconds + 1;
            await db.SaveChangesAsync();
            await LogAsync("LedgerSyncLog", log.Id.ToString(), "Sync", null, new { inv.InvoiceNo, log.Status });
            return ToDto(log);
        });

    public async Task<List<LedgerSyncDto>> SyncLogsAsync(Guid invoiceId) =>
        await db.LedgerSyncLogs.Where(l => l.InvoiceId == invoiceId).OrderBy(l => l.ExecutedTime)
            .Select(l => new LedgerSyncDto(l.Id, l.InvoiceId, l.InvoiceNo, l.Status, l.Response, l.DurationMs, l.ErrorMessage, l.ExecutedTime))
            .ToListAsync();

    private static InvoiceDto ToDto(Invoice i, string carrierName) =>
        new(i.Id, i.InvoiceNo, i.StatementId, i.CarrierId, carrierName, i.Amount, i.Status, i.IssuedTime);
    private static LedgerSyncDto ToDto(LedgerSyncLog l) =>
        new(l.Id, l.InvoiceId, l.InvoiceNo, l.Status, l.Response, l.DurationMs, l.ErrorMessage, l.ExecutedTime);
}
