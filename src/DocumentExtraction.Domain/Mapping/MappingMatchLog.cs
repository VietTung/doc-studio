using DocumentExtraction.Domain.Shared.Helpers;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>
    /// Formats a column→field <see cref="AssignmentResult"/> into a <see cref="LogHelper"/> as an info-level match
    /// report (with contested collisions surfaced as warnings). Shared by <see cref="AssignmentInvoiceMapper"/> and
    /// <see cref="AssignmentLineItemMapper"/> so the summary- and line-scope reports read identically. Used only when
    /// a caller opts in by supplying a logger; it never changes mapping behaviour.
    /// </summary>
    internal static class MappingMatchLog
    {
        public static void Write(LogHelper log, AssignmentResult result)
        {
            foreach (var assignment in result.Assignments)
            {
                log.AppendInfo(FormatAssignment(assignment));
            }
            foreach (var contested in result.Contested)
            {
                log.AppendWarning($"contested: {contested.Column} -> {contested.Field.Name} " +
                                  $"(score {contested.Score:F2}) lost to the assigned column");
            }
            foreach (var column in result.UnassignedColumns)
            {
                log.AppendInfo($"unassigned: {column}");
            }
        }

        private static string FormatAssignment(ColumnFieldAssignment assignment)
        {
            var grade = assignment.Grade;
            string keyword = string.IsNullOrEmpty(grade.MatchedKeyword) ? string.Empty : $" kw='{grade.MatchedKeyword}'";
            return $"{assignment.Column} -> {assignment.Field.Name}  " +
                   $"[{grade.MatchStrength} score={assignment.Score:F2} valueConf={grade.ValueConfidence:F2}{keyword}]";
        }
    }
}
