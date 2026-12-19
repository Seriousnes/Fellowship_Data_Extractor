namespace FellowshipExtractor;

public static class ContainedPath
{
    /// <summary>
    /// Full path of <paramref name="name"/> under <paramref name="folder"/>. Throws when the canonical
    /// path is the folder itself or outside it, as from a <c>..</c> segment, a rooted name or a drive.
    /// </summary>
    public static string Combine(string folder, string name)
    {
        var parent = Path.GetFullPath(folder);
        var target = Path.GetFullPath(Path.Combine(parent, name));
        var relative = Path.GetRelativePath(parent, target);

        if (relative == "." ||
            relative == ".." ||
            relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
            Path.IsPathRooted(relative))
        {
            throw new InvalidDataException($"{name} resolves to {target}, outside {parent}.");
        }

        return target;
    }
}
