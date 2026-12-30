using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Orders;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Contracts.Catalogue;
using IdealWeightNutrition.Domain.Cart;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Engagement;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Domain.Returns;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using IdealWeightNutrition.Infrastructure.Storage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Catalogue;

/// <summary>What the customer pages need from the API: CUS-22, CUS-23, CUS-28, CUS-35, CUS-43, CUS-44 and CUS-45.</summary>
[Trait("Category", "Database")]
public sealed class StorefrontDatabaseTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly IDistributedCache _cache = new MemoryDistributedCache(MsOptions.Create(new MemoryDistributedCacheOptions()));
    private readonly Clock _clock = new();

    public StorefrontDatabaseTests(LocalDbFixture fixture) => _fixture = fixture;

    // ---- CUS-35

    [Fact]
    public async Task Sorting_by_price_follows_the_price_on_the_card()
    {
        await using var db = _fixture.CreateContext();
        var tag = Tag();
        // The product row of a variable product keeps an old price that no customer sees.
        var variable = Product($"{tag} variable", price: 500, type: ProductType.Variable);
        variable.Variants.Add(new ProductVariant { Price = 40, StockQuantity = 3 });
        variable.Variants.Add(new ProductVariant { Price = 10, StockQuantity = 0 });
        variable.Variants.Add(new ProductVariant { Price = 5, StockQuantity = 9, IsDeleted = true });
        db.AddRange(variable, Product($"{tag} cheap", price: 20), Product($"{tag} dear", price: 60), Product($"{tag} twin", price: 20));
        await db.SaveChangesAsync();

        var up = await ListAsync(db, tag, "price_low");
        var down = await ListAsync(db, tag, "price_high");

        Assert.Equal(["cheap", "twin", "variable", "dear"], up.Select(p => p.Title.Split(' ')[1]));
        Assert.Equal(["dear", "variable", "cheap", "twin"], down.Select(p => p.Title.Split(' ')[1]));
        Assert.Equal(up.Select(p => p.Price).Order(), up.Select(p => p.Price));
    }

    // ---- CUS-43

    [Fact]
    public async Task A_stock_alert_is_for_the_option_that_is_sold_out()
    {
        await using var db = _fixture.CreateContext();
        var product = Product(Tag(), type: ProductType.Variable, stock: 4);
        product.Variants.Add(new ProductVariant { Price = 1, StockQuantity = 4 });
        product.Variants.Add(new ProductVariant { Price = 1, StockQuantity = 0 });
        var other = Product(Tag(), type: ProductType.Variable);
        other.Variants.Add(new ProductVariant { Price = 1, StockQuantity = 0 });
        db.AddRange(product, other);
        await db.SaveChangesAsync();
        var (inStock, soldOut) = (product.Variants.First(v => v.StockQuantity > 0).Id, product.Variants.First(v => v.StockQuantity == 0).Id);
        var alerts = new StockNotificationService(db, _clock, NoOp<IAdminNotificationService>.Create());

        await alerts.SubscribeAsync(product.Id, "a@example.test", null, soldOut, null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => alerts.SubscribeAsync(product.Id, "a@example.test", null, inStock, null));
        var wrong = await Assert.ThrowsAsync<InvalidOperationException>(
            () => alerts.SubscribeAsync(product.Id, "a@example.test", null, other.Variants.First().Id, null));

        Assert.Equal("Product option not found.", wrong.Message);
        Assert.Equal(soldOut, (await db.Set<StockNotification>().SingleAsync(n => n.ProductId == product.Id)).ProductVariantId);
    }

    [Fact]
    public async Task Someone_who_was_told_once_can_ask_again()
    {
        await using var db = _fixture.CreateContext();
        var product = Product(Tag(), stock: 0);
        db.Add(product);
        await db.SaveChangesAsync();
        var alerts = new StockNotificationService(db, _clock, NoOp<IAdminNotificationService>.Create());
        await alerts.SubscribeAsync(product.Id, "b@example.test", null, null, null);
        await db.Set<StockNotification>().Where(n => n.ProductId == product.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsNotified, true).SetProperty(n => n.NotifiedDate, _clock.Now));
        db.ChangeTracker.Clear();

        await alerts.SubscribeAsync(product.Id, "b@example.test", null, null, null);

        var row = await db.Set<StockNotification>().AsNoTracking().SingleAsync(n => n.ProductId == product.Id);
        Assert.Equal((true, false, null), (row.IsActive, row.IsNotified, row.NotifiedDate));
    }

    // ---- CUS-44

    [Fact]
    public async Task Notifications_open_a_page_their_reader_may_see()
    {
        await using var db = _fixture.CreateContext();
        var customer = new ApplicationUser { UserName = Tag(), Email = "c@example.test" };
        var admin = new ApplicationUser { UserName = Tag(), Email = "d@example.test" };
        var role = new IdentityRole("Admin") { NormalizedName = "ADMIN" };
        db.AddRange(customer, admin, role);
        db.Add(new IdentityUserRole<string> { UserId = admin.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
        using var users = new UserManager<ApplicationUser>(
            new UserStore<ApplicationUser>(db), MsOptions.Create(new IdentityOptions()), new PasswordHasher<ApplicationUser>(),
            [], [], new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!, NullLogger<UserManager<ApplicationUser>>.Instance);
        var service = new InAppNotificationService(
            db, users, _clock, MsOptions.Create(new AppUrlOptions { FrontendBaseUrl = "https://shop.test/" }),
            NoOp<INotificationRealtimePublisher>.Create());

        await service.NotifyUserAsync(customer.Id, "t", "m", "Order", orderId: 7);
        await service.NotifyUserAsync(customer.Id, "t", "m", "ReturnRequest", orderId: 7, relatedId: 3);
        await service.NotifyUserAsync(customer.Id, "t", "m", "Other");
        await service.NotifyAdminsAsync("t", "m", "Order", orderId: 7);

        Assert.Equal(
            ["https://shop.test/order/confirmation/7", "https://shop.test/returns/3", "https://shop.test/account"],
            await LinksAsync(customer.Id));
        Assert.Equal(["https://shop.test/admin/orders/7"], await LinksAsync(admin.Id));

        async Task<List<string>> LinksAsync(string user) =>
            await db.InAppNotifications.Where(n => n.UserId == user).OrderBy(n => n.Id).Select(n => n.Link).ToListAsync();
    }

    // ---- CUS-45

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Deleting_an_option_never_changes_what_is_in_a_cart(bool wholeOption)
    {
        await using var db = _fixture.CreateContext();
        var user = Tag();
        var product = Product(Tag(), price: 10, type: ProductType.Variable);
        db.Add(product);
        await db.SaveChangesAsync();
        var option = new ProductOption { ProductId = product.Id, Name = "Size", OptionValues = { new() { Value = "1 kg" }, new() { Value = "2 kg" } } };
        db.Add(option);
        await db.SaveChangesAsync();
        var (small, large) = (option.OptionValues.First(), option.OptionValues.Last());
        var smallVariant = Variant(small.Id, 30);
        var largeVariant = Variant(large.Id, 50);
        db.AddRange(smallVariant, largeVariant);
        await db.SaveChangesAsync();
        db.Add(new ShoppingCartLine { ApplicationUserId = user, ProductId = product.Id, ProductVariantId = largeVariant.Id, Count = 1 });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = new AdminProductVariantService(db, _clock, NoOp<IStockNotificationFulfillmentService>.Create(), null!);

        if (wholeOption)
            await service.DeleteOptionAsync(product.Id, option.Id);
        else
            await service.DeleteOptionValueAsync(product.Id, large.Id);

        db.ChangeTracker.Clear();
        var line = Assert.Single((await Cart(db).GetCartAsync(user, null)).Items);
        Assert.Equal((largeVariant.Id, false, 0), (line.ProductVariantId, line.InStock, line.MaxQuantity));

        ProductVariant Variant(int value, decimal price) => new()
        {
            ProductId = product.Id, Price = price, StockQuantity = 5,
            VariantOptionValues = { new ProductVariantOptionValue { ProductOptionValueId = value } }
        };
    }

    // ---- CUS-50

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_cart_line_names_the_option_that_was_chosen(bool signedIn)
    {
        await using var db = _fixture.CreateContext();
        var (plain, _) = await NamedProductsAsync(db);
        var combo = await ComboAsync(db, plain);
        var product = Product(Tag(), type: ProductType.Variable);
        db.Add(product);
        await db.SaveChangesAsync();
        var flavour = new ProductOption
        {
            ProductId = product.Id, Name = "Flavour", NameAr = "النكهة",
            OptionValues = { new() { Value = "Pistachio", ValueAr = "فستق" }, new() { Value = "Hazelnut" } }
        };
        db.Add(flavour);
        await db.SaveChangesAsync();
        var variants = flavour.OptionValues.Select(v => new ProductVariant
        {
            ProductId = product.Id, Price = 10, StockQuantity = 5, VariantOptionValues = { new ProductVariantOptionValue { ProductOptionValueId = v.Id } }
        }).ToList();
        db.AddRange(variants);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var cart = Cart(db);
        var user = signedIn ? Tag() : null;
        var guest = signedIn ? null : cart.CreateGuestCartId();

        foreach (var variant in variants)
            await cart.AddItemAsync(user, guest, new AddCartItemRequest { ProductId = product.Id, ProductVariantId = variant.Id });
        await cart.AddItemAsync(user, guest, new AddCartItemRequest { ProductId = plain.Id });
        await cart.AddItemAsync(user, guest, new AddCartItemRequest { ProductId = plain.Id, ComboOfferId = combo.Id });

        var items = (await cart.GetCartAsync(user, guest)).Items;
        Assert.Equal(
            [("Flavour: Pistachio", "النكهة: فستق"), ("Flavour: Hazelnut", "النكهة: Hazelnut"), (null, null), (null, null)],
            items.Select(i => (i.VariantName, i.VariantNameAr)));

        // Two lines of one product: the message has to say which one is short.
        await db.Set<ProductVariant>().Where(v => v.Id == variants[1].Id).ExecuteUpdateAsync(s => s.SetProperty(v => v.StockQuantity, 0));
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new InventoryService(
                db, _clock, NoOp<IAdminNotificationService>.Create(), NoOp<IStockNotificationFulfillmentService>.Create(),
                new OwnStockHolds(db, new GuestCartStore(_cache)), NullLogger<InventoryService>.Instance).EnsureStockAvailableAsync(items, []));
        Assert.Equal($"Only 0 item(s) of \"{product.Title} (Flavour: Hazelnut)\" are available.", refused.Message);
    }

    // ---- CUS-22

    [Fact]
    public async Task A_guest_combo_line_says_which_combo_it_is()
    {
        await using var db = _fixture.CreateContext();
        var (product, _) = await NamedProductsAsync(db);
        var combo = await ComboAsync(db, product);
        var cart = Cart(db);
        var guest = cart.CreateGuestCartId();

        await cart.AddItemAsync(null, guest, new AddCartItemRequest { ProductId = product.Id, ComboOfferId = combo.Id });

        Assert.Equal(combo.Id, Assert.Single((await cart.GetCartAsync(null, guest)).Items).ComboOfferId);
    }

    // ---- CUS-28 and CUS-23

    [Fact]
    public async Task Every_list_the_customer_reads_has_the_arabic_name_when_there_is_one()
    {
        await using var db = _fixture.CreateContext();
        var (named, plain) = await NamedProductsAsync(db);
        var combo = await ComboAsync(db, named, plain);
        combo.DescriptionAr = "وصف الباقة";
        var user = new ApplicationUser { UserName = Tag(), Email = "e@example.test" };
        var sale = new FlashSale
        {
            Name = "Sale", DescriptionAr = "وصف العرض",
            StartDate = _clock.Now.AddDays(-1), EndDate = _clock.Now.AddDays(1), IsActive = true,
            Items =
            {
                new FlashSaleItem { ProductId = named.Id, FlashSalePrice = 5, FlashSaleQuantity = 5, FlashSaleQuantityCreated = 5 },
                new FlashSaleItem { ProductId = plain.Id, FlashSalePrice = 5, FlashSaleQuantity = 5, FlashSaleQuantityCreated = 5 }
            }
        };
        db.AddRange(user, sale);
        await db.SaveChangesAsync();
        db.AddRange(
            new WishlistItem { ApplicationUserId = user.Id, ProductId = named.Id },
            new WishlistItem { ApplicationUserId = user.Id, ProductId = plain.Id });
        var order = new OrderHeader
        {
            ApplicationUserId = user.Id, Email = user.Email, Name = "n", OrderDate = _clock.Now, OrderStatus = OrderStatuses.Delivered,
            Details =
            {
                new OrderDetail { ProductId = named.Id, Count = 1, Price = 10 },
                new OrderDetail { ProductId = plain.Id, Count = 1, Price = 10 },
                new OrderDetail { ProductId = named.Id, Count = 1, Price = 15, ComboOfferId = combo.Id }
            }
        };
        db.Add(order);
        await db.SaveChangesAsync();
        db.Add(new ReturnRequest
        {
            OrderHeaderId = order.Id, ApplicationUserId = user.Id, Reason = "r", RequestDate = _clock.Now,
            Items = { new ReturnRequestItem { OrderDetailId = order.Details.First().Id, Quantity = 1, ReturnPrice = 10 } }
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var expected = new[] { "بروتين", null };

        Assert.Equal("علامة", Assert.Single(await ListAsync(db, named.Title, "newest")).BrandNameAr);
        Assert.Null(Assert.Single(await ListAsync(db, plain.Title, "newest")).BrandNameAr);

        var wishlist = await new WishlistService(db).GetWishlistAsync(user.Id);
        Assert.Equal(expected, new[] { named.Id, plain.Id }.Select(id => wishlist.Items.Single(i => i.ProductId == id).TitleAr));

        var flash = (await new FlashSaleService(db, _clock).GetActiveAsync(sale.Id))!;
        Assert.Equal(expected, new[] { named.Id, plain.Id }.Select(id => flash.Items.Single(i => i.ProductId == id).TitleAr));
        Assert.Equal("وصف العرض", flash.DescriptionAr);
        Assert.Equal("وصف العرض", (await new FlashSaleService(db, _clock).ListActiveAsync()).Single(s => s.Id == sale.Id).DescriptionAr);

        var offer = (await new ComboOfferService(db, _clock).GetActiveAsync(combo.Id))!;
        Assert.Equal(expected, new[] { named.Id, plain.Id }.Select(id => offer.Items.Single(i => i.ProductId == id).TitleAr));
        Assert.Equal("وصف الباقة", offer.DescriptionAr);
        Assert.Equal("وصف الباقة", (await new ComboOfferService(db, _clock).ListActiveAsync()).Single(c => c.Id == combo.Id).DescriptionAr);

        var tokens = new OrderAccessTokenService(new EphemeralDataProtectionProvider());
        var shown = (await new OrderService(
            db, null!, tokens, NoOp<IOrderNotificationService>.Create(), null!, NullLogger<OrderService>.Instance, _clock)
            .GetOrderAsync(order.Id, user.Id, null))!;
        Assert.Equal(
            [("بروتين", (int?)null), (null, null), ("بروتين", combo.Id)],
            shown.Items.OrderBy(i => i.OrderDetailId).Select(i => (i.TitleAr, i.ComboOfferId)));
        var contents = shown.Items.Single(i => i.ComboOfferId is not null).Contents!;
        Assert.Equal(expected, new[] { named.Id, plain.Id }.Select(id => contents.Single(i => i.ProductId == id).TitleAr));

        var returns = new ReturnService(
            db, _clock, null!, NoOp<IEmailService>.Create(), NoOp<IAdminNotificationService>.Create(), tokens, null!, null!,
            NullLogger<ReturnService>.Instance);
        var id = await db.ReturnRequests.Where(r => r.OrderHeaderId == order.Id).Select(r => r.Id).SingleAsync();
        Assert.Equal("بروتين", Assert.Single((await returns.GetReturnAsync(id, user.Id, null))!.Items).ProductTitleAr);
    }

    // ---- CUS-54

    [Fact]
    public async Task A_flash_sale_compares_with_what_the_options_cost()
    {
        await using var db = _fixture.CreateContext();
        // The product row of a variable product keeps an old price that no customer sees.
        var variable = Product(Tag(), price: 272, type: ProductType.Variable);
        var dear = new ProductVariant { Price = 320, StockQuantity = 3 };
        variable.Variants.Add(dear);
        variable.Variants.Add(new ProductVariant { Price = 300, StockQuantity = 3 });
        variable.Variants.Add(new ProductVariant { Price = 210, StockQuantity = 3, IsDeleted = true });
        var simple = Product(Tag(), price: 250);
        db.AddRange(variable, simple);
        await db.SaveChangesAsync();
        FlashSaleItem Item(int productId, int? variantId = null) => new()
        {
            ProductId = productId, ProductVariantId = variantId, FlashSalePrice = 200, FlashSaleQuantity = 5, FlashSaleQuantityCreated = 5
        };
        var sale = new FlashSale
        {
            Name = "Sale", StartDate = _clock.Now.AddDays(-1), EndDate = _clock.Now.AddDays(1), IsActive = true,
            Items = { Item(variable.Id), Item(variable.Id, dear.Id), Item(simple.Id) }
        };
        db.Add(sale);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var shown = (await new FlashSaleService(db, _clock).GetActiveAsync(sale.Id))!.Items;

        // All options: the cheapest one on sale. One option: its own price. No options: the product's price.
        Assert.Equal([(300m, 33.3m), (320m, 37.5m), (250m, 20m)], shown.OrderBy(i => i.Id).Select(i => (i.NormalPrice, i.DiscountPercent)));
    }

    // ---- helpers

    private static string Tag() => Guid.NewGuid().ToString("N");

    private static Product Product(string title, decimal price = 10, int stock = 10, ProductType type = ProductType.Simple) => new()
    {
        Title = title, Description = "", Price = price, ListPrice = price, StockQuantity = stock, ProductType = type,
        Category = new Category { Name = "c" }, Brand = new Brand { Name = "b" }
    };

    private static async Task<(Product Named, Product Plain)> NamedProductsAsync(AppDbContext db)
    {
        var named = Product(Tag());
        named.TitleAr = "بروتين";
        named.Brand!.NameAr = "علامة";
        var plain = Product(Tag());
        plain.TitleAr = " ";
        db.AddRange(named, plain);
        await db.SaveChangesAsync();
        return (named, plain);
    }

    private async Task<ComboOffer> ComboAsync(AppDbContext db, params Product[] products)
    {
        var combo = new ComboOffer
        {
            Name = "Pack", NameAr = "باقة", ComboPrice = 15, StartDate = _clock.Now.AddDays(-1), EndDate = _clock.Now.AddDays(1), IsActive = true,
            Items = products.Select(p => new ComboOfferItem { ProductId = p.Id, Quantity = 1 }).ToList()
        };
        db.Add(combo);
        await db.SaveChangesAsync();
        return combo;
    }

    // ---- CUS-61

    [Fact]
    public async Task An_info_picture_is_shown_apart_from_the_product_photos()
    {
        await using var db = _fixture.CreateContext();
        var product = Product(Tag());
        product.SlugEn = Tag();
        product.Images.Add(new ProductImage { ImageUrl = "facts.png", DisplayOrder = -1, ImageInfo = ProductImage.InfoMark });
        product.Images.Add(new ProductImage { ImageUrl = "photo.png", DisplayOrder = 0 });
        db.Add(product);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var shown = await new CatalogueService(db, _cache, MsOptions.Create(new CacheOptions())).GetProductBySlugAsync(product.SlugEn);

        Assert.Equal(["photo.png"], shown!.ImageUrls);
        Assert.Equal(["facts.png"], shown.InfoImageUrls);
    }

    [Fact]
    public async Task An_info_picture_never_becomes_the_main_photo()
    {
        await using var db = _fixture.CreateContext();
        var product = Product(Tag());
        product.ImageUrl = "";
        db.Add(product);
        await db.SaveChangesAsync();
        var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var storage = new ProductStoragePathResolver(null!, MsOptions.Create(new ProductStorageOptions { ProductsPath = folder }));
            var admin = new AdminProductService(db, storage, NoOp<IAdminProductVariantService>.Create(), NoOp<IStockNotificationFulfillmentService>.Create());
            byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8];

            // No label was typed: it is still an info picture.
            var facts = await admin.UploadProductInfoImageAsync(product.Id, new MemoryStream(png), "facts.png", " ");
            Assert.Equal(ProductImage.InfoMark, facts.ImageInfo);
            Assert.Equal("", product.ImageUrl);

            var photo = await admin.UploadProductImageAsync(product.Id, new MemoryStream(png), "photo.png");
            Assert.Equal(photo.ImageUrl, product.ImageUrl);
            await admin.DeleteProductImageAsync(product.Id, photo.Id);
            Assert.Equal("", product.ImageUrl);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task An_old_info_picture_that_becomes_a_photo_goes_last()
    {
        await using var db = _fixture.CreateContext();
        var product = Product(Tag());
        var facts = new ProductImage { ImageUrl = "facts.png", DisplayOrder = -1, ImageInfo = ProductImage.InfoMark };
        product.Images.Add(facts);
        product.Images.Add(new ProductImage { ImageUrl = "photo.png", DisplayOrder = 0 });
        db.Add(product);
        await db.SaveChangesAsync();
        var admin = new AdminProductService(db, null!, NoOp<IAdminProductVariantService>.Create(), NoOp<IStockNotificationFulfillmentService>.Create());

        await admin.UpdateProductInfoImageAsync(product.Id, facts.Id, null);

        Assert.Null(facts.ImageInfo);
        Assert.Equal(1, facts.DisplayOrder);
    }

    private async Task<IReadOnlyList<ProductListItemDto>> ListAsync(AppDbContext db, string search, string sort) =>
        (await new CatalogueService(db, _cache, MsOptions.Create(new CacheOptions()))
            .ListProductsAsync(new ProductQueryRequest { Search = search, SortBy = sort })).Items;

    private CartService Cart(AppDbContext db) => TestCarts.Create(db, _cache, _clock);

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now => new(2026, 12, 24, 12, 0, 0);
        public DateTime UtcNow => Now.AddHours(-4);
    }
}
