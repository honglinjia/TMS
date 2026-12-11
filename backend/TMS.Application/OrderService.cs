using Microsoft.AspNetCore.Http;
using TMS.Application.Contracts;
using TMS.Domain;
using TMS.Domain.Shared;
using TMS.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace TMS.Application;

/// <summary>PRD 表 4-1 订单管理：ORD-01 ~ ORD-05</summary>
public class OrderService : TmsServiceBase
{
    public OrderService(TmsDbContext db, IHttpContextAccessor http) : base(db, http) { }

    private static string Fingerprint(CreateOrderInput i)
    {
        var raw = $"{i.CustomerName}|{i.GoodsName}|{i.Weight}|{i.Volume}|{i.PickupAddress}|{i.PickupWindowStart:yyyyMMddHHmm}|{i.PickupWindowEnd:yyyyMMddHHmm}|{i.DeliveryAddress}|{i.DeliveryWindowStart:yyyyMMddHHmm}|{i.DeliveryWindowEnd:yyyyMMddHHmm}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..16];
    }

    /// <summary>ORD-01 创建订单（手工/API 入口；Excel 批量导入由同一方法逐行调用）。</summary>
    public Task<TransportOrder> CreateAsync(CreateOrderInput input, string source = "web") =>
        IdempotentAsync("order.create", input.IdempotencyKey, async () =>
        {
            if (string.IsNullOrWhiteSpace(input.CustomerName) || string.IsNullOrWhiteSpace(input.GoodsName) ||
                string.IsNullOrWhiteSpace(input.PickupAddress) || string.IsNullOrWhiteSpace(input.DeliveryAddress))
                throw new TmsBusinessException("ORD_001", "客户、货物、提货地址与送达地址为必填项", "请补全必填字段后重新提交。");
            BizRules.CheckPositive(input.Weight, "重量");
            BizRules.CheckPositive(input.Volume, "体积");
            BizRules.CheckWindow(input.PickupWindowStart, input.PickupWindowEnd);
            BizRules.CheckWindow(input.DeliveryWindowStart, input.DeliveryWindowEnd);

            var fp = Fingerprint(input);
            if (await db.Orders.AnyAsync(o => o.Fingerprint == fp && o.Status != OrderStatus.Cancelled))
                throw new TmsBusinessException("ORD_DUP_001", "检测到重复订单（客户、货物、地址与时间窗一致）", "请确认是否已提交，如需新订单请修改货物或时间窗。");

            var order = new TransportOrder
            {
                OrderNo = NextNo("ORD", Guid.NewGuid()), CustomerName = input.CustomerName,
                GoodsName = input.GoodsName, Weight = BizRules.Weight(input.Weight), Volume = BizRules.Volume(input.Volume),
                PickupAddress = input.PickupAddress, PickupWindowStart = input.PickupWindowStart, PickupWindowEnd = input.PickupWindowEnd,
                DeliveryAddress = input.DeliveryAddress, DeliveryWindowStart = input.DeliveryWindowStart, DeliveryWindowEnd = input.DeliveryWindowEnd,
                VehicleType = input.VehicleType, ReferenceRate = BizRules.Amount(input.ReferenceRate),
                Status = OrderStatus.Draft, IdempotencyKey = input.IdempotencyKey, Fingerprint = fp,
                ExtRef = input.ExtRef, Creator = UserName, EstimatedFee = BizRules.Amount(input.ReferenceRate)
            };
            db.Orders.Add(order);
            await db.SaveChangesAsync();
            await LogAsync("Order", order.Id.ToString(), "Create", null, order, null);
            return order;
        });

    /// <summary>ORD-02 提交审核 + 审核通过/驳回（通过后进入运单池）。</summary>
    public async Task<TransportOrder> SubmitAsync(Guid id, string? idempotencyKey = null) =>
        await IdempotentAsync("order.submit", idempotencyKey, async () =>
        {
            var order = await db.Orders.FindAsync(id) ?? throw new TmsBusinessException("ORD_404", "订单不存在", "请刷新列表后重试。");
            StateMachine.EnsureOrder(order.Status, OrderStatus.PendingReview);
            var before = new { order.Status };
            order.Status = OrderStatus.PendingReview;
            await db.SaveChangesAsync();
            await LogAsync("Order", id.ToString(), "Submit", before, new { order.Status });
            return order;
        });

    public async Task<TransportOrder> ReviewAsync(Guid id, ReviewInput input) =>
        await IdempotentAsync("order.review", input.IdempotencyKey, async () =>
        {
            await EnsurePermissionAsync(UserRole.Customer, UserRole.Admin, UserRole.Dispatcher);
            var order = await db.Orders.FindAsync(id) ?? throw new TmsBusinessException("ORD_404", "订单不存在", "请刷新列表后重试。");
            if (!input.Approved)
            {
                if (order.Status == OrderStatus.PendingReview) { order.Status = OrderStatus.Draft; order.RejectReason = input.Reason; }
                else throw new TmsBusinessException("ORD_REVIEW_001", "仅待审核订单可驳回", "请刷新状态后再操作。");
            }
            else
            {
                StateMachine.EnsureOrder(order.Status, OrderStatus.Approved);
                order.Status = OrderStatus.Approved;
                order.Reviewer = UserName;
                order.ReviewTime = DateTime.Now;
            }
            var before = new { Status = order.Status };
            await db.SaveChangesAsync();
            await LogAsync("Order", id.ToString(), input.Approved ? "Approve" : "Reject", before, new { order.Status, order.Reviewer });
            await NotifyAsync("OrderReviewed", "dispatcher", "订单已审核", $"订单 {order.OrderNo} 已进入运单池。", order.Id);
            return order;
        });

    /// <summary>ORD-04 取消：仅待调度（已审核且未生成有效运单）可取消。</summary>
    public async Task<TransportOrder> CancelAsync(Guid id, CancelInput input)
    {
        var order = await db.Orders.FindAsync(id) ?? throw new TmsBusinessException("ORD_404", "订单不存在", "请刷新列表后重试。");
        var hasActiveWaybill = await db.Waybills.AnyAsync(w => w.OrderId == id && w.Status != WaybillStatus.Cancelled);
        if (hasActiveWaybill)
            throw new TmsBusinessException("ORD_CANCEL_001", "订单已派车，不能直接取消", "请先发起异常与改派流程，由调度确认后再处理。");
        StateMachine.EnsureOrder(order.Status, OrderStatus.Cancelled);
        var before = new { order.Status };
        order.Status = OrderStatus.Cancelled;
        order.ChangeReason = input.Reason;
        await db.SaveChangesAsync();
        await LogAsync("Order", id.ToString(), "Cancel", before, new { order.Status, input.Reason });
        return order;
    }

    /// <summary>ORD-05 查询与批量操作。</summary>
    public async Task<PagedResult<TransportOrder>> QueryAsync(OrderQuery q)
    {
        var query = await ScopedOrdersAsync();
        if (!string.IsNullOrWhiteSpace(q.Keyword))
            query = query.Where(o => o.OrderNo.Contains(q.Keyword) || o.CustomerName.Contains(q.Keyword) || o.GoodsName.Contains(q.Keyword));
        if (q.Status.HasValue) query = query.Where(o => o.Status == q.Status.Value);
        if (q.From.HasValue) query = query.Where(o => o.CreationTime >= q.From.Value);
        if (q.To.HasValue) query = query.Where(o => o.CreationTime <= q.To.Value);
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(o => o.CreationTime).Skip((q.Page - 1) * q.Size).Take(q.Size).ToListAsync();
        return new PagedResult<TransportOrder>(items, total, q.Page, q.Size);
    }

    public async Task<int> BatchReviewAsync(BatchIds input)
    {
        await EnsurePermissionAsync(UserRole.Customer, UserRole.Admin, UserRole.Dispatcher);
        if (!input.Confirm)
            throw new TmsBusinessException("ORD_BATCH_001", "批量操作需要二次确认", "请在界面勾选确认后重新提交。");
        var list = await db.Orders.Where(o => input.Ids.Contains(o.Id) && o.Status == OrderStatus.PendingReview).ToListAsync();
        foreach (var o in list)
        {
            o.Status = OrderStatus.Approved; o.Reviewer = UserName; o.ReviewTime = DateTime.Now;
            await LogAsync("Order", o.Id.ToString(), "BatchApprove", new { Status = OrderStatus.PendingReview }, new { o.Status });
        }
        await db.SaveChangesAsync();
        return list.Count;
    }

    public async Task<object> ExportAsync(OrderQuery q)
    {
        var result = await QueryAsync(new OrderQuery(q.Keyword, q.Status, q.From, q.To, 1, 10000));
        return new { count = result.Items.Count, fields = new[] { "订单号", "客户", "货物", "重量", "体积", "提货地址", "送达地址", "状态" },
            rows = result.Items.Select(o => new { o.OrderNo, o.CustomerName, o.GoodsName, o.Weight, o.Volume, o.PickupAddress, o.DeliveryAddress, o.Status }) };
    }
}
