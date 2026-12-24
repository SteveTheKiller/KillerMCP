namespace KillerMCP;

/// <summary>
/// What a tool can do to the user's things. Every tool definition names one, and there is no default, so a tool
/// without one does not compile. The client gets it as the tool's MCP annotations.
/// </summary>
public sealed class ToolSafety
{
    /// <summary>Reads or calculates. Changes nothing outside KillerMCP itself.</summary>
    public static readonly ToolSafety ReadOnly = new(readOnly: true, destructive: false, openWorld: false);
    /// <summary>Makes something new, such as a file or a note, and never changes or removes what is there.</summary>
    public static readonly ToolSafety Additive = new(readOnly: false, destructive: false, openWorld: false);
    /// <summary>Can change, replace or remove what is there, or act in the user's name.</summary>
    public static readonly ToolSafety Destructive = new(readOnly: false, destructive: true, openWorld: false);

    // The same three for tools that reach past this computer: the internet, the local network, a printer or a scanner.
    public static readonly ToolSafety ReadOnlyOpenWorld = new(readOnly: true, destructive: false, openWorld: true);
    public static readonly ToolSafety AdditiveOpenWorld = new(readOnly: false, destructive: false, openWorld: true);
    public static readonly ToolSafety DestructiveOpenWorld = new(readOnly: false, destructive: true, openWorld: true);

    private ToolSafety(bool readOnly, bool destructive, bool openWorld)
    {
        IsReadOnly = readOnly;
        Annotations = new { readOnlyHint = readOnly, destructiveHint = destructive, openWorldHint = openWorld };
    }

    public bool IsReadOnly { get; }

    /// <summary>The annotations object of the tool's tools/list entry.</summary>
    public object Annotations { get; }
}
