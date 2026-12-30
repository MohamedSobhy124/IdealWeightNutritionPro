using System.Linq.Expressions;
using System.Text;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// Product search that accepts the usual Arabic spellings (واي and واى) and words in any order.
/// The shopper's words and the titles go through the same <see cref="Replacements"/>, the titles
/// inside the query, so nothing extra is stored.
/// </summary>
internal static class ProductSearch
{
    /// <summary>Enough for a whole pasted title; the words after it are what tells two flavours apart.</summary>
    private const int MostWords = 16;

    /// <summary>Each of these costs a query, so close matches look at fewer words.</summary>
    private const int MostCloseWords = 6;

    /// <summary>Punctuation around a word ("whey, 2kg"). The same list is in search-text.ts.</summary>
    private static readonly char[] Punctuation = [.. ",.;:!?\"'()[]{}<>«»“”‘’،؛؟-–—/|"];

    /// <summary>Shorter words ("kg", "d") are in too many titles to count as a close match.</summary>
    private const int ShortestCloseWord = 3;

    private static readonly (string From, string To)[] Replacements = BuildReplacements();

    private static readonly Expression<Func<Product, string>> SearchText = Compared<Product>(p =>
        p.Title + " " + p.TitleAr + " " + p.Brand!.Name + " " + p.Brand!.NameAr);

    /// <summary>Staff also find products by their category.</summary>
    private static readonly Expression<Func<Product, string>> StaffSearchText = Compared<Product>(p =>
        p.Title + " " + p.TitleAr + " " + p.Brand!.Name + " " + p.Brand!.NameAr + " " + p.Category!.Name + " " + p.Category!.NameAr);

    private static readonly Expression<Func<ServiceSubscription, string>> ServiceSearchText = Compared<ServiceSubscription>(s =>
        s.Title + " " + s.TitleAr);

    /// <summary>
    /// The different words of a search in their compared form. A search of symbols only ("%") is one word;
    /// a search of vowel marks or stretching lines only has none.
    /// </summary>
    internal static List<string> Words(string search)
    {
        var text = Normalize(search).Trim();
        var words = text
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.Trim(Punctuation))
            .Where(word => word.Any(char.IsLetterOrDigit))
            .Distinct(StringComparer.Ordinal)
            .Take(MostWords)
            .ToList();
        return words.Count > 0 || text.Length == 0 ? words : [text];
    }

    internal static string Normalize(string text) =>
        Replacements.Aggregate(
            text.Normalize(NormalizationForm.FormC).ToLowerInvariant(),
            (current, r) => current.Replace(r.From, r.To, StringComparison.Ordinal));

    /// <summary>For the staff list: products with every word in their name, brand or category, and no close matches.</summary>
    internal static IQueryable<Product> ForStaff(IQueryable<Product> products, string search) =>
        WithEveryWord(products, search, StaffSearchText);

    /// <summary>For lists about products (reviews, stock alerts): every word in the name or brand.</summary>
    internal static IQueryable<Product> ByName(IQueryable<Product> products, string search) =>
        WithEveryWord(products, search, SearchText);

    internal static IQueryable<ServiceSubscription> ByName(IQueryable<ServiceSubscription> services, string search) =>
        WithEveryWord(services, search, ServiceSearchText);

    private static IQueryable<T> WithEveryWord<T>(IQueryable<T> rows, string search, Expression<Func<T, string>> text)
    {
        var words = Words(search);
        return words.Count == 0
            ? rows.Where(_ => false)
            : words.Aggregate(rows, (query, word) => query.Where(Has(word, text)));
    }

    /// <summary>
    /// Products with every word. When the shop has none, products with at least one longer word;
    /// <c>Closest</c> then holds those words, rarest first, and is null otherwise.
    /// </summary>
    internal static async Task<(IQueryable<Product> Products, List<string>? Closest)> ApplyAsync(
        IQueryable<Product> products,
        string search,
        CancellationToken cancellationToken)
    {
        var words = Words(search);
        if (words.Count == 0)
            return (products.Where(_ => false), null);

        var all = words.Aggregate(products, (query, word) => query.Where(Has(word)));
        var longer = words.Where(word => word.Length >= ShortestCloseWord).Take(MostCloseWords).ToList();
        if (words.Count == 1 || longer.Count == 0 || await all.AnyAsync(cancellationToken))
            return (all, null);

        var found = new List<(string Word, int Count)>();
        foreach (var word in longer)
        {
            var count = await products.CountAsync(Has(word), cancellationToken);
            if (count > 0) found.Add((word, count));
        }
        if (found.Count == 0)
            return (all, null);

        var closest = found.OrderBy(f => f.Count).Select(f => f.Word).ToList();
        var any = closest.Select(word => Has(word).Body).Aggregate(Expression.OrElse);
        return (products.Where(Expression.Lambda<Func<Product, bool>>(any, SearchText.Parameters)), closest);
    }

    /// <summary>Most words first, then the products with the rarest word.</summary>
    internal static IOrderedQueryable<Product> OrderByCloseness(IQueryable<Product> products, List<string> closest)
    {
        var score = closest
            .Select(word => (Expression)Expression.Condition(Has(word).Body, Expression.Constant(1), Expression.Constant(0)))
            .Aggregate(Expression.Add);
        var ordered = products.OrderByDescending(Expression.Lambda<Func<Product, int>>(score, SearchText.Parameters));
        return closest.Aggregate(ordered, (query, word) => query.ThenByDescending(Has(word)));
    }

    private static Expression<Func<Product, bool>> Has(string word) => Has(word, SearchText);

    private static Expression<Func<T, bool>> Has<T>(string word, Expression<Func<T, string>> text)
    {
        // Read from a closure, so the word is a query parameter and never part of the SQL text.
        Expression<Func<string>> value = () => word;
        var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
        return Expression.Lambda<Func<T, bool>>(
            Expression.Call(text.Body, contains, value.Body), text.Parameters);
    }

    /// <summary>
    /// The names in their compared form. The binary collation compares letter by letter,
    /// whatever the collation of the database.
    /// </summary>
    private static Expression<Func<T, string>> Compared<T>(Expression<Func<T, string>> names)
    {
        Expression<Func<string, string>> lower = text => EF.Functions.Collate(text, "Latin1_General_BIN2").ToLower();
        var start = ReplacingExpressionVisitor.Replace(lower.Parameters[0], names.Body, lower.Body);
        var replace = typeof(string).GetMethod(nameof(string.Replace), [typeof(string), typeof(string)])!;
        var body = Replacements.Aggregate(
            start,
            (current, r) => Expression.Call(current, replace, Expression.Constant(r.From), Expression.Constant(r.To)));
        return Expression.Lambda<Func<T, string>>(body, names.Parameters);
    }

    private static (string, string)[] BuildReplacements()
    {
        var list = new List<(string, string)>
        {
            ("أ", "ا"), ("إ", "ا"), ("آ", "ا"), ("ٱ", "ا"),
            ("ى", "ي"), ("ئ", "ي"), ("ؤ", "و"), ("ة", "ه"),
            ("\u0640", ""), // stretching line
            ("\u0670", ""), // small alef
        };
        // Vowel marks, and the hamza and madda written as separate marks.
        for (var mark = '\u064B'; mark <= '\u0655'; mark++)
            list.Add((mark.ToString(), ""));
        for (var digit = 0; digit <= 9; digit++)
            list.Add((((char)('\u0660' + digit)).ToString(), digit.ToString()));
        return [.. list];
    }
}
