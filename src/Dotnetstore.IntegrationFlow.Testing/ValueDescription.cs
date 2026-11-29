using System.Collections;
using System.Globalization;

namespace Dotnetstore.IntegrationFlow.Testing;

/// <summary>Describes an observed value in a failure message.</summary>
internal static class ValueDescription
{
    private const int ItemLimit = 10;
    private const int LengthLimit = 500;

    public static string Describe(object? value)
    {
        try
        {
            return value switch
            {
                null => "null",
                string text => Shorten($"\"{text}\""),
                IEnumerable items when IsCollection(items) => Shorten(DescribeItems(items)),

                // Reading it again could run a query, or find a single-use sequence already empty.
                IEnumerable => "a sequence, which is not read again to describe it",
                _ => Shorten(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null"),
            };
        }
#pragma warning disable CA1031 // The assertion failure must be reported, even for a disposed value.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            return $"not describable ({exception.GetType().Name})";
        }
    }

    private static bool IsCollection(IEnumerable items) =>
        items is ICollection
        || items.GetType().GetInterfaces().Any(type =>
            type.IsGenericType
            && type.GetGenericTypeDefinition() is var definition
            && (definition == typeof(ICollection<>) || definition == typeof(IReadOnlyCollection<>)));

    // Not enumerated further than needed: a collection may be long.
    private static string DescribeItems(IEnumerable items)
    {
        var shown = items.Cast<object?>().Take(ItemLimit + 1).ToList();
        var text = string.Join(", ", shown.Take(ItemLimit).Select(item => Convert.ToString(item, CultureInfo.InvariantCulture) ?? "null"));

        return shown.Count > ItemLimit ? $"[{text}, ...]" : $"[{text}]";
    }

    private static string Shorten(string text) =>
        text.Length <= LengthLimit ? text : string.Concat(text.AsSpan(0, LengthLimit), "...");
}
