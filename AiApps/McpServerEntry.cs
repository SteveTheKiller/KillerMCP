using System;
using System.Collections.Generic;

namespace KillerFamily.AiApps;

/// <summary>
/// What a Killer app puts into an AI app's settings, and how that app is told apart from another one. Everything about one
/// Killer app is here. The other files in this folder know the AI apps and no Killer app.
/// </summary>
/// <param name="Name">The server's name in the settings, in lower case. Test variables, the saved choices and the recovery copy are named after it.</param>
/// <param name="DisplayName">The Killer app's name in messages.</param>
public sealed record McpServerEntry(string Name, string DisplayName)
{
    /// <summary>What the program is started with.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>AI apps that show the server's name to people and get another one, by the AI app's name.</summary>
    public IReadOnlyDictionary<string, string> NamesInApps { get; init; } = new Dictionary<string, string>();

    /// <summary>Variables Codex starts the program with.</summary>
    public IReadOnlyDictionary<string, string> CodexEnvironment { get; init; } = new Dictionary<string, string>();

    /// <summary>How long Codex waits for one answer, for a program that can take longer than Codex allows by itself.</summary>
    public int? CodexToolTimeoutSeconds { get; init; }

    /// <summary>Given the program, and an entry's command and arguments: true when an older version of the same Killer app wrote
    /// it, so it can be replaced. Any other entry under the same name belongs to somebody else and is never changed.</summary>
    public Func<string, string, IReadOnlyList<string>, bool>? IsOlder { get; init; }

    /// <summary>The start of every variable that points a test run at settings files of its own.</summary>
    public string TestVariables => Name.ToUpperInvariant() + "_TEST_";

    /// <summary>The folder in the user's own folder that holds ai-apps.json.</summary>
    public string ChoicesFolder => "." + Name;
}
