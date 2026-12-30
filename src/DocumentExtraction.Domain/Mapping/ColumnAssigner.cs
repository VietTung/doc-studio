namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>A resolved one-to-one column → field assignment, carrying its grade (score + provenance).</summary>
    public sealed class ColumnFieldAssignment
    {
        public string Column { get; }
        public FieldSpec Field { get; }
        public FieldGrade Grade { get; }
        public double Score => Grade.Score;

        internal ColumnFieldAssignment(string column, FieldSpec field, FieldGrade grade)
        {
            Column = column;
            Field = field;
            Grade = grade;
        }
    }

    /// <summary>
    /// Outcome of a global column→field assignment: the winning one-to-one pairings, the columns that got nothing,
    /// and the candidate pairings that were dropped because their column or field was already claimed by a
    /// higher-scored pairing (the collision-detection signal for observability).
    /// </summary>
    public sealed class AssignmentResult
    {
        public IReadOnlyList<ColumnFieldAssignment> Assignments { get; }
        public IReadOnlyList<string> UnassignedColumns { get; }
        public IReadOnlyList<FieldGrade> Contested { get; }

        private readonly Dictionary<string, ColumnFieldAssignment> _byColumn;
        private readonly Dictionary<string, ColumnFieldAssignment> _byField;

        internal AssignmentResult(List<ColumnFieldAssignment> assignments, List<string> unassignedColumns, List<FieldGrade> contested)
        {
            Assignments = assignments;
            UnassignedColumns = unassignedColumns;
            Contested = contested;
            _byColumn = assignments.ToDictionary(a => a.Column);
            _byField = assignments.ToDictionary(a => a.Field.Name, StringComparer.OrdinalIgnoreCase);
        }

        public ColumnFieldAssignment? ForColumn(string column) => _byColumn.GetValueOrDefault(column);
        public ColumnFieldAssignment? ForField(string fieldName) => _byField.GetValueOrDefault(fieldName);
        /// <summary>The field a column was assigned to, or null.</summary>
        public FieldSpec? FieldFor(string column) => ForColumn(column)?.Field;
    }

    /// <summary>
    /// Layer-2 global column→field assignment. Replaces the greedy per-property first-match with a single resolution
    /// over ALL (column, field) grade pairings: sort by score descending, assign highest-first subject to one column →
    /// one field, and record the rest as contested. This gives collision detection and second-choice resolution for
    /// free (a column that loses its top field can still take a lower-scored free field). Deterministic tie-break, so
    /// the result is independent of column input order.
    ///
    /// Greedy-by-score is near-optimal and standard for this kind of record linkage; swap in Hungarian only if
    /// contested rates prove high in the replay harness.
    /// </summary>
    public static class ColumnAssigner
    {
        public static AssignmentResult Assign(
            IReadOnlyDictionary<string, string?> columns,
            IReadOnlyList<FieldSpec> fields,
            bool enableFuzzy = false)
        {
            // 1. All scoring (column, field) pairings. GradeColumn already drops Score == 0 (incl. value-vetoed pairs),
            //    so a vetoed column→field never competes.
            var candidates = new List<FieldGrade>();
            foreach (var (column, value) in columns)
            {
                candidates.AddRange(FieldGrader.GradeColumn(column, value, fields, enableFuzzy));
            }

            // 2. Global greedy, deterministic tie-break (score desc, then column, then field name).
            candidates.Sort((a, b) =>
            {
                int c = b.Score.CompareTo(a.Score);
                if (c != 0) return c;
                c = string.CompareOrdinal(a.Column, b.Column);
                if (c != 0) return c;
                return string.CompareOrdinal(a.Field.Name, b.Field.Name);
            });

            var assignments = new List<ColumnFieldAssignment>();
            var contested = new List<FieldGrade>();
            var takenColumns = new HashSet<string>();
            var takenFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var grade in candidates)
            {
                if (takenColumns.Contains(grade.Column) || takenFields.Contains(grade.Field.Name))
                {
                    contested.Add(grade); // column or field already claimed by a stronger pairing
                    continue;
                }
                takenColumns.Add(grade.Column);
                takenFields.Add(grade.Field.Name);
                assignments.Add(new ColumnFieldAssignment(grade.Column, grade.Field, grade));
            }

            var unassigned = columns.Keys.Where(c => !takenColumns.Contains(c)).ToList();
            return new AssignmentResult(assignments, unassigned, contested);
        }
    }
}
