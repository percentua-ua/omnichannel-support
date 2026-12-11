using System.Globalization;

namespace SupportHub.Evals.Reporting;

/// <summary>
/// EVL-036: <c>--archive</c> copies a run's <c>summary.md</c> to <c>tests/evals/history/&lt;yyyy-MM-dd&gt;-&lt;label&gt;.md</c>,
/// a small committed history of runs. <c>summary.md</c> already starts with the date, commit, label, model, runs per case
/// and exit code, so the copy is the file as it is. An existing file is never overwritten.
/// </summary>
internal static class RunArchive
{
    public const string DefaultLabel = "run";

    /// <returns>The path of the new file.</returns>
    public static string Copy(string summaryFile, string historyRoot, DateOnly date, string label)
    {
        Directory.CreateDirectory(historyRoot);
        var name = $"{date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}-{(label.Length > 0 ? label : DefaultLabel)}";
        for (var number = 1; ; number++)
        {
            var file = Path.Combine(historyRoot, number == 1 ? $"{name}.md" : $"{name}-{number.ToString(CultureInfo.InvariantCulture)}.md");
            if (File.Exists(file))
            {
                continue;
            }
            try
            {
                File.Copy(summaryFile, file, overwrite: false);
                return file;
            }
            catch (IOException) when (File.Exists(file))
            {
                // Written by another run in the meantime: try the next number.
            }
        }
    }
}
