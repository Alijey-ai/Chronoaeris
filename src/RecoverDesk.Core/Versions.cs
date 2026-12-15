namespace RecoverDesk.Core;

public static class Versions
{
    public static IReadOnlyList<DocumentGroup> Group(IEnumerable<Candidate> candidates)
    {
        var items = candidates.ToArray();
        var drawings = items.Where(item => item.Format.Kind == DocumentKind.AutoCad &&
                item.Format.CanCopy && Path.GetExtension(item.Origin).Equals(".dwg", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Origin).ToHashSet(LocalPaths.Comparer);
        return items.GroupBy(item => (item.Format.Kind, Family(item)), new FamilyComparer())
            .Select(group => new DocumentGroup(group.OrderByDescending(item => item.ModifiedUtc)
                .ThenBy(item => item.InVault).ThenBy(item => item.Origin, LocalPaths.Comparer).ToArray()))
            .OrderByDescending(group => group.Latest.ModifiedUtc)
            .ThenBy(group => group.Latest.Name, LocalPaths.Comparer).ToArray();

        string Family(Candidate item)
        {
            if (item.Format.Kind == DocumentKind.AutoCad && item.Format.CanCopy &&
                Path.GetExtension(item.Origin).Equals(".bak", StringComparison.OrdinalIgnoreCase))
            {
                string drawing = Path.ChangeExtension(item.Origin, ".dwg");
                if (drawings.Contains(drawing)) return drawing;
            }
            return item.Origin;
        }
    }

    private sealed class FamilyComparer : IEqualityComparer<(DocumentKind Kind, string Path)>
    {
        public bool Equals((DocumentKind Kind, string Path) x, (DocumentKind Kind, string Path) y) =>
            x.Kind == y.Kind && LocalPaths.Comparer.Equals(x.Path, y.Path);
        public int GetHashCode((DocumentKind Kind, string Path) value) =>
            HashCode.Combine(value.Kind, LocalPaths.Comparer.GetHashCode(value.Path));
    }
}
