using System;
using System.Collections.Generic;
using System.Text;
using System.Web.Script.Serialization;
using KillerMCP.Localization;

namespace KillerMCP.Notify;

/// <summary>
/// What the approval window shows for a repair or a KillerPDF signature. The title and effects are fixed per
/// action, while the target and the command carry what the agent chose, so a request missing any of them is refused.
/// The host sends English, and the properties ending in Shown carry the wording in the window's language.
/// </summary>
internal sealed class RepairApprovalText
{
    private RepairApprovalText(string action, string title, string tier, string effects, string target, string command)
    {
        Action = action; Title = title; Tier = tier; Effects = effects; Target = target; Command = command;
    }

    public string Action { get; }
    public string Title { get; }
    public string Tier { get; }
    public string Effects { get; }
    public string Target { get; }
    public string Command { get; }

    public string TitleShown => ApprovalTranslation.Title(Action, Title, IsSignature);
    public string EffectsShown => ApprovalTranslation.Effects(Action, Effects, IsSignature);
    public string TargetShown => ApprovalTranslation.Target(Action, Target);
    public string CommandShown => IsSignature ? ApprovalTranslation.SignatureDetails(Command) : Command;

    // A KillerPDF signature uses this window too. Its wording comes from here so the two kinds never mix.
    public bool IsSignature => Tier == "Signature";
    public string WindowTitle => Loc.Get(IsSignature ? "Str_Approve_SignTitle" : "Str_Approve_RepairTitle");
    public string Heading => Loc.Get(IsSignature ? "Str_Approve_SignHeading" : "Str_Approve_RepairHeading");
    public string SidebarLabel => Loc.Get(IsSignature ? "Str_Approve_SignSidebar" : "Str_Approve_RepairSidebar");
    public string TargetLabel => Loc.Get(IsSignature ? "Str_Approve_SavesTo" : "Str_Approve_AppliesTo");
    public string KindText => Loc.Get(IsSignature ? "Str_Approve_KindSignature" : Tier == "Disruptive" ? "Str_Approve_KindDisruptive" : "Str_Approve_KindSafe");
    public string DetailsHeader => Loc.Get(IsSignature ? "Str_Approve_SignDetails" : "Str_Approve_ExactCommand");
    public string Footer => Loc.Get(IsSignature ? "Str_Approve_SignFooter" : "Str_Approve_RepairFooter");

    public static RepairApprovalText? Parse(string encoded)
    {
        try
        {
            var values = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
            if (values is null) return null;
            var text = new RepairApprovalText(Text(values, "Action"), Text(values, "Title"), Text(values, "Tier"), Text(values, "Effects"),
                Text(values, "Target"), Text(values, "Command"));
            if (string.IsNullOrWhiteSpace(text.Title) || string.IsNullOrWhiteSpace(text.Command) || string.IsNullOrWhiteSpace(text.Target)
                || text.Tier is not ("Safe" or "Disruptive" or "Signature")) return null;
            return text;
        }
        catch (Exception exception) when (exception is FormatException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    // The host sends its confirmation record with property names as written, so a missing or non-text field reads as empty.
    private static string Text(Dictionary<string, object> values, string name) =>
        values.TryGetValue(name, out object? value) && value is string text ? text : string.Empty;
}
