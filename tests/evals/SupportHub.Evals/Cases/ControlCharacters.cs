using System.Collections;
using System.Globalization;
using System.Reflection;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace SupportHub.Evals.Cases;

/// <summary>
/// Finds control characters other than tab and line breaks in every string of a case (EVL-010). They are invisible in
/// an editor and usually a mistake - e.g. a double-quoted YAML <c>"\b"</c> is a backspace, not a regex word boundary,
/// so the pattern silently never matches.
/// </summary>
internal static class ControlCharacters
{
    private static readonly string[] RegexFields = ["answer_matches", "answer_not_matches"];

    /// <returns>One problem per string field that holds such a character, named by its YAML path.</returns>
    public static IEnumerable<string> Find(EvalCase evalCase) => Find(evalCase, "");

    private static IEnumerable<string> Find(object? value, string path)
    {
        switch (value)
        {
            case null:
                yield break;
            case string text:
                // An index, not FirstOrDefault: the default char is U+0000, itself a forbidden character.
                if (Array.FindIndex(text.ToCharArray(), IsForbidden) is var index and >= 0)
                {
                    var found = text[index];
                    var hint = RegexFields.Any(f => path.Contains(f, StringComparison.Ordinal))
                        ? @"; write a regex word boundary as \b inside single quotes ('\bfee\b') - in double quotes YAML reads \b as a backspace"
                        : "";
                    yield return $"{path} contains the control character U+{((int)found).ToString("X4", CultureInfo.InvariantCulture)}{hint}";
                }
                yield break;
            case IList list:
                for (var i = 0; i < list.Count; i++)
                {
                    foreach (var problem in Find(list[i], $"{path}[{i}]"))
                    {
                        yield return problem;
                    }
                }
                yield break;
        }

        var type = value.GetType();
        if (type.Namespace != typeof(EvalCase).Namespace)
        {
            yield break;
        }
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => p.GetIndexParameters().Length == 0 && p.GetCustomAttribute<YamlIgnoreAttribute>() is null))
        {
            var name = UnderscoredNamingConvention.Instance.Apply(property.Name);
            foreach (var problem in Find(property.GetValue(value), path.Length == 0 ? name : $"{path}.{name}"))
            {
                yield return problem;
            }
        }
    }

    private static bool IsForbidden(char c) => char.IsControl(c) && c is not ('\t' or '\n' or '\r');
}
