namespace Asm.MooBank.Domain;

public static class LikePattern
{
    public const string EscapeCharacter = @"\";

    public static string Contains(string term) => $"%{term.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_").Replace("[", @"\[")}%";
}
