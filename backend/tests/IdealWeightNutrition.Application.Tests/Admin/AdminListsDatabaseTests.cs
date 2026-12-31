using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Contracts.Newsletter;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Contracts.Reviews;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Engagement;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace IdealWeightNutrition.Application.Tests.Admin;

/// <summary>Staff lists cover every row, forms keep what was typed, and hidden records come back.</summary>
[Trait("Category", "Database")]
public sealed class AdminListsDatabaseTests(LocalDbFixture fixture) : IClassFixture<LocalDbFixture>
{
    private readonly string _tag = Guid.NewGuid().ToString("N")[..8];

    [Fact]
    public async Task Users_are_paged_searched_and_split_into_staff_and_customers()
    {
        await using var db = fixture.CreateContext();
        var employee = await RoleAsync(db, Roles.Employee);
        var customer = await RoleAsync(db, Roles.Customer);
        for (var i = 0; i < 5; i++)
            await AddUserAsync(db, $"{(char)('e' - i)} {_tag}", i < 2 ? [customer] : []);
        await AddUserAsync(db, $"Staff {_tag}", [employee]);
        // Shops here too, but works in the back office.
        await AddUserAsync(db, $"Both {_tag}", [customer, employee]);

        var first = await Users(db).ListAsync(new AdminUserQuery { Group = "customers", Search = _tag, PageSize = 2 });
        var last = await Users(db).ListAsync(new AdminUserQuery { Group = "customers", Search = _tag, PageSize = 2, Page = 3 });
        var staff = await Users(db).ListAsync(new AdminUserQuery { Group = "staff", Search = _tag, Sort = "name", Dir = "desc" });

        Assert.Equal((5, 5, 2), (first.TotalCount, first.CustomerCount, first.StaffCount));
        Assert.Equal([$"a {_tag}", $"b {_tag}"], first.Items.Select(u => u.Name));
        Assert.Equal([$"e {_tag}"], last.Items.Select(u => u.Name));
        Assert.Equal([$"Staff {_tag}", $"Both {_tag}"], staff.Items.Select(u => u.Name));
    }

    [Fact]
    public async Task A_hidden_account_is_in_no_group_search_or_count()
    {
        await using var db = fixture.CreateContext();
        var admin = await RoleAsync(db, Roles.Admin);
        await AddUserAsync(db, $"Shown {_tag}", [admin]);
        var email = $"{Guid.NewGuid():N}@example.test";
        var hidden = new ApplicationUser
        {
            Id = AdminUserService.HiddenUserIds[0], UserName = email, Email = email, Name = $"Hidden {_tag}"
        };
        db.Users.Add(hidden);
        db.UserRoles.Add(new IdentityUserRole<string> { UserId = hidden.Id, RoleId = admin });
        await db.SaveChangesAsync();

        foreach (var group in new[] { null, "staff" })
        {
            var list = await Users(db).ListAsync(new AdminUserQuery { Group = group, Search = _tag });
            Assert.Equal([$"Shown {_tag}"], list.Items.Select(u => u.Name));
            Assert.Equal((1, 1, 0), (list.TotalCount, list.StaffCount, list.CustomerCount));
        }

        Assert.Equal(0, (await Users(db).ListAsync(new AdminUserQuery { Search = email })).TotalCount);
    }

    [Fact]
    public async Task Reviews_after_the_first_page_can_be_reached_and_searched()
    {
        await using var db = fixture.CreateContext();
        var user = await AddUserAsync(db, $"Reviewer {_tag}", []);
        for (var i = 1; i <= 5; i++)
            db.Reviews.Add(new Review
            {
                UserId = user.Id, Rating = i, Comment = $"Review {i} {_tag}",
                CreatedAt = new DateTime(2026, 1, i), IsApproved = i == 5
            });
        await db.SaveChangesAsync();
        var reviews = new ReviewService(db, new Clock(), Microsoft.Extensions.Options.Options.Create(new Infrastructure.Options.SiteSettingsOptions()));

        var page = await reviews.ListAdminReviewsAsync(new AdminReviewQuery { Status = "pending", Search = _tag, PageSize = 3, Page = 2 });
        var oldest = await reviews.ListAdminReviewsAsync(new AdminReviewQuery { Search = $"Reviewer {_tag}", Sort = "createdAt", Dir = "asc" });

        Assert.Equal(4, page.TotalCount);
        Assert.Equal(1, Assert.Single(page.Items).Rating);
        Assert.Equal([1, 2, 3, 4, 5], oldest.Items.Select(r => r.Rating));
    }

    [Fact]
    public async Task Newsletter_list_is_paged_and_sorted_over_all_rows()
    {
        await using var db = fixture.CreateContext();
        foreach (var name in new[] { "b", "c", "a" })
            db.NewsletterSubscriptions.Add(new NewsletterSubscription
            {
                Email = $"{name}{_tag}@example.test", SubscribedDate = DateTime.UtcNow, IsActive = name != "c"
            });
        await db.SaveChangesAsync();
        var newsletter = new NewsletterService(db, new Clock(), null!, new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider(),
            null!, null!, NullLogger<NewsletterService>.Instance);

        var second = await newsletter.ListSubscriptionsAsync(new AdminNewsletterQuery { Search = _tag, Sort = "email", Dir = "asc", PageSize = 1, Page = 2 });
        var active = await newsletter.ListSubscriptionsAsync(new AdminNewsletterQuery { Search = _tag, Status = "active" });

        Assert.Equal(3, second.TotalCount);
        Assert.Equal($"b{_tag}@example.test", Assert.Single(second.Items).Email);
        Assert.Equal(2, active.TotalCount);
    }

    [Fact]
    public async Task Products_and_orders_sort_over_all_pages()
    {
        await using var db = fixture.CreateContext();
        var few = await AddProductAsync(db, price: 30, stock: 1);
        var most = await AddProductAsync(db, price: 10, stock: 1, variantStocks: [40, 50]);
        await AddProductAsync(db, price: 20, stock: 60);

        async Task<int> FirstAsync(string sort, string dir) => Assert.Single(
            (await Products(db).ListProductsAsync(pageSize: 1, search: _tag, sort: sort, dir: dir)).Items).Id;
        Assert.Equal(most.Id, await FirstAsync("price", "asc"));
        Assert.Equal(few.Id, await FirstAsync("price", "desc"));
        Assert.Equal(few.Id, await FirstAsync("stockQuantity", "asc"));
        // A product with variants counts with the total of its variants.
        Assert.Equal(most.Id, await FirstAsync("stockQuantity", "desc"));

        foreach (var total in new[] { 20m, 90, 50 })
            await AddOrderAsync(db, total);
        var orders = new AdminOrderService(db, null!, null!);
        var highest = await orders.ListOrdersAsync(new AdminOrderQuery { Search = _tag, Sort = "orderTotal", Dir = "desc", PageSize = 2 });
        Assert.Equal([90, 50], highest.Items.Select(o => o.OrderTotal));
    }

    [Fact]
    public async Task Saving_a_product_saves_its_variants_in_the_same_step()
    {
        await using var db = fixture.CreateContext();
        var product = await AddProductAsync(db, variantStocks: [3, 4]);
        var variants = product.Variants.OrderBy(v => v.Id).ToList();
        var expiry = new DateTime(2027, 5, 1);

        await using var fresh = fixture.CreateContext();
        var saved = await Products(fresh).UpdateProductAsync(product.Id, Update(product, new UpdateAdminProductVariantRequest
        {
            Id = variants[0].Id, Price = 75, ListPrice = 90, StockQuantity = 8, ExpectedStockQuantity = 3,
            MinimumStockAlert = 2, Sku = " A-1 ", ExpiryDate = expiry
        }));

        var row = saved.Variants.Single(v => v.Id == variants[0].Id);
        Assert.Equal((75, 90, 8, 2, "A-1", expiry), (row.Price, row.ListPrice, row.StockQuantity, row.MinimumStockAlert, row.Sku, row.ExpiryDate));
        Assert.Equal(4, saved.Variants.Single(v => v.Id == variants[1].Id).StockQuantity);
        Assert.Equal(12, saved.StockQuantity);
    }

    [Fact]
    public async Task A_variant_that_changed_meanwhile_stops_the_whole_product_save()
    {
        await using var db = fixture.CreateContext();
        var product = await AddProductAsync(db, variantStocks: [3]);
        var variant = product.Variants.Single();
        UpdateAdminProductVariantRequest Row(int id, int? expected) =>
            new() { Id = id, Price = 75, StockQuantity = 8, ExpectedStockQuantity = expected };

        await using (var fresh = fixture.CreateContext())
            await Assert.ThrowsAsync<StockChangedException>(
                () => Products(fresh).UpdateProductAsync(product.Id, Update(product, Row(variant.Id, expected: 2))));
        await using (var fresh = fixture.CreateContext())
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => Products(fresh).UpdateProductAsync(product.Id, Update(product, Row(int.MaxValue, expected: 3))));

        await using var check = fixture.CreateContext();
        var after = await check.Products.Include(p => p.Variants).SingleAsync(p => p.Id == product.Id);
        Assert.Equal(product.Title, after.Title);
        Assert.Equal((50m, 3), (after.Variants.Single().Price, after.Variants.Single().StockQuantity));
    }

    [Theory]
    [InlineData("approved", "Approved")]
    [InlineData("Refunded", "Refunded")]
    [InlineData("", "Paid")]
    [InlineData("Paid", "Paid")]
    public async Task A_service_purchase_takes_a_payment_status_from_the_list_or_keeps_its_own(string wanted, string stored)
    {
        await using var db = fixture.CreateContext();
        var purchase = await AddPurchaseAsync(db, "Paid");

        await Purchases(db).UpdateAsync(purchase.Id, new UpdateAdminServicePurchaseRequest { PaymentStatus = wanted });

        Assert.Equal(stored, (await Purchases(db).GetAsync(purchase.Id))!.PaymentStatus);
    }

    [Fact]
    public async Task A_service_purchase_refuses_a_status_that_does_not_exist()
    {
        await using var db = fixture.CreateContext();
        var purchase = await AddPurchaseAsync(db, "Pending");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Purchases(db).UpdateAsync(
            purchase.Id, new UpdateAdminServicePurchaseRequest { PaymentStatus = "Aproved", AmountPaid = 10 }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Purchases(db).UpdateAsync(
            purchase.Id, new UpdateAdminServicePurchaseRequest { ServiceStatus = "Paused" }));

        await using var check = fixture.CreateContext();
        var after = await check.ServicePurchases.SingleAsync(p => p.Id == purchase.Id);
        Assert.Equal(("Pending", "Active", 0m), (after.PaymentStatus, after.Status, after.AmountPaid));
    }

    [Fact]
    public async Task Deleted_categories_brands_sales_and_combos_can_be_restored()
    {
        await using var db = fixture.CreateContext();
        var catalogue = new AdminCatalogueService(db, null!);
        var category = await catalogue.CreateCategoryAsync(new UpsertAdminCategoryRequest { Name = _tag, NameAr = _tag });
        var brand = await catalogue.CreateBrandAsync(new UpsertAdminBrandRequest { Name = _tag, NameAr = _tag });
        await catalogue.DeleteCategoryAsync(category.Id);
        await catalogue.DeleteBrandAsync(brand.Id);
        Assert.DoesNotContain(await catalogue.ListCategoriesAsync(false), c => c.Id == category.Id);
        await catalogue.RestoreCategoryAsync(category.Id);
        await catalogue.RestoreBrandAsync(brand.Id);
        Assert.Contains(await catalogue.ListCategoriesAsync(false), c => c.Id == category.Id);
        Assert.Contains(await catalogue.ListBrandsAsync(false), b => b.Id == brand.Id);

        var sales = new AdminFlashSaleService(db, new Clock(), null!);
        var sale = await sales.CreateAsync(new UpsertAdminFlashSaleRequest
        {
            Name = _tag, NameAr = _tag, StartDate = new Clock().Now.Date, EndDate = new Clock().Now.Date
        });
        Assert.Equal("live", sale.State);
        await sales.SoftDeleteAsync(sale.Id);
        await sales.RestoreAsync(sale.Id);
        // It comes back switched off, so nothing goes on sale by surprise.
        Assert.Equal((false, "off"), (await sales.GetAsync(sale.Id)) is { } back ? (back.IsDeleted, back.State) : default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => sales.RestoreAsync(sale.Id));

        var combos = new AdminComboOfferService(db, null!, new Clock());
        var combo = await combos.CreateAsync(new UpsertAdminComboOfferRequest
        {
            Name = _tag, NameAr = _tag, ComboPrice = 5, StartDate = new Clock().Now.Date.AddDays(1), EndDate = new Clock().Now.Date.AddDays(2)
        });
        Assert.Equal("scheduled", combo.State);
        await combos.SoftDeleteAsync(combo.Id);
        await combos.RestoreAsync(combo.Id);
        Assert.False((await combos.GetAsync(combo.Id))!.IsDeleted);
    }

    /// <summary>The live database refuses a brand, a combo or a combo line without this date.</summary>
    [Fact]
    public async Task New_rows_carry_the_date_they_were_made()
    {
        await using var db = fixture.CreateContext();
        var catalogue = new AdminCatalogueService(db, null!);
        var category = await catalogue.CreateCategoryAsync(new UpsertAdminCategoryRequest { Name = _tag, NameAr = _tag });
        var brand = await catalogue.CreateBrandAsync(new UpsertAdminBrandRequest { Name = _tag, NameAr = _tag });
        var product = await Products(db).CreateProductAsync(new CreateAdminProductRequest
        {
            Title = _tag, TitleAr = _tag, Description = _tag, DescriptionAr = _tag, CategoryId = category.Id, Price = 10
        });
        var combos = new AdminComboOfferService(db, null!, new Clock());
        var combo = await combos.CreateAsync(new UpsertAdminComboOfferRequest
        {
            Name = _tag, NameAr = _tag, ComboPrice = 5, StartDate = new Clock().Now.Date, EndDate = new Clock().Now.Date
        });
        await combos.AddItemAsync(combo.Id, new AddAdminComboOfferItemRequest { ProductId = product.Id, Quantity = 1 });

        var dates = await db.Database.SqlQuery<DateTime>($"""
            SELECT CreatedDate AS [Value] FROM Brands WHERE Id = {brand.Id}
            UNION ALL SELECT CreatedDate FROM Categries WHERE Id = {category.Id}
            UNION ALL SELECT CreatedDate FROM Products WHERE Id = {product.Id}
            UNION ALL SELECT CreatedDate FROM ComboOffers WHERE Id = {combo.Id}
            UNION ALL SELECT CreatedDate FROM ComboOfferItems WHERE ComboOfferId = {combo.Id}
            """).ToListAsync();

        Assert.Equal(5, dates.Count);
        Assert.All(dates, date => Assert.InRange(date, new Clock().Now.AddMinutes(-5), new Clock().Now));
    }

    [Fact]
    public async Task Dashboard_stock_numbers_match_the_lists_they_open()
    {
        await using var db = fixture.CreateContext();
        // Two low variants are still one product in the list.
        await AddProductAsync(db, variantStocks: [1, 2]);
        await AddProductAsync(db, stock: 1);
        await AddProductAsync(db, stock: 0);

        var dashboard = await new AdminDashboardService(db, new Clock()).GetDashboardAsync();

        Assert.Equal((await Products(db).ListProductsAsync(filter: "lowstock")).TotalCount, dashboard.LowStockProducts);
        Assert.Equal((await Products(db).ListProductsAsync(filter: "outofstock")).TotalCount, dashboard.OutOfStockProducts);
    }

    [Fact]
    public async Task Sale_items_name_the_chosen_variant()
    {
        await using var db = fixture.CreateContext();
        var product = await AddProductAsync(db, variantStocks: [5]);
        var variant = product.Variants.Single();
        variant.Sku = "SKU-7";
        await db.SaveChangesAsync();
        var sales = new AdminFlashSaleService(db, new Clock(), null!);
        var sale = await sales.CreateAsync(new UpsertAdminFlashSaleRequest
        {
            Name = _tag, NameAr = _tag, StartDate = new Clock().Now.Date, EndDate = new Clock().Now.Date
        });

        var added = await sales.AddItemAsync(sale.Id, new AddAdminFlashSaleItemRequest
        {
            ProductId = product.Id, ProductVariantId = variant.Id, FlashSalePrice = 10, FlashSaleQuantity = 2
        });

        Assert.Equal(("SKU-7", "Test"), (added.VariantName, added.ProductTitleAr));
        Assert.Equal("SKU-7", Assert.Single((await sales.GetAsync(sale.Id))!.Items).VariantName);
    }

    [Theory]
    [InlineData("واي", 2)]
    [InlineData("بروتين واى", 2)]
    [InlineData("واي أبلايد", 1)] // The service has no brand.
    [InlineData("رياضية واي", 0)] // A category does not name one product.
    [InlineData("omega", 0)]
    public async Task Reviews_and_stock_alerts_find_names_in_other_spellings_and_word_orders(string words, int found)
    {
        await using var db = fixture.CreateContext();
        var clock = new Clock();
        var product = await AddProductAsync(db);
        product.TitleAr = $"واى جولد بروتين {_tag}";
        product.Category!.NameAr = "رياضية";
        product.Brand = new Brand { Name = "Applied", NameAr = "ابلايد" };
        var purchase = await AddPurchaseAsync(db, "Paid");
        var service = await db.ServiceSubscriptions.SingleAsync(s => s.Id == purchase.ServiceSubscriptionId);
        service.TitleAr = $"واى بروتين {_tag}";
        var user = await AddUserAsync(db, "Reader", []);
        db.AddRange(
            new Review { UserId = user.Id, Rating = 5, Comment = "a", ProductId = product.Id, CreatedAt = clock.Now },
            new Review { UserId = user.Id, Rating = 4, Comment = "b", ServiceSubscriptionId = service.Id, CreatedAt = clock.Now },
            new StockNotification { Email = "a@example.test", ProductId = product.Id, IsActive = true, CreatedDate = clock.Now });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var reviews = await new ReviewService(db, clock, Microsoft.Extensions.Options.Options.Create(new Infrastructure.Options.SiteSettingsOptions()))
            .ListAdminReviewsAsync(new AdminReviewQuery { Status = "all", Search = $"{_tag} {words}" });
        var alerts = await new AdminStockNotificationService(db, clock).ListAsync(new AdminStockNotificationQuery { Search = $"{_tag} {words}" });

        Assert.Equal(found, reviews.TotalCount);
        Assert.Equal(Math.Min(found, 1), alerts.Items.Count);
    }

    [Theory]
    [InlineData("تغذيه", true)]
    [InlineData("أسبوعية خطه", true)]
    [InlineData("plan diet", true)]
    [InlineData("omega", false)]
    public async Task Service_purchases_find_service_names_in_other_spellings_and_word_orders(string words, bool found)
    {
        await using var db = fixture.CreateContext();
        var purchase = await AddPurchaseAsync(db, "Paid");
        var service = await db.ServiceSubscriptions.SingleAsync(s => s.Id == purchase.ServiceSubscriptionId);
        service.Title = $"Diet Plan {_tag}";
        service.TitleAr = $"خطة تغذية اسبوعيه {_tag}";
        // Another service without an Arabic name must neither match nor break the search.
        var other = await AddPurchaseAsync(db, "Paid");
        (await db.ServiceSubscriptions.SingleAsync(s => s.Id == other.ServiceSubscriptionId)).TitleAr = null;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var list = await Purchases(db).ListAsync(new AdminServicePurchaseQuery { Search = $"{_tag} {words}" });

        Assert.Equal(found ? [purchase.Id] : [], list.Items.Select(p => p.Id));
        Assert.Contains((await Purchases(db).ListAsync(new AdminServicePurchaseQuery { Search = $"{other.Id}" })).Items, p => p.Id == other.Id);
    }

    /// <summary>CUS-47: an Arabic screen has no name of its own to fall back on, so every list must send it.</summary>
    [Fact]
    public async Task Staff_lists_carry_the_arabic_names_and_find_them()
    {
        await using var db = fixture.CreateContext();
        var clock = new Clock();
        var arabic = $"اسم {_tag}";
        var product = await AddProductAsync(db);
        product.TitleAr = arabic;
        product.Category!.NameAr = $"فئة {_tag}";
        product.Brand = new Brand { Name = "Brand", NameAr = "علامة" };
        var purchase = await AddPurchaseAsync(db, "Paid");
        (await db.ServiceSubscriptions.SingleAsync(s => s.Id == purchase.ServiceSubscriptionId)).TitleAr = arabic;
        var user = await AddUserAsync(db, "Reader", []);
        db.AddRange(
            new Review { UserId = user.Id, Rating = 5, Comment = "a", ProductId = product.Id, CreatedAt = clock.Now },
            new Review { UserId = user.Id, Rating = 4, Comment = "b", ServiceSubscriptionId = purchase.ServiceSubscriptionId, CreatedAt = clock.Now },
            new StockNotification { Email = "a@example.test", ProductId = product.Id, IsActive = true, CreatedDate = clock.Now },
            new ServiceOffer
            {
                ServiceSubscriptionId = purchase.ServiceSubscriptionId, DiscountValue = 5, IsActive = true,
                StartDate = clock.Now, EndDate = clock.Now.AddDays(1), CreatedDate = clock.Now
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var listed = Assert.Single((await Products(db).ListProductsAsync(search: product.TitleAr)).Items);
        Assert.Equal((arabic, $"فئة {_tag}", "علامة"), (listed.TitleAr, listed.CategoryNameAr, listed.BrandNameAr));
        Assert.Single((await Products(db).ListProductsAsync(search: $"فئة {_tag}")).Items);
        var opened = (await Products(db).GetProductAsync(product.Id))!;
        Assert.Equal(($"فئة {_tag}", "علامة"), (opened.CategoryNameAr, opened.BrandNameAr));

        var search = new AdminReviewQuery { Status = "all", Search = arabic, Sort = "rating", Dir = "desc" };
        var reviews = (await new ReviewService(db, clock, Microsoft.Extensions.Options.Options.Create(new Infrastructure.Options.SiteSettingsOptions()))
            .ListAdminReviewsAsync(search)).Items;
        Assert.Equal([(arabic, null), (null, arabic)], reviews.Select(r => (r.ProductTitleAr, r.ServiceTitleAr)));

        var alerts = await new AdminStockNotificationService(db, clock).ListAsync(new AdminStockNotificationQuery { Search = arabic });
        Assert.Equal(arabic, Assert.Single(alerts.Items).ProductTitleAr);

        var purchases = await Purchases(db).ListAsync(new AdminServicePurchaseQuery { Search = arabic });
        Assert.Equal(arabic, Assert.Single(purchases.Items).ServiceTitleAr);
        Assert.Equal(arabic, (await Purchases(db).GetAsync(purchase.Id))!.ServiceTitleAr);

        var offers = new AdminServiceOfferService(db, clock);
        var offer = Assert.Single(await offers.ListAsync(purchase.ServiceSubscriptionId));
        Assert.Equal((arabic, arabic), (offer.ServiceTitleAr, (await offers.GetAsync(offer.Id))!.ServiceTitleAr));
    }

    [Fact]
    public async Task Products_sort_by_the_arabic_name_and_by_the_english_one_where_it_is_missing()
    {
        await using var db = fixture.CreateContext();
        foreach (var name in new[] { "ب", "", "أ" })
            (await AddProductAsync(db)).TitleAr = name;
        await db.SaveChangesAsync();

        var up = await Products(db).ListProductsAsync(search: _tag, sort: "titleAr", dir: "asc");
        var down = await Products(db).ListProductsAsync(search: _tag, sort: "titleAr", dir: "desc");

        Assert.Equal(["", "أ", "ب"], up.Items.Select(p => p.TitleAr));
        Assert.Equal(["ب", "أ", ""], down.Items.Select(p => p.TitleAr));
    }

    private static UpdateAdminProductRequest Update(Product product, UpdateAdminProductVariantRequest variant) => new()
    {
        Title = "Renamed", Price = product.Price, ListPrice = product.ListPrice, Slug = product.SlugEn, Variants = [variant]
    };

    private async Task<Product> AddProductAsync(AppDbContext db, decimal price = 50, int stock = 10, int[]? variantStocks = null)
    {
        var category = new Category { Name = "Test", NameAr = "Test", Description = "Test", DescriptionAr = "Test" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        var product = new Product
        {
            Title = $"Product {_tag}", TitleAr = "Test", Description = "Test", DescriptionAr = "Test",
            CategryId = category.Id, Price = price, ListPrice = price, StockQuantity = stock, CreatedDate = DateTime.UtcNow,
            MinimumStockAlert = 5, ProductType = variantStocks is null ? ProductType.Simple : ProductType.Variable
        };
        foreach (var count in variantStocks ?? [])
            product.Variants.Add(new ProductVariant { Price = 50, StockQuantity = count, MinimumStockAlert = 5 });
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }

    private async Task AddOrderAsync(AppDbContext db, decimal total)
    {
        var user = await AddUserAsync(db, "Test", []);
        db.OrderHeaders.Add(new OrderHeader
        {
            ApplicationUserId = user.Id, Email = user.Email, Name = $"Customer {_tag}", PhoneNumber = "0500000000",
            StreetAddress = "Test", City = "Dubai", State = "Dubai", PostalCode = "00000",
            OrderDate = DateTime.UtcNow, OrderTotal = total, OrderStatus = "Pending", PaymentStatus = "Pending"
        });
        await db.SaveChangesAsync();
    }

    private async Task<ServicePurchase> AddPurchaseAsync(AppDbContext db, string paymentStatus)
    {
        var service = new ServiceSubscription { Title = _tag, TitleAr = _tag, Description = "", DescriptionAr = "", IsActive = true };
        db.ServiceSubscriptions.Add(service);
        await db.SaveChangesAsync();
        var purchase = new ServicePurchase
        {
            ServiceSubscriptionId = service.Id, GuestEmail = $"{_tag}@example.test", GuestName = "Test",
            TotalAmount = 100, PaymentStatus = paymentStatus, PurchaseDate = DateTime.UtcNow
        };
        db.ServicePurchases.Add(purchase);
        await db.SaveChangesAsync();
        return purchase;
    }

    private static async Task<string> RoleAsync(AppDbContext db, string name)
    {
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Name == name);
        if (role is null)
        {
            role = new IdentityRole(name) { NormalizedName = name.ToUpperInvariant() };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
        }

        return role.Id;
    }

    private static async Task<ApplicationUser> AddUserAsync(AppDbContext db, string name, string[] roleIds)
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var user = new ApplicationUser { UserName = email, Email = email, Name = name };
        db.Users.Add(user);
        foreach (var roleId in roleIds)
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = user.Id, RoleId = roleId });
        await db.SaveChangesAsync();
        return user;
    }

    // Listing never touches the user manager.
    private static AdminUserService Users(AppDbContext db) => new(null!, db);

    private static AdminServicePurchaseService Purchases(AppDbContext db) => new(db, NoOp<IPromoCodeService>.Create());

    private static AdminProductService Products(AppDbContext db) =>
        new(db, null!, new AdminProductVariantService(db, new Clock(), NoOp<IStockNotificationFulfillmentService>.Create(), null!),
            NoOp<IStockNotificationFulfillmentService>.Create());

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now => Domain.Time.UaeDateTime.Now;
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
