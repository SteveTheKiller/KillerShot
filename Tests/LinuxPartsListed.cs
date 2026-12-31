// Apart from LinuxParts.cs, because this needs Avalonia and the tests that only call into the app don't have it.
internal static partial class Parts
{
    /// <summary>What the F1 list in a window says: its texts, and each shortcut as a screen reader gets it. A shortcut is drawn as one
    /// piece per key.</summary>
    public static List<string> Listed(object window)
    {
        var all = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants((Avalonia.Controls.Control)Get(window, "KsListHost")).ToList();
        return all.OfType<Avalonia.Controls.TextBlock>().Select(t => t.Text ?? t.Inlines?.Text ?? "")
            .Concat(all.OfType<Avalonia.Controls.Control>().Where(c => c.GetType().Name == "PaperKey").Select(c => Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(c).GetName() ?? "")).ToList();
    }
}
