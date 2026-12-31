using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace IdealWeightNutrition.Application.Tests.Admin;

[Trait("Category", "Database")]
public sealed class AdminOffersAndSearchDatabaseTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly string _tag = Guid.NewGuid().ToString("N")[..8];

    public AdminOffersAndSearchDatabaseTests(LocalDbFixture fixture) => _fixture = fixture;

    [Theory]
    [InlineData("204", true)]
    [InlineData("204.5", true)]
    [InlineData("204.50", true)]
    [InlineData("205", false)]
    [InlineData("204.4", false)]
    public async Task Product_search_matches_the_price(string term, bool found)
    {
        await using var db = _fixture.CreateContext();
        var product = await AddProductAsync(db, price: 204.5m);

        var result = await Products(db).ListProductsAsync(pageSize: 100, search: term);

        Assert.Equal(found, result.Items.Any(p => p.Id == product.Id));
    }

    [Fact]
    public async Task Product_search_matches_the_name_and_the_number()
    {
        await using var db = _fixture.CreateContext();
        var product = await AddProductAsync(db);

        Assert.Equal(product.Id, Assert.Single((await Products(db).ListProductsAsync(search: _tag)).Items).Id);
        Assert.Contains((await Products(db).ListProductsAsync(search: $"{product.Id}")).Items, p => p.Id == product.Id);
    }

    [Theory]
    [InlineData("واي")]
    [InlineData("واى")]
    [InlineData("بروتين أبلايد واي")]
    [InlineData("whey applied")]
    [InlineData("رياضيه واي")]
    [InlineData("sports whey")]
    public async Task Product_search_accepts_other_spellings_and_word_orders(string words)
    {
        await using var db = _fixture.CreateContext();
        var product = await AddProductAsync(db);
        product.Title = $"Gold Whey {_tag}";
        product.TitleAr = $"بروتين جولد واى {_tag}";
        product.Category = new Category { Name = "Sports", NameAr = "رياضية", Description = "Test", DescriptionAr = "Test" };
        product.Brand = new Brand { Name = "Applied", NameAr = "ابلايد" };
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        Assert.Equal(product.Id, Assert.Single((await Products(db).ListProductsAsync(search: $"{_tag} {words}")).Items).Id);
        // Every word counts: the staff list has no close matches.
        Assert.Empty((await Products(db).ListProductsAsync(search: $"{_tag} {words} omega")).Items);
    }

    [Fact]
    public async Task Product_search_reads_Arabic_digits_and_finds_products_without_a_brand()
    {
        await using var db = _fixture.CreateContext();
        var product = await AddProductAsync(db, price: 7319.5m);

        Assert.Contains((await Products(db).ListProductsAsync(search: "٧٣١٩")).Items, p => p.Id == product.Id);
        Assert.Equal(product.Id, Assert.Single((await Products(db).ListProductsAsync(search: _tag.ToUpperInvariant())).Items).Id);
        Assert.Empty((await Products(db).ListProductsAsync(search: "-")).Items);
    }

    [Fact]
    public async Task Product_search_reads_whole_titles_punctuation_and_symbols()
    {
        await using var db = _fixture.CreateContext();
        var chocolate = await AddProductAsync(db);
        chocolate.Title = $"Applied Nutrition Critical Whey Protein Powder {_tag} 2kg Chocolate 50%";
        var vanilla = await AddProductAsync(db);
        vanilla.Title = $"Applied Nutrition Critical Whey Protein Powder {_tag} 2kg Vanilla";
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        async Task<List<int>> Find(string search) =>
            (await Products(db).ListProductsAsync(pageSize: 100, search: search)).Items.Select(p => p.Id).Order().ToList();

        Assert.Equal([chocolate.Id], await Find(chocolate.Title));
        Assert.Equal([vanilla.Id], await Find(vanilla.Title));
        Assert.Equal([chocolate.Id, vanilla.Id], await Find($"whey, ({_tag})"));
        var symbols = await Find("%");
        Assert.Contains(chocolate.Id, symbols);
        Assert.DoesNotContain(vanilla.Id, symbols);
        // A stretching line or a vowel mark alone is nothing to search for.
        Assert.Empty(await Find("\u0640"));
        Assert.Empty(await Find("\u064E"));
    }

    [Theory]
    [InlineData("1250", true)]
    [InlineData("1,250.75", true)]
    [InlineData("1251", false)]
    public async Task Order_search_matches_the_total(string term, bool found)
    {
        await using var db = _fixture.CreateContext();
        var order = await AddOrderAsync(db, 1250.75m);

        var result = await Orders(db).ListOrdersAsync(new AdminOrderQuery { Search = term, PageSize = 100 });

        Assert.Equal(found, result.Items.Any(o => o.Id == order.Id));
    }

    [Fact]
    public async Task Order_search_matches_the_customer_name()
    {
        await using var db = _fixture.CreateContext();
        var order = await AddOrderAsync(db, 99);

        var result = await Orders(db).ListOrdersAsync(new AdminOrderQuery { Search = _tag });

        Assert.Equal(order.Id, Assert.Single(result.Items).Id);
    }

    [Fact]
    public async Task A_product_removed_from_a_flash_sale_stays_removed_and_can_be_added_again()
    {
        await using var db = _fixture.CreateContext();
        var product = await AddProductAsync(db);
        var sale = new FlashSale
        {
            Name = _tag, NameAr = _tag, Description = "", DescriptionAr = "", ImageUrl = "",
            StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), IsActive = true, CreatedDate = DateTime.UtcNow
        };
        db.FlashSales.Add(sale);
        await db.SaveChangesAsync();
        var request = new AddAdminFlashSaleItemRequest { ProductId = product.Id, FlashSalePrice = 10, FlashSaleQuantity = 3 };

        var first = await FlashSales(db).AddItemAsync(sale.Id, request);
        await FlashSales(db).RemoveItemAsync(first.Id);
        Assert.Empty((await FlashSales(db).GetAsync(sale.Id))!.Items);

        var second = await FlashSales(db).AddItemAsync(sale.Id, request);
        Assert.Equal(second.Id, Assert.Single((await FlashSales(db).GetAsync(sale.Id))!.Items).Id);
    }

    [Fact]
    public async Task Changing_the_price_of_a_flash_sale_product_keeps_what_was_sold_meanwhile()
    {
        await using var db = _fixture.CreateContext();
        var product = await AddProductAsync(db);
        var sale = new FlashSale
        {
            Name = _tag, NameAr = _tag, Description = "", DescriptionAr = "", ImageUrl = "",
            StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), IsActive = true, CreatedDate = DateTime.UtcNow
        };
        db.FlashSales.Add(sale);
        await db.SaveChangesAsync();
        var item = await FlashSales(db).AddItemAsync(
            sale.Id, new AddAdminFlashSaleItemRequest { ProductId = product.Id, FlashSalePrice = 10, FlashSaleQuantity = 5 });
        await db.FlashSaleItems.Where(i => i.Id == item.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.FlashSaleQuantity, 2));

        await using var fresh = _fixture.CreateContext();
        var priced = await FlashSales(fresh).UpdateItemAsync(item.Id, new UpdateAdminFlashSaleItemRequest { FlashSalePrice = 8.5m });
        Assert.Equal((8.5m, 2, 5), (priced.FlashSalePrice, priced.FlashSaleQuantity, priced.FlashSaleQuantityCreated));

        var counted = await FlashSales(fresh).UpdateItemAsync(item.Id, new UpdateAdminFlashSaleItemRequest { FlashSaleQuantity = 6 });
        Assert.Equal((8.5m, 6, 9), (counted.FlashSalePrice, counted.FlashSaleQuantity, counted.FlashSaleQuantityCreated));

        foreach (var wrong in new[] { new UpdateAdminFlashSaleItemRequest { FlashSalePrice = 0 }, new() { FlashSaleQuantity = 0 } })
            await Assert.ThrowsAsync<InvalidOperationException>(() => FlashSales(fresh).UpdateItemAsync(item.Id, wrong));
    }

    [Fact]
    public async Task A_product_removed_from_a_combo_stays_removed()
    {
        await using var db = _fixture.CreateContext();
        var kept = await AddProductAsync(db);
        var removed = await AddProductAsync(db);
        var combo = await AddComboAsync(db);
        await Combos(db).AddItemAsync(combo.Id, Item(kept.Id, 1));
        var item = await Combos(db).AddItemAsync(combo.Id, Item(removed.Id, 1));

        await Combos(db).RemoveItemAsync(item.Id);

        Assert.Equal(kept.Id, Assert.Single((await Combos(db).GetAsync(combo.Id))!.Items).ProductId);
    }

    [Fact]
    public async Task Combo_list_shows_count_stock_and_saving()
    {
        await using var db = _fixture.CreateContext();
        var product = await AddProductAsync(db, stock: 4);
        var available = await AddComboAsync(db);
        await Combos(db).AddItemAsync(available.Id, Item(product.Id, 2));
        var scarce = await AddComboAsync(db);
        await Combos(db).AddItemAsync(scarce.Id, Item(product.Id, 5));

        await using var fresh = _fixture.CreateContext();
        var list = await Combos(fresh).ListAsync(includeDeleted: false);

        var row = list.Single(c => c.Id == available.Id);
        Assert.Equal(1, row.ItemCount);
        Assert.True(row.InStock);
        Assert.Equal(100, row.OriginalPrice);
        Assert.Equal(20, row.SavingsPercent);
        Assert.False(list.Single(c => c.Id == scarce.Id).InStock);
    }

    /// <summary>PAY-25: so that staff see when an offer is not cheaper.</summary>
    [Fact]
    public async Task Offers_show_what_their_products_cost_outside_the_offer()
    {
        await using var db = _fixture.CreateContext();
        var simple = await AddProductAsync(db, price: 50);
        var variable = await AddProductAsync(db, price: 99);
        variable.ProductType = ProductType.Variable;
        var small = new ProductVariant { ProductId = variable.Id, Price = 30, StockQuantity = 5 };
        var large = new ProductVariant { ProductId = variable.Id, Price = 45, StockQuantity = 5 };
        db.AddRange(small, large, new ProductVariant { ProductId = variable.Id, Price = 5, IsDeleted = true });
        var sale = new FlashSale { Name = _tag, StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), IsActive = true };
        db.FlashSales.Add(sale);
        await db.SaveChangesAsync();
        AddAdminFlashSaleItemRequest Sale(int product, int? variant = null) =>
            new() { ProductId = product, ProductVariantId = variant, FlashSalePrice = 60, FlashSaleQuantity = 1 };

        Assert.Equal(50, (await FlashSales(db).AddItemAsync(sale.Id, Sale(simple.Id))).NormalPrice);
        await FlashSales(db).AddItemAsync(sale.Id, Sale(variable.Id, large.Id));
        await FlashSales(db).AddItemAsync(sale.Id, Sale(variable.Id));
        // For all variants at once the cheapest one counts.
        Assert.Equal([50m, 45m, 30m], (await FlashSales(db).GetAsync(sale.Id))!.Items.Select(i => i.NormalPrice));

        var combo = await AddComboAsync(db);
        await Combos(db).AddItemAsync(combo.Id, Item(simple.Id, 2));
        await Combos(db).AddItemAsync(combo.Id, new AddAdminComboOfferItemRequest { ProductId = variable.Id, ProductVariantId = large.Id, Quantity = 1 });
        Assert.Equal([(50m, "Test"), (45m, "Test")], (await Combos(db).GetAsync(combo.Id))!.Items.Select(i => (i.NormalPrice ?? 0, i.ProductTitleAr)));
        await using var fresh = _fixture.CreateContext();
        Assert.Equal(145, (await Combos(fresh).ListAsync(includeDeleted: false)).Single(c => c.Id == combo.Id).NormalPrice);
    }

    // The live database refuses these deletes, which used to end in an unexpected error.

    [Theory]
    [InlineData("order", "Cannot delete a promo code that has been used.")]
    [InlineData("purchase", "Cannot delete a promo code that has been used.")]
    [InlineData("offer", "Cannot delete a promo code that belongs to a service offer.")]
    [InlineData(null, null)]
    public async Task A_promo_code_that_is_named_somewhere_is_not_deleted(string? by, string? reason)
    {
        await using var db = _fixture.CreateContext();
        // Not used: the order it was used for is cancelled, so its use was given back.
        var promo = new PromoCode { Code = $"{_tag}{by}", Description = "", EndDate = DateTime.UtcNow.AddDays(1) };
        db.PromoCodes.Add(promo);
        await db.SaveChangesAsync();
        if (by == "order")
            (await AddOrderAsync(db, 99)).PromoCodeId = promo.Id;
        if (by == "purchase")
            (await AddPurchaseAsync(db)).PromoCodeId = promo.Id;
        if (by == "offer")
            (await AddServiceOfferAsync(db)).PromoCodeId = promo.Id;
        await db.SaveChangesAsync();

        var refusal = await Record.ExceptionAsync(() => new AdminPromoCodeService(db, new Clock()).DeleteAsync(promo.Id));

        Assert.Equal(reason, refusal?.Message);
        Assert.Equal(reason is not null, await db.PromoCodes.AsNoTracking().AnyAsync(p => p.Id == promo.Id));
    }

    [Fact]
    public async Task A_service_offer_with_purchases_is_not_deleted()
    {
        await using var db = _fixture.CreateContext();
        var purchase = await AddPurchaseAsync(db);
        var offers = new AdminServiceOfferService(db, new Clock());

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => offers.DeleteAsync(purchase.ServiceOfferId!.Value));

        Assert.Equal("Cannot delete an offer that has purchases. Deactivate it instead.", refusal.Message);
        Assert.True(await db.ServiceOffers.AsNoTracking().AnyAsync(o => o.Id == purchase.ServiceOfferId));
    }

    private static async Task<ServicePurchase> AddPurchaseAsync(AppDbContext db)
    {
        var offer = await AddServiceOfferAsync(db);
        var purchase = new ServicePurchase
        {
            ServiceSubscriptionId = offer.ServiceSubscriptionId, ServiceOfferId = offer.Id,
            GuestName = "Guest", GuestEmail = "guest@example.test", GuestPhone = "0",
            TotalAmount = 90, DiscountAmount = 10, PaymentStatus = "Rejected", Status = "Cancelled", PurchaseDate = DateTime.UtcNow
        };
        db.ServicePurchases.Add(purchase);
        await db.SaveChangesAsync();
        return purchase;
    }

    private static async Task<ServiceOffer> AddServiceOfferAsync(AppDbContext db)
    {
        var offer = new ServiceOffer
        {
            ServiceSubscription = new ServiceSubscription { Title = "Plan", Price = 100 }, EndDate = DateTime.UtcNow.AddDays(1)
        };
        db.ServiceOffers.Add(offer);
        await db.SaveChangesAsync();
        return offer;
    }

    private static AddAdminComboOfferItemRequest Item(int productId, int quantity) =>
        new() { ProductId = productId, Quantity = quantity, IsRequired = true };

    private async Task<Product> AddProductAsync(AppDbContext db, decimal price = 50, int stock = 10)
    {
        var category = new Category { Name = "Test", NameAr = "Test", Description = "Test", DescriptionAr = "Test" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        var product = new Product
        {
            Title = $"Product {_tag}", TitleAr = "Test", Description = "Test", DescriptionAr = "Test",
            CategryId = category.Id, Price = price, ListPrice = price, StockQuantity = stock, CreatedDate = DateTime.UtcNow
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }

    private async Task<ComboOffer> AddComboAsync(AppDbContext db)
    {
        var combo = new ComboOffer
        {
            Name = _tag, NameAr = _tag, Description = "", DescriptionAr = "", ImageUrl = "", ComboPrice = 80,
            StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), IsActive = true
        };
        db.ComboOffers.Add(combo);
        await db.SaveChangesAsync();
        return combo;
    }

    private async Task<OrderHeader> AddOrderAsync(AppDbContext db, decimal total)
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var user = new ApplicationUser { UserName = email, Email = email, Name = "Test" };
        db.Users.Add(user);
        var order = new OrderHeader
        {
            ApplicationUserId = user.Id, Email = email, Name = $"Customer {_tag}", PhoneNumber = "0500000000",
            StreetAddress = "Test", City = "Dubai", State = "Dubai", PostalCode = "00000",
            OrderDate = DateTime.UtcNow, OrderTotal = total, OrderStatus = "Pending", PaymentStatus = "Pending"
        };
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();
        return order;
    }

    // The storage and image classes are only used by uploads, which these tests never call.
    private static AdminProductService Products(AppDbContext db) =>
        new(db, null!, NoOp<IAdminProductVariantService>.Create(), NoOp<IStockNotificationFulfillmentService>.Create());

    private static AdminFlashSaleService FlashSales(AppDbContext db) =>
        new(db, new Clock(), null!);

    private static AdminComboOfferService Combos(AppDbContext db) =>
        new(db, null!, new Clock());

    private static AdminOrderService Orders(AppDbContext db) =>
        // Searching uses the database only.
        new(db, null!, null!);

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now => DateTime.UtcNow;
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
