using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Storage;
using IdealWeightNutrition.Utility;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Application.Tests.Persistence;

/// <summary>
/// The other tests build their database from the code, so they cannot see a column that only the live database has.
/// </summary>
public sealed class LiveStructureTests
{
    // Every column that must be filled in and has no default, in the tables the API uses.
    // Taken from the structure of the live database on 28 December 2026. Change it together with the database.
    private const string Required = """
        AspNetRoleClaims: RoleId
        AspNetRoles: Id
        AspNetUserClaims: UserId
        AspNetUserLogins: LoginProvider ProviderKey UserId
        AspNetUserRoles: UserId RoleId
        AspNetUsers: Id EmailConfirmed PhoneNumberConfirmed TwoFactorEnabled LockoutEnabled AccessFailedCount
        AspNetUserTokens: UserId LoginProvider Name
        BlogPosts: Slug Title TitleAr Category CategoryAr Author AuthorAr PublishedDate ReadTime Excerpt ExcerptAr Content ContentAr IsDeleted CreatedDate
        Brands: Name NameAr IsDeleted CreatedDate
        Categries: Name Description
        Cities: Name Emirate DeliveryCharge IsActive DisplayOrder
        ComboOfferImages: ComboOfferId ImageUrl DisplayOrder
        ComboOfferItems: ComboOfferId ProductId Quantity DisplayOrder IsRequired IsDeleted CreatedDate
        ComboOffers: Name NameAr Description DescriptionAr ImageUrl ComboPrice StartDate EndDate IsActive MinimumQuantity DisplayOrder IsDeleted CreatedDate
        Companys: Name StreetAddress City State PostalCode PhoneNumber
        FlashSaleItems: FlashSaleId ProductId FlashSaleQuantity FlashSalePrice AddedDate
        FlashSales: Name Description StartDate EndDate IsActive CreatedDate
        NewsletterSubscriptions: Email SubscribedDate IsActive
        Notifications: Title Message Type IsRead CreatedAt Icon Link
        OrderAuditLogs: OrderHeaderId Action ActionDate IsDeleted CreatedDate
        orderDetails: OrderHeaderId ProductId Count Price
        orderHeaders: OrderDate ShippingDate OrderTotal PaymentDate PaymentDueDate PhoneNumber StreetAddress City State PostalCode Name
        ProductImages: ProductId ImageUrl DisplayOrder
        ProductOptions: ProductId Name DisplayOrder
        ProductOptionValues: ProductOptionId Value DisplayOrder
        Products: Title Description ListPrice Price
        ProductVariantOptionValues: ProductVariantId ProductOptionValueId
        ProductVariants: ProductId Price StockQuantity MinimumStockAlert
        PromoCodeExcludedComboOffers: PromoCodeId ComboOfferId
        PromoCodeExcludedProducts: PromoCodeId ProductId
        PromoCodeExcludedServiceSubscriptions: PromoCodeId ServiceSubscriptionId
        PromoCodes: Code Description DiscountType DiscountValue StartDate EndDate TimesUsed IsActive CreatedDate
        PromoCodeUsages: PromoCodeId UserId UsedDate OrderId
        RefreshTokens: Id UserId TokenHash ExpiresAt CreatedAt
        RemoteAreas: Name CityId DeliveryCharge IsActive DisplayOrder
        ReturnRequestItems: ReturnRequestId OrderDetailId Quantity ReturnPrice
        ReturnRequests: OrderHeaderId Reason Status RequestDate
        Reviews: UserId Rating Comment CreatedAt IsApproved IsVerifiedPurchase HelpfulCount
        ServiceImages: ServiceSubscriptionId ImageUrl DisplayOrder
        ServiceOffers: ServiceSubscriptionId DiscountType DiscountValue StartDate EndDate IsActive CreatedDate
        ServicePurchases: ServiceSubscriptionId AmountPaid TotalAmount PaymentStatus DiscountAmount PurchaseDate Status
        ServiceSubscriptions: Title Price ServiceType IsActive CreatedDate DisplayOrder
        ShoppingCarts: ProductId ApplicationUserId
        StockNotifications: ProductId Email IsNotified IsActive IsDeleted CreatedDate
        Wishlists: ProductId ApplicationUserId
        """;

    [Fact]
    public void The_api_knows_every_column_the_live_database_insists_on()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer().Options);
        var known = db.Model.GetRelationalModel().Tables
            .SelectMany(table => table.Columns.Select(column => $"{table.Name}.{column.Name}"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var unknown = Required.Split('\n', StringSplitOptions.TrimEntries)
            .Select(line => line.Split(": "))
            .SelectMany(line => line[1].Split(' ').Select(column => $"{line[0]}.{column}"))
            .Where(column => !known.Contains(column));

        Assert.Empty(unknown);
    }

    /// <summary>Products.SlugEn holds 100 characters, also with the number that makes a link unique.</summary>
    [Fact]
    public void A_second_product_with_the_same_long_name_gets_a_link_that_fits()
    {
        var first = UrlSlugHelper.GenerateSlug(new string('a', 150));
        var second = UrlSlugHelper.GenerateUniqueSlug(first, [first]);

        Assert.Equal((100, 100), (first.Length, second.Length));
        Assert.EndsWith("-1", second);
    }

    /// <summary>ProductImages.ImageInfo and ComboOfferImages.ImageInfo hold 500 characters.</summary>
    [Fact]
    public void A_picture_description_is_trimmed_and_has_a_limit()
    {
        Assert.Null(UploadedMedia.Description("  "));
        Assert.Equal("Label", UploadedMedia.Description(" Label "));
        Assert.Throws<InvalidOperationException>(() => UploadedMedia.Description(new string('d', 501)));
    }
}
