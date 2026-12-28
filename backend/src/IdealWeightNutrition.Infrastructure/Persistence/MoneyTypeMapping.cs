using System.Data;
using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;
using IdealWeightNutrition.Utility;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace IdealWeightNutrition.Infrastructure.Persistence;

/// <summary>
/// Reads an amount from a decimal column and also from the older float columns. That way this version
/// works both before and after backend/sql/2026-12-money-columns.sql has been run on the database.
/// </summary>
internal sealed class MoneyTypeMapping : DecimalTypeMapping
{
    private static readonly MethodInfo GetValue =
        typeof(DbDataReader).GetMethod(nameof(DbDataReader.GetValue), [typeof(int)])!;

    private static readonly MethodInfo Convert =
        typeof(MoneyTypeMapping).GetMethod(nameof(Read), BindingFlags.Public | BindingFlags.Static)!;

    private MoneyTypeMapping(string storeType, int precision, int scale)
        : base(storeType, System.Data.DbType.Decimal, precision, scale)
    {
    }

    private MoneyTypeMapping(RelationalTypeMappingParameters parameters) : base(parameters)
    {
    }

    /// <summary>For the end of OnModelCreating: every decimal property of the model is read this way.</summary>
    public static void Apply(ModelBuilder modelBuilder)
    {
        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetDeclaredProperties()))
        {
            if ((Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) != typeof(decimal))
                continue;

            var type = property.GetColumnType();
            var (precision, scale) = type switch
            {
                "decimal(18,2)" => (18, 2),
                "decimal(5,2)" => (5, 2),
                _ => throw new InvalidOperationException($"Give {property.DeclaringType.Name}.{property.Name} a decimal column type.")
            };
            property.SetTypeMapping(new MoneyTypeMapping(type, precision, scale));
        }
    }

    /// <summary>A sum of floats carries noise like 741.0999999999999, so those are rounded.</summary>
    public static decimal Read(object value) =>
        value is double number ? Prices.Round((decimal)number) : (decimal)value;

    public override MethodInfo GetDataReaderMethod() => GetValue;

    public override Expression CustomizeDataReaderExpression(Expression expression) =>
        Expression.Call(Convert, expression);

    protected override RelationalTypeMapping Clone(RelationalTypeMappingParameters parameters) =>
        new MoneyTypeMapping(parameters);

    protected override void ConfigureParameter(DbParameter parameter)
    {
        base.ConfigureParameter(parameter);
        if (Precision is { } precision)
            parameter.Precision = (byte)precision;
        if (Scale is { } scale)
            parameter.Scale = (byte)scale;
    }
}
