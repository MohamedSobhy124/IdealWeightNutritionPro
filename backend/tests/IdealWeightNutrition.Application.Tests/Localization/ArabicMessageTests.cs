using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace IdealWeightNutrition.Application.Tests.Localization;

/// <summary>
/// The API answers in English, and the shop shows the Arabic from api-messages.ts. A sentence that is
/// missing there reaches Arabic readers in English, so these tests compare the two source files.
/// </summary>
public sealed class ArabicMessageTests
{
    private static readonly string Repository = FindRepository();

    /// <summary>Every text in these files is meant for people; elsewhere only the calls below are.</summary>
    private static readonly string[] AllTexts =
        ["OrderRules.cs", "ReturnEligibility.cs", "OrderGateway.cs", "OrderRefundService.cs", "AvailablePaymentMethods.cs"];

    private static readonly Regex Call = new(
        @"\b(?:InvalidOperationException|KeyNotFoundException|base|Invalid|Fail|Conflict|BadRequest|WithMessage|ThrowError|AddError|ActionResponse|Response|NotifyAdminsAsync|NotifyUserAsync)\(|\bMessage = ");

    /// <summary>For the log, the order history, developers or other programs; nobody meets them on a page.</summary>
    private static readonly string[] EnglishOnPurpose =
    [
        // Order history and notes to the gateway
        "Tamara payment was already captured.", "Tamara payment captured", "Cancelled with ", "Refund for order ",
        "No card payment was started at Geidea.", "This payment is no longer open at Tabby.", "This payment is no longer open at Tamara.",
        "Checked by staff: not sent.", "Amount: AED ",
        "Tamara cancels a payment only after it was authorised.",
        // Set-up mistakes and calls no page makes
        "a decimal column type", "is not configured.", "Geidea requires a public HTTPS callback URL.", "Invalid payload", "Unknown theme",
        "Query parameter 'total' is required.", "Invalid authorization header.", "appsettings.Production.local.json on the server",
        // The names of the fields: see the next test
        "7 is required."
    ];

    [Fact]
    public void Every_sentence_for_people_has_an_arabic_one()
    {
        var arabic = new ArabicTexts();
        var missing = SourceFiles()
            .Where(file => !file.IsGatewayHelper)
            .SelectMany(file => Sentences(file.Text, AllTexts.Contains(file.Name)).Select(text => (file.Name, Text: text)))
            .Where(s => !arabic.Has(s.Text) && !EnglishOnPurpose.Any(s.Text.Contains))
            .Select(s => $"{s.Name}: {s.Text}")
            .Distinct()
            .ToList();

        Assert.True(missing.Count == 0, "Add the Arabic to api-messages.ts:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void Every_field_of_a_form_has_an_arabic_name()
    {
        var arabic = new ArabicTexts();
        var checks = SourceFiles().Where(f => f.Name.EndsWith("Validators.cs", StringComparison.Ordinal)).Select(f => f.Text).ToList();
        var required = checks.SelectMany(t => Regex.Matches(t, @"\.Required\(""([^""]+)""\)")).Select(m => $"{m.Groups[1].Value} is required.");
        var limited = checks.SelectMany(t => Regex.Matches(t, @"\.(?:AtMost\(\w+, |Amount\(|Units\()""([^""]+)""\)")).Select(m => m.Groups[1].Value);

        Assert.Equal([], required.Where(text => !arabic.Has(text)).Distinct());
        Assert.Equal([], limited.Where(name => !arabic.Fields.Contains(name)).Distinct());
    }

    [Theory]
    [InlineData("throw new InvalidOperationException(a ? \"First one.\" : $\"Only {x:0.##} of \\\"{y}\\\" left.\");", "First one.|Only 7 of \"7\" left.")]
    [InlineData("_logger.LogWarning(\"Not for people.\"); Message = \"Saved now.\"", "Saved now.")]
    [InlineData("ThrowError(\"Too \" + \"long now.\"); // \"A note.\"", "Too long now.")]
    public void Sentences_are_found_in_the_code(string code, string expected) =>
        Assert.Equal(expected.Split('|'), Sentences(code, all: false));

    /// <summary>The texts of these calls that read like a sentence or a title. A value in a text becomes "7".</summary>
    private static IEnumerable<string> Sentences(string code, bool all)
    {
        code = Regex.Replace(code, @"(?m)//.*$", string.Empty);
        code = Regex.Replace(code, @"""\s*\+\s*\$?""", string.Empty);
        code = Regex.Replace(code, @"\bLog(?:Information|Warning|Error|Debug|Critical)\((?:[^;""]|""(?:[^""\\]|\\.)*"")*;", ";");
        var parts = all ? [code] : Call.Matches(code).Select(m => Arguments(code, m.Index + m.Length));

        return parts
            .SelectMany(part => Regex.Matches(part, @"(\$?)""((?:[^""\\\n]|\\.)*)"""))
            .Select(m => (m.Groups[1].Length > 0 ? Regex.Replace(m.Groups[2].Value, @"\{[^{}]*\}", "7") : m.Groups[2].Value).Replace("\\\"", "\""))
            .Where(text => Regex.IsMatch(text, @"^[""'A-Z0-9].* .*[a-z7)]\.$"));
    }

    /// <summary>From here to the bracket that closes the call, or to the end of the assignment.</summary>
    private static string Arguments(string code, int start)
    {
        var depth = 0;
        for (var i = start; i < code.Length; i++)
        {
            if (code[i] == '"')
            {
                while (++i < code.Length && code[i] != '"')
                    if (code[i] == '\\') i++;
            }
            else if (code[i] is '(' or '{' or '[')
            {
                depth++;
            }
            else if (code[i] == ';' || (code[i] is ')' or '}' or ']' && --depth < 0))
            {
                return code[start..i];
            }
        }

        return code[start..];
    }

    /// <summary>What the payment helpers say stays in English, behind an Arabic sentence of the shop.</summary>
    private static IEnumerable<(string Name, string Text, bool IsGatewayHelper)> SourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(Repository, "backend", "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !Regex.IsMatch(path, @"[\\/](bin|obj)[\\/]"))
            .Select(path => (Path.GetFileName(path), File.ReadAllText(path), path.Contains("IdealWeightNutrition.Utility")));

    private static string FindRepository([CallerFilePath] string here = "")
    {
        var folder = new DirectoryInfo(Path.GetDirectoryName(here)!);
        while (!Directory.Exists(Path.Combine(folder.FullName, "frontend")))
            folder = folder.Parent ?? throw new DirectoryNotFoundException("The frontend folder was not found.");
        return folder.FullName;
    }

    /// <summary>What api-messages.ts can say in Arabic.</summary>
    private sealed class ArabicTexts
    {
        private readonly string _file = File.ReadAllText(
            Path.Combine(Repository, "frontend", "src", "app", "core", "i18n", "api-messages.ts")).ReplaceLineEndings("\n");
        private readonly HashSet<string> _sentences;
        private readonly List<Regex> _patterns;

        public ArabicTexts()
        {
            _sentences = Keys("EXACT_AR");
            Fields = Keys("FIELDS_AR");
            _patterns = Regex.Matches(_file, @"pattern: /(.+)/([is]*),")
                .Select(m => new Regex(m.Groups[1].Value, m.Groups[2].Value.Contains('i') ? RegexOptions.IgnoreCase : RegexOptions.None))
                .ToList();
            Assert.True(_sentences.Count > 300 && Fields.Count > 20 && _patterns.Count > 40, "api-messages.ts could not be read.");
        }

        public HashSet<string> Fields { get; }

        public bool Has(string text) => _sentences.Contains(text) || _patterns.Any(p => p.IsMatch(text));

        private HashSet<string> Keys(string table)
        {
            var start = _file.IndexOf($"const {table}", StringComparison.Ordinal);
            var body = _file[start.._file.IndexOf("\n};", start, StringComparison.Ordinal)];
            return Regex.Matches(body, @"(?m)^  (?:'((?:[^'\\]|\\.)+)'|""([^""]+)""|(\w+)):")
                .Select(m => (m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value).Replace("\\'", "'"))
                .ToHashSet();
        }
    }
}
