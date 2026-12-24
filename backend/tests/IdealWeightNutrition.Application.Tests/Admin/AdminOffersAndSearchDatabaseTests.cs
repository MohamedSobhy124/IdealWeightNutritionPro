using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using IdealWeightNutrition.Utility;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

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
        var product = await AddProductAsync(db, price: 204.5);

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
    [InlineData("1250", true)]
    [InlineData("1,250.75", true)]
    [InlineData("1251", false)]
    public async Task Order_search_matches_the_total(string term, bool found)
    {
        await using var db = _fixture.CreateContext();
        var order = await AddOrderAsync(db, 1250.75);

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

    private static AddAdminComboOfferItemRequest Item(int productId, int quantity) =>
        new() { ProductId = productId, Quantity = quantity, IsRequired = true };

    private async Task<Product> AddProductAsync(AppDbContext db, double price = 50, int stock = 10)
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

    private async Task<OrderHeader> AddOrderAsync(AppDbContext db, double total)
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
        new(db, new Clock(), null!, NoOp<IEmailService>.Create());

    private static AdminComboOfferService Combos(AppDbContext db) =>
        new(db, null!, NoOp<IEmailService>.Create());

    private static AdminOrderService Orders(AppDbContext db) =>
        new(db, new Clock(), new Microsoft.AspNetCore.Http.HttpContextAccessor(),
            MsOptions.Create(new GeideaSettings()), MsOptions.Create(new TamaraSettings()), MsOptions.Create(new TappySettings()),
            NoOp<IPaymentService>.Create(), NoOp<IOrderNotificationService>.Create(), NoOp<IInventoryService>.Create(),
            NoOp<IPromoCodeService>.Create(), NullLogger<AdminOrderService>.Instance);

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now => DateTime.UtcNow;
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
