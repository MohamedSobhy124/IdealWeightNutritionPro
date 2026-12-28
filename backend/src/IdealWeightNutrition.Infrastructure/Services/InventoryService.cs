using System.Linq.Expressions;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class InventoryService : IInventoryService
{
    private readonly AppDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly IAdminNotificationService _adminNotifications;
    private readonly IStockNotificationFulfillmentService _stockFulfillment;
    private readonly OwnStockHolds _ownHolds;
    private readonly ILogger<InventoryService> _logger;

    // What changed since the last alerts; sent after the transaction that changed it.
    private readonly HashSet<StockKey> _lowered = [];
    private readonly HashSet<StockKey> _raised = [];
    private readonly HashSet<int> _shortOrders = [];

    public InventoryService(
        AppDbContext db,
        IDateTimeProvider clock,
        IAdminNotificationService adminNotifications,
        IStockNotificationFulfillmentService stockFulfillment,
        OwnStockHolds ownHolds,
        ILogger<InventoryService> logger)
    {
        _db = db;
        _clock = clock;
        _adminNotifications = adminNotifications;
        _stockFulfillment = stockFulfillment;
        _ownHolds = ownHolds;
        _logger = logger;
    }

    public async Task EnsureStockAvailableAsync(
        IReadOnlyList<CartItemDto> items,
        IReadOnlyList<int> ownOrderIds,
        CancellationToken cancellationToken = default)
    {
        if (items.Count == 0)
            return;

        var flashIds = items
            .Where(i => i.FlashSaleItemId is > 0)
            .Select(i => i.FlashSaleItemId!.Value)
            .Distinct()
            .ToList();

        var flashItems = flashIds.Count == 0
            ? new Dictionary<int, FlashSaleItem>()
            : await _db.FlashSaleItems
                .AsNoTracking()
                .Include(f => f.FlashSale)
                .Where(f => flashIds.Contains(f.Id) && !f.IsDeleted)
                .ToDictionaryAsync(f => f.Id, cancellationToken);

        var now = _clock.Now;

        var comboIds = items
            .Where(i => i.ComboOfferId is > 0)
            .Select(i => i.ComboOfferId!.Value)
            .Distinct()
            .ToList();

        var combos = comboIds.Count == 0
            ? new Dictionary<int, ComboOffer>()
            : await _db.ComboOffers
                .AsNoTracking()
                .Include(c => c.Items.Where(i => !i.IsDeleted))
                .Where(c => comboIds.Contains(c.Id) && !c.IsDeleted && c.IsActive)
                .ToDictionaryAsync(c => c.Id, cancellationToken);

        var productIds = items
            .Select(i => i.ProductId)
            .Concat(combos.Values.SelectMany(c => c.Items.Select(i => i.ProductId)))
            .Distinct()
            .ToList();
        var products = await _db.Products
            .AsNoTracking()
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
            .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var held = await _ownHolds.LoadAsync(ownOrderIds, cancellationToken);
        OwnStockHolds.AddTo(products.Values, held);

        // What is left after the lines before it: two lines can share one count.
        var left = flashItems.Values.ToDictionary(
            f => new StockKey(StockKind.FlashSale, f.Id),
            f => f.FlashSaleQuantity + held.GetValueOrDefault(new StockKey(StockKind.FlashSale, f.Id)));
        foreach (var product in products.Values)
        {
            left[new StockKey(StockKind.Product, product.Id)] = product.StockQuantity;
            foreach (var variant in product.Variants)
                left[new StockKey(StockKind.Variant, variant.Id)] = variant.StockQuantity;
        }

        int Available(IReadOnlyList<StockPart> parts, Func<StockPart, bool> which) => parts
            .Where(p => p.Required && which(p))
            .Select(p => Math.Max(0, left.GetValueOrDefault(p.Key)) / p.PerUnit)
            .DefaultIfEmpty(0)
            .Min();

        void Use(IReadOnlyList<StockPart> parts, int quantity)
        {
            foreach (var part in parts)
                left[part.Key] = left.GetValueOrDefault(part.Key) - (part.PerUnit * quantity);
        }

        foreach (var item in items)
        {
            if (item.ComboOfferId is > 0)
            {
                if (!combos.TryGetValue(item.ComboOfferId.Value, out var combo))
                    throw new InvalidOperationException($"\"{item.Title}\" combo offer is no longer available.");

                if (now < combo.StartDate || now > combo.EndDate)
                    throw new InvalidOperationException($"\"{item.Title}\" combo offer has ended.");

                var comboParts = StockParts.Of(item.ProductId, null, null, combo);
                var combosLeft = Available(comboParts, _ => true);
                if (combosLeft == 0)
                    throw new InvalidOperationException($"\"{item.Title}\" is out of stock.");
                if (item.Quantity > combosLeft)
                {
                    throw new InvalidOperationException(
                        $"Only {combosLeft} combo(s) of \"{item.Title}\" are available.");
                }

                Use(comboParts, item.Quantity);
                continue;
            }

            var name = OrderLineNames.WithVariant(item.Title, item.VariantName);
            if (!products.TryGetValue(item.ProductId, out var product))
                throw new InvalidOperationException($"\"{name}\" is no longer available.");

            var variantId = item.ProductVariantId;
            if (variantId is > 0)
            {
                if (product.Variants.All(v => v.Id != variantId))
                    throw new InvalidOperationException($"\"{name}\" variant is no longer available.");
            }
            else if (product.ProductType == ProductType.Variable)
            {
                variantId = ResolveDefaultVariantId(product)
                    ?? throw new InvalidOperationException($"\"{name}\" is out of stock.");
            }

            var parts = StockParts.Of(product.Id, variantId, item.FlashSaleItemId, null);

            if (item.FlashSaleItemId is > 0)
            {
                if (!flashItems.TryGetValue(item.FlashSaleItemId.Value, out var flashItem))
                    throw new InvalidOperationException($"\"{name}\" flash sale offer is no longer available.");

                var sale = flashItem.FlashSale;
                if (sale is null || sale.IsDeleted || !sale.IsActive || now < sale.StartDate || now > sale.EndDate)
                    throw new InvalidOperationException($"\"{name}\" flash sale has ended.");

                var atFlashPrice = Available(parts, p => p.Key.Kind == StockKind.FlashSale);
                if (item.Quantity > atFlashPrice)
                {
                    throw new InvalidOperationException(
                        $"Only {atFlashPrice} item(s) of \"{name}\" are available at the flash sale price.");
                }
            }

            // For a variant its own count decides, never the product's.
            var available = Available(parts, p => p.Key.Kind != StockKind.FlashSale);
            if (item.Quantity > available)
                throw new InvalidOperationException($"Only {available} item(s) of \"{name}\" are available.");

            Use(parts, item.Quantity);
        }
    }

    public Task ReserveStockForOrderAsync(
        int orderId,
        IReadOnlyList<OrderDetail> orderLines,
        IReadOnlyList<int> ownOrderIds,
        CancellationToken cancellationToken = default) =>
        InTransactionAsync(async () =>
        {
            var lines = await _db.ToStockLinesAsync(orderLines, cancellationToken);
            var wanted = lines.SelectMany(l => l.Parts).Select(p => p.Key).ToHashSet();

            var freed = new Dictionary<StockKey, int>();
            foreach (var ownOrderId in ownOrderIds.Where(id => id != orderId).Order())
            {
                var held = await _db.LoadStockLinesAsync(d => d.OrderHeaderId == ownOrderId, cancellationToken);
                if (!held.SelectMany(l => l.Parts).Any(p => wanted.Contains(p.Key)))
                    continue;

                // A payment that was confirmed a moment ago keeps its stock.
                var handedOver = await _db.OrderHeaders
                    .Where(o => o.Id == ownOrderId && o.StockTaken == true && o.PaymentStatus == PaymentStatuses.Pending)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.StockTaken, false), cancellationToken);
                if (handedOver > 0)
                    AddUnits(freed, held.Select(l => (l, l.Count)));
            }

            await _db.OrderHeaders
                .Where(o => o.Id == orderId)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.StockTaken, true), cancellationToken);
            await TakeAsync(lines.Select(l => (l, l.Count)).ToList(), mustBeAvailable: true, freed, cancellationToken);
        }, cancellationToken);

    public async Task<bool> DeductStockForOrderAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var isShort = false;
        await InTransactionAsync(async () =>
        {
            var claimed = await _db.OrderHeaders
                .Where(o => o.Id == orderId && o.StockTaken != true)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.StockTaken, true), cancellationToken);
            if (claimed == 0)
                return;

            var lines = await _db.LoadStockLinesAsync(d => d.OrderHeaderId == orderId, cancellationToken);
            var missing = await TakeAsync(
                lines.Select(l => (l, l.Count)).ToList(), mustBeAvailable: false, freed: null, cancellationToken);

            foreach (var (detailId, units) in missing)
            {
                await _db.OrderDetails
                    .Where(d => d.Id == detailId)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.StockShort, units), cancellationToken);
            }

            isShort = missing.Count > 0;
            if (isShort)
                _shortOrders.Add(orderId);
        }, cancellationToken);
        return isShort;
    }

    public async Task AdjustStockForLineAsync(int orderDetailId, int difference, CancellationToken cancellationToken = default)
    {
        if (difference == 0)
            return;

        await InTransactionAsync(async () =>
        {
            var line = (await _db.LoadStockLinesAsync(d => d.Id == orderDetailId, cancellationToken)).Single();
            if (difference > 0)
            {
                await TakeAsync([(line, difference)], mustBeAvailable: true, freed: null, cancellationToken);
                return;
            }

            // Units that were never taken cannot come back.
            var neverTaken = Math.Min(line.Short, -difference);
            if (neverTaken > 0)
            {
                await _db.OrderDetails
                    .Where(d => d.Id == orderDetailId)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.StockShort, d => d.StockShort - neverTaken), cancellationToken);
            }

            await GiveBackAsync([(line, -difference - neverTaken)], cancellationToken);
        }, cancellationToken);
    }

    public async Task RestoreStockForReturnAsync(int returnRequestId, CancellationToken cancellationToken = default)
    {
        var items = await _db.ReturnRequestItems.AsNoTracking()
            .Where(i => i.ReturnRequestId == returnRequestId)
            .Select(i => new { i.OrderDetailId, i.Quantity })
            .ToListAsync(cancellationToken);
        if (items.Count == 0)
            return;

        var detailIds = items.Select(i => i.OrderDetailId).ToList();
        await InTransactionAsync(async () =>
        {
            var lines = await _db.LoadStockLinesAsync(d => detailIds.Contains(d.Id), cancellationToken);
            await GiveBackAsync(
                lines.Select(l => (l, items.Where(i => i.OrderDetailId == l.DetailId).Sum(i => i.Quantity))).ToList(),
                cancellationToken);
        }, cancellationToken);
    }

    public Task<bool> ReleaseReservedStockAsync(int orderId, CancellationToken cancellationToken = default) =>
        GiveOrderBackAsync(orderId, o => o.StockTaken == true, cancellationToken);

    public Task<bool> RestoreStockForOrderAsync(int orderId, CancellationToken cancellationToken = default) =>
        GiveOrderBackAsync(orderId, o => o.StockTaken != false, cancellationToken);

    private async Task<bool> GiveOrderBackAsync(
        int orderId,
        Expression<Func<OrderHeader, bool>> holdsStock,
        CancellationToken cancellationToken)
    {
        var given = false;
        await InTransactionAsync(async () =>
        {
            given = await _db.OrderHeaders
                .Where(o => o.Id == orderId)
                .Where(holdsStock)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.StockTaken, false), cancellationToken) > 0;
            if (!given)
                return;

            var lines = await _db.LoadStockLinesAsync(d => d.OrderHeaderId == orderId, cancellationToken);

            // Goods that came back through a completed return are already in stock.
            var returned = await _db.ReturnRequestItems.AsNoTracking()
                .Where(i => i.ReturnRequest!.OrderHeaderId == orderId && i.ReturnRequest.Status == ReturnStatuses.Completed)
                .GroupBy(i => i.OrderDetailId)
                .Select(g => new { g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToDictionaryAsync(g => g.Key, g => g.Quantity, cancellationToken);

            foreach (var line in lines.Where(l => l.Short > 0))
            {
                await _db.OrderDetails
                    .Where(d => d.Id == line.DetailId)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.StockShort, 0), cancellationToken);
            }

            // Last, like everywhere: nothing else is read or waited for once stock is locked.
            await GiveBackAsync(
                lines.Select(l => (l, l.Count - l.Short - returned.GetValueOrDefault(l.DetailId))).ToList(),
                cancellationToken);
        }, cancellationToken);
        return given;
    }

    public async Task SendStockAlertsAsync(CancellationToken cancellationToken = default)
    {
        var lowered = _lowered.ToList();
        var raised = _raised.ToList();
        var shortOrders = _shortOrders.ToList();
        _lowered.Clear();
        _raised.Clear();
        _shortOrders.Clear();

        // The stock change is done; a failing email must not look like a failed order.
        try
        {
            foreach (var orderId in shortOrders)
                await _adminNotifications.NotifyStockShortageAsync(orderId, cancellationToken);

            // Tell admins right away when an order pushes stock to or below the alert level.
            foreach (var key in lowered)
            {
                if (key.Kind == StockKind.Variant)
                    await _adminNotifications.CheckVariantStockLevelsAsync(key.Id, cancellationToken);
                else if (key.Kind == StockKind.Product)
                    await _adminNotifications.CheckProductStockLevelsAsync(key.Id, cancellationToken);
            }

            // Covers the variants too: every variant line also moves its product's count.
            foreach (var key in raised.Where(k => k.Kind == StockKind.Product))
                await _stockFulfillment.ProcessProductRestockedAsync(key.Id, null, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Stock alerts could not be sent.");
        }
    }

    /// <summary>
    /// Locks the counts, decides line by line what is available, and writes the new counts. Returns
    /// the units each line is missing (always none when everything must be available).
    /// </summary>
    private async Task<Dictionary<int, int>> TakeAsync(
        IReadOnlyList<(OrderStockLine Line, int Units)> lines,
        bool mustBeAvailable,
        IReadOnlyDictionary<StockKey, int>? freed,
        CancellationToken cancellationToken)
    {
        var keys = lines
            .SelectMany(l => l.Line.Parts)
            .Select(p => p.Key)
            .Concat(freed?.Keys ?? [])
            .Distinct()
            .OrderBy(k => k.Kind)
            .ThenBy(k => k.Id)
            .ToList();

        var before = new Dictionary<StockKey, int>();
        foreach (var key in keys)
        {
            if (await ReadLockedAsync(key, cancellationToken) is { } count)
                before[key] = count;
        }

        var left = before.ToDictionary(c => c.Key, c => c.Value + (freed?.GetValueOrDefault(c.Key) ?? 0));
        var missing = new Dictionary<int, int>();

        foreach (var (line, units) in lines)
        {
            // A late payment is not limited by the flash sale's allowance, only by real goods.
            var available = line.Parts
                .Where(p => p.Required && (mustBeAvailable || (p.Key.Kind != StockKind.FlashSale && left.ContainsKey(p.Key))))
                .Select(p => Math.Max(0, left.GetValueOrDefault(p.Key)) / p.PerUnit)
                .Append(int.MaxValue)
                .Min();
            if (mustBeAvailable && available < units)
                throw await NotEnoughAsync(line, available, cancellationToken);

            var taken = Math.Min(units, available);
            if (taken < units)
                missing[line.DetailId] = units - taken;

            foreach (var part in line.Parts.Where(p => left.ContainsKey(p.Key)))
                left[part.Key] = Math.Max(0, left[part.Key] - (part.PerUnit * taken));
        }

        foreach (var key in keys.Where(before.ContainsKey))
            await ChangeAsync(key, left[key] - before[key], cancellationToken);

        return missing;
    }

    private async Task GiveBackAsync(
        IReadOnlyList<(OrderStockLine Line, int Units)> lines,
        CancellationToken cancellationToken)
    {
        var total = new Dictionary<StockKey, int>();
        AddUnits(total, lines);
        foreach (var (key, units) in total.OrderBy(t => t.Key.Kind).ThenBy(t => t.Key.Id))
            await ChangeAsync(key, units, cancellationToken);
    }

    private static void AddUnits(Dictionary<StockKey, int> total, IEnumerable<(OrderStockLine Line, int Units)> lines)
    {
        foreach (var (line, units) in lines.Where(l => l.Units > 0))
        {
            foreach (var part in line.Parts)
                total[part.Key] = total.GetValueOrDefault(part.Key) + (part.PerUnit * units);
        }
    }

    private async Task<int?> ReadLockedAsync(StockKey key, CancellationToken cancellationToken)
    {
        var query = key.Kind switch
        {
            StockKind.FlashSale => _db.Database.SqlQuery<int>(
                $"SELECT [FlashSaleQuantity] AS [Value] FROM [FlashSaleItems] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {key.Id}"),
            StockKind.Product => _db.Database.SqlQuery<int>(
                $"SELECT [StockQuantity] AS [Value] FROM [Products] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {key.Id}"),
            _ => _db.Database.SqlQuery<int>(
                $"SELECT [StockQuantity] AS [Value] FROM [ProductVariants] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {key.Id}")
        };
        var rows = await query.ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>One database statement per count: no count read earlier is ever written back.</summary>
    private async Task ChangeAsync(StockKey key, int change, CancellationToken cancellationToken)
    {
        if (change == 0)
            return;

        await (key.Kind switch
        {
            StockKind.FlashSale => _db.FlashSaleItems
                .Where(f => f.Id == key.Id)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(f => f.FlashSaleQuantity, f => f.FlashSaleQuantity + change), cancellationToken),
            StockKind.Product => _db.Products
                .Where(p => p.Id == key.Id)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(p => p.StockQuantity, p => p.StockQuantity + change), cancellationToken),
            _ => _db.Set<ProductVariant>()
                .Where(v => v.Id == key.Id)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(v => v.StockQuantity, v => v.StockQuantity + change), cancellationToken)
        });

        (change < 0 ? _lowered : _raised).Add(key);
    }

    private async Task<InvalidOperationException> NotEnoughAsync(
        OrderStockLine line,
        int available,
        CancellationToken cancellationToken)
    {
        var title = line.ComboOfferId is > 0
            ? await _db.ComboOffers.Where(c => c.Id == line.ComboOfferId).Select(c => c.Name).FirstOrDefaultAsync(cancellationToken)
            : await _db.Products.Where(p => p.Id == line.ProductId).Select(p => p.Title).FirstOrDefaultAsync(cancellationToken);
        if (line.ComboOfferId is not > 0
            && await _db.OrderDetails.Where(d => d.Id == line.DetailId).Select(d => d.ProductVariantId).FirstOrDefaultAsync(cancellationToken)
                is > 0 and var variantId)
        {
            var names = await OrderLineNames.LoadVariantNamesAsync(_db, [variantId], cancellationToken);
            title = OrderLineNames.WithVariant(title ?? string.Empty, names.GetValueOrDefault(variantId).En);
        }

        return new InvalidOperationException(
            line.ComboOfferId is > 0
                ? $"Only {available} combo(s) of \"{title}\" are available."
                : $"Only {available} item(s) of \"{title}\" are available.");
    }

    private async Task InTransactionAsync(Func<Task> work, CancellationToken cancellationToken)
    {
        if (_db.Database.CurrentTransaction is not null)
        {
            await work();
            return;
        }

        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await work();
            await transaction.CommitAsync(cancellationToken);
        }

        await SendStockAlertsAsync(cancellationToken);
    }

    private static int? ResolveDefaultVariantId(Product product)
    {
        if (product.ProductType != ProductType.Variable)
            return null;

        var inStock = product.Variants
            .Where(v => !v.IsDeleted && v.StockQuantity > 0)
            .ToList();

        return inStock.Count == 0 ? null : inStock.MinBy(v => v.Price)!.Id;
    }
}
