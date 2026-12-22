using System.Windows;

namespace KillerMCP.Setup
{
    /// <summary>
    /// The one WPF application every setup window shares. WPF refuses a second one in the same process even after
    /// the first was shut down, so setup never shuts it down; it ends when Main returns.
    /// </summary>
    internal static class SetupApplication
    {
        internal static Application Current() => Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
    }
}
