namespace SupportHub.Common.Helpers;

public static class MessageSplitter
{
    /// <summary>Splits text into parts of at most <paramref name="maxLength"/> characters, preferring line breaks, then spaces.</summary>
    public static IEnumerable<string> Split(string text, int maxLength)
    {
        var remaining = text.AsMemory();
        while (remaining.Length > maxLength)
        {
            var window = remaining.Span[..maxLength];
            var cut = window.LastIndexOf('\n');
            if (cut < maxLength / 2)
            {
                cut = window.LastIndexOf(' ');
            }
            if (cut <= 0)
            {
                cut = maxLength;
            }

            yield return remaining[..cut].ToString().TrimEnd();
            remaining = remaining[cut..].TrimStart();
        }

        if (remaining.Length > 0)
        {
            yield return remaining.ToString();
        }
    }
}
