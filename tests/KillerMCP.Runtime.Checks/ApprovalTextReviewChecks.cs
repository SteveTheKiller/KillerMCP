using KillerMCP;
using KillerMCP.Localization;

// The approval window translates only wording it knows exactly. A repair reworded in the host but not in Strings
// would quietly appear in English everywhere, so the two are compared here, with the records the host really sends.
internal static class ApprovalTextReviewChecks
{
    public static void Run()
    {
        var failures = new List<string>();
        Loc.Use("de-DE");
        foreach (var repair in KillerBenchRepairs.Catalog)
        {
            if (ApprovalTranslation.Title(repair.Name, repair.Title, false) == repair.Title) failures.Add("The title of " + repair.Name + " is not translated: " + repair.Title);
            if (ApprovalTranslation.Effects(repair.Name, repair.Effects, false) == repair.Effects) failures.Add("The effects of " + repair.Name + " are not translated: " + repair.Effects);
        }
        foreach (var (action, target) in new[] { ("dhcp_renew", "This PC's DHCP adapters"), ("update_install", "3 update(s)") })
            if (ApprovalTranslation.Target(action, target) == target) failures.Add("The target of " + action + " is not translated: " + target);
        foreach (var (action, target) in new[] { ("dns_cache_flush", "This PC's DHCP adapters"), ("update_install", "update(s)"), ("default_printer", "3 update(s)") })
            if (ApprovalTranslation.Target(action, target) != target) failures.Add("The target of " + action + " changed: " + target);
        Loc.Use(Loc.EnglishTag);
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS: the approval window knows every repair's wording.");
    }

    /// <summary>The signing approvals asked for in SignConfirmReviewChecks.</summary>
    public static IEnumerable<string> UntranslatedSignature(KillerBenchConfirmation request)
    {
        Loc.Use("de-DE");
        try
        {
            if (ApprovalTranslation.Title(request.Action, request.Title, true) == request.Title) yield return "The signing title is not translated: " + request.Title;
            if (ApprovalTranslation.Effects(request.Action, request.Effects, true) == request.Effects) yield return "The signing effects are not translated: " + request.Effects;
            var shown = ApprovalTranslation.SignatureDetails(request.Command).Split('\n');
            foreach (var (sent, translated) in request.Command.Split('\n').Zip(shown))
                if (sent == translated) yield return "A signing detail is not translated: " + sent;
        }
        finally { Loc.Use(Loc.EnglishTag); }
    }
}
