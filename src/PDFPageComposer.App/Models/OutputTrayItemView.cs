using CommunityToolkit.Mvvm.ComponentModel;

namespace PDFPageComposer.App.Models;

/// <summary>
/// One card of the output tray. The view model keeps one instance per output item and updates it in place, so the
/// tray reuses its cards (and their thumbnails) instead of rebuilding every card after each change.
/// </summary>
public sealed partial class OutputTrayItemView : ObservableObject
{
    public OutputTrayItemView(
        int outputIndex,
        string groupName,
        string groupColorHex,
        string sourceDisplayName,
        int sourcePageNumber,
        SourcePdfPage? sourcePage,
        OutputGroup group,
        OutputPageItem item)
    {
        this.outputIndex = outputIndex;
        this.groupName = groupName;
        this.groupColorHex = groupColorHex;
        this.sourceDisplayName = sourceDisplayName;
        this.sourcePage = sourcePage;
        this.group = group;
        this.item = item;
        SourcePageNumber = sourcePageNumber;
    }

    [ObservableProperty]
    private int outputIndex;

    [ObservableProperty]
    private string groupName;

    [ObservableProperty]
    private string groupColorHex;

    [ObservableProperty]
    private string sourceDisplayName;

    [ObservableProperty]
    private SourcePdfPage? sourcePage;

    [ObservableProperty]
    private OutputGroup group;

    [ObservableProperty]
    private OutputPageItem item;

    [ObservableProperty]
    private bool isPreviewSelected;

    public int SourcePageNumber { get; }

    public Guid ItemId => Item.Id;

    /// <summary>Points the card at its current place in the output; only changed values notify the view.</summary>
    public void Update(int outputIndex, OutputGroup group, OutputPageItem item, string sourceDisplayName, SourcePdfPage? sourcePage)
    {
        OutputIndex = outputIndex;
        Group = group;
        Item = item;
        GroupName = group.Name;
        GroupColorHex = group.ColorHex;
        SourceDisplayName = sourceDisplayName;
        SourcePage = sourcePage;
    }
}
