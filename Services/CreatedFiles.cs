using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace KillerMCP;

/// <summary>Tells an agent where the files a tool made are and how large they are, so it needs no second call to find out.</summary>
internal static partial class CreatedFiles
{
    private const int MostNamed = 50;

    /// <summary>
    /// Adds "bytes" to an answer, and for a folder also "files", with "filesLeftOut" when there are more than it names.
    /// The files are already made, so an answer without these is better than an error when they can't be read.
    /// </summary>
    internal static void Describe(JsonObject answer, string path)
    {
        try
        {
            if (File.Exists(path)) { answer["bytes"] = new FileInfo(path).Length; return; }
            var files = new DirectoryInfo(path)
                .EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
                .Select(file => (Name: file.FullName, file.Length)).ToArray();
            answer["bytes"] = files.Sum(file => file.Length);
            answer["files"] = new JsonArray([.. files.OrderBy(file => InOrder(file.Name), StringComparer.OrdinalIgnoreCase).Take(MostNamed).Select(file => (JsonNode)file.Name)]);
            if (files.Length > MostNamed) answer["filesLeftOut"] = files.Length - MostNamed;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }

    // Page 2 comes before page 10, also when the numbers have no zeros in front.
    private static string InOrder(string name) => Digits().Replace(name, number => number.Value.PadLeft(20, '0'));

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Digits();
}
