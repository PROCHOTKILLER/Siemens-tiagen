namespace TiaGen.Core.Diff
{
    /// <summary>Updates overall and per-category change counters.</summary>
    internal static class DiffRecorder
    {
        public static void RecordCount(ExportDiffReport report, string category, DiffChangeKind kind)
        {
            if (!report.ByCategory.TryGetValue(category, out DiffSummaryCounts cat))
            {
                cat = new DiffSummaryCounts();
                report.ByCategory[category] = cat;
            }

            switch (kind)
            {
                case DiffChangeKind.Added:
                    report.Overall.Added++;
                    cat.Added++;
                    break;
                case DiffChangeKind.Removed:
                    report.Overall.Removed++;
                    cat.Removed++;
                    break;
                case DiffChangeKind.Modified:
                    report.Overall.Modified++;
                    cat.Modified++;
                    break;
            }
        }
    }
}
