using IdealWeightNutrition.Domain.Time;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace IdealWeightNutrition.Infrastructure.Persistence;

/// <summary>
/// The old site stores when each of these rows was made, and the database refuses a brand or combo without
/// that date. It is filled in here, so no service can forget it.
/// </summary>
internal sealed class CreationDate : ValueGenerator<DateTime>
{
    public override bool GeneratesTemporaryValues => false;

    public override DateTime Next(EntityEntry entry) => UaeDateTime.Now;
}

internal static class CreationDateExtensions
{
    public static void HasCreationDate<T>(this EntityTypeBuilder<T> builder) where T : class =>
        builder.Property<DateTime>("CreatedDate").HasValueGenerator<CreationDate>();
}
