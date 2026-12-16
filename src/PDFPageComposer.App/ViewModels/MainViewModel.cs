using System.IO;
using System.Collections.ObjectModel;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PDFPageComposer.App.Interfaces;
using PDFPageComposer.App.Models;
using PDFPageComposer.App.Services;
using Serilog;

namespace PDFPageComposer.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private const int HistoryLimit = 100;
    private static readonly string[] OutputGroupColors =
    [
        "#2563EB",
        "#059669",
        "#D97706",
        "#DC2626",
        "#7C3AED",
        "#0891B2",
        "#C026D3",
        "#65A30D",
        "#EA580C",
        "#4F46E5"
    ];

    private readonly IFileDialogService fileDialogService;
    private readonly IPdfMetadataService pdfMetadataService;
    private readonly IPdfRenderService pdfRenderService;
    private readonly IPdfExportService pdfExportService;
    private readonly IFoxitLauncherService foxitLauncherService;
    private readonly IThumbnailRenderQueue thumbnailRenderQueue;
    private readonly IThumbnailCacheService thumbnailCacheService;
    private readonly IAutoSaveService autoSaveService;
    private readonly IUpdateService updateService;
    private readonly IProjectPersistenceService projectPersistenceService;
    private readonly IProcessLauncher processLauncher;
    private readonly HashSet<string> loggedRenderFailures = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<AppHistorySnapshot> undoHistory = [];
    private readonly List<AppHistorySnapshot> redoHistory = [];
    private CancellationTokenSource? previewRenderCancellation;
    private SourcePdfPage? selectionAnchor;

    public MainViewModel(
        IFileDialogService fileDialogService,
        IPdfMetadataService pdfMetadataService,
        IPdfRenderService pdfRenderService,
        IPdfExportService pdfExportService,
        IFoxitLauncherService foxitLauncherService,
        IThumbnailRenderQueue thumbnailRenderQueue,
        IThumbnailCacheService thumbnailCacheService,
        IAutoSaveService autoSaveService,
        IUpdateService updateService,
        IProjectPersistenceService projectPersistenceService,
        IProcessLauncher processLauncher)
    {
        this.fileDialogService = fileDialogService;
        this.pdfMetadataService = pdfMetadataService;
        this.pdfRenderService = pdfRenderService;
        this.pdfExportService = pdfExportService;
        this.foxitLauncherService = foxitLauncherService;
        this.thumbnailRenderQueue = thumbnailRenderQueue;
        this.thumbnailCacheService = thumbnailCacheService;
        this.autoSaveService = autoSaveService;
        this.updateService = updateService;
        this.projectPersistenceService = projectPersistenceService;
        this.processLauncher = processLauncher;
    }

    [ObservableProperty]
    private double thumbnailZoom = 1.0;

    [ObservableProperty]
    private string renderStatus = "Sẵn sàng";

    [ObservableProperty]
    private string sourceSearchText = string.Empty;

    [ObservableProperty]
    private bool isExporting;

    [ObservableProperty]
    private bool isUpdating;

    [ObservableProperty]
    private int exportProgressPercent;

    [ObservableProperty]
    private int exportProgressPageCount;

    [ObservableProperty]
    private int exportProgressTotalPageCount;

    [ObservableProperty]
    private bool isPreviewOpen;

    [ObservableProperty]
    private SourcePdfPage? previewPage;

    [ObservableProperty]
    private SourcePdfFile? previewSourceFile;

    [ObservableProperty]
    private bool isPreviewGridOpen;

    [ObservableProperty]
    private bool isOutputPreviewMode;

    [ObservableProperty]
    private int outputPreviewIndex;

    [ObservableProperty]
    private int outputPreviewGridPageIndex;

    [ObservableProperty]
    private RenderedPageImage? previewImage;

    [ObservableProperty]
    private ThumbnailState previewState = ThumbnailState.NotRequested;

    [ObservableProperty]
    private string? previewError;

    [ObservableProperty]
    private double previewZoom = 1.0;

    [ObservableProperty]
    private PreviewFitMode previewFitMode = PreviewFitMode.FitPage;

    private List<OutputTrayItemView> outputPreviewItems = [];

    [ObservableProperty]
    private bool hasRecoverySession;

    [ObservableProperty]
    private string recoveryStatus = string.Empty;

    public double ThumbnailCardWidth => Math.Round(132 * ThumbnailZoom);

    public double ThumbnailPreviewHeight => Math.Round(132 * ThumbnailZoom);

    public double ThumbnailCardMinHeight => Math.Round(172 * ThumbnailZoom);

    public ObservableCollection<SourcePdfFile> SourceFiles { get; } = [];

    public IEnumerable<SourcePdfFile> FilteredSourceFiles
    {
        get
        {
            if (string.IsNullOrWhiteSpace(SourceSearchText))
            {
                return SourceFiles;
            }

            // Vietnamese-insensitive: "dinh bac" or "dinhbac" finds "đình bắc.pdf".
            return SourceFiles.Where(file => PDFPageComposer.App.TikTok.TextNormalizer.MatchesSearch(file.DisplayName, SourceSearchText));
        }
    }

    public ObservableCollection<OutputGroup> OutputGroups { get; } = [];

    /// <summary>
    /// Raised after "Thêm vào đầu ra" put new pages at the end of the tray (or of the duplex pairs), so the view can
    /// scroll them into sight.
    /// </summary>
    public event EventHandler? PagesAppendedToOutput;

    public ObservableCollection<string> ImportErrors { get; } = [];

    private readonly ObservableCollection<OutputTrayItemView> outputTrayItems = [];

    /// <summary>
    /// Cards of the output tray in export order. The collection and its cards are kept and updated in place
    /// (see <see cref="SyncOutputTrayItems"/>), so a change only touches the cards that changed.
    /// </summary>
    public ObservableCollection<OutputTrayItemView> OutputTrayItems
    {
        get
        {
            SyncOutputTrayItems();
            return outputTrayItems;
        }
    }

    public int SourceFileCount => SourceFiles.Count;

    public int SourcePageCount => SourceFiles.Sum(file => file.PageCount);

    public int SelectedPageCount => SourceFiles.Sum(file => file.Pages.Count(page => page.IsSelected));

    public int OutputPageCount => OutputGroups.Sum(group => group.Items.Count);

    public bool HasSelectedPages => SelectedPageCount > 0;

    public string SelectedPageSummary => SelectedPageCount > 0
        ? $"Đang chọn {SelectedPageCount} trang"
        : "Chưa chọn trang";

    public bool HasOutputPages => OutputPageCount > 0;

    public bool HasSourceFiles => SourceFiles.Count > 0;

    public bool HasSourceSearch => !string.IsNullOrWhiteSpace(SourceSearchText);

    public string AppVersionText => $"v{Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0"}";

    public string ExportProgressText => ExportProgressTotalPageCount > 0
        ? $"Đang xuất {ExportProgressPageCount}/{ExportProgressTotalPageCount} trang ({ExportProgressPercent}%)"
        : "Đang xuất PDF...";

    public bool CanCheckForUpdate => !IsUpdating;

    public bool CanUndo => undoHistory.Count > 0;

    public bool CanRedo => redoHistory.Count > 0;

    public string PreviewTitle
    {
        get
        {
            if (PreviewPage is null)
            {
                return "Preview";
            }

            if (IsOutputPreviewMode)
            {
                if (IsPreviewGridOpen)
                {
                    return $"Xem trước đầu ra - tất cả {outputPreviewItems.Count} trang";
                }

                var item = outputPreviewItems.ElementAtOrDefault(OutputPreviewIndex);
                return item is null
                    ? "Xem trước đầu ra"
                    : $"Xem trước đầu ra - trang {OutputPreviewIndex + 1}/{outputPreviewItems.Count}: {item.SourceDisplayName} - trang {item.SourcePageNumber}";
            }

            if (IsPreviewGridOpen)
            {
                var gridSourceFile = PreviewSourceFile ?? SourceFiles.FirstOrDefault(file => file.Id == PreviewPage.SourceFileId);
                return $"{gridSourceFile?.DisplayName ?? "Thieu file nguon"} - tat ca trang";
            }

            var sourceFile = SourceFiles.FirstOrDefault(file => file.Id == PreviewPage.SourceFileId);
            return $"{sourceFile?.DisplayName ?? "Thiếu file nguồn"} - trang {PreviewPage.PageNumber}";
        }
    }

    public IEnumerable<SourcePdfPage> PreviewSourcePages => PreviewSourceFile?.Pages ?? [];

    public IEnumerable<SourcePdfPage> PreviewGridPages => IsPreviewGridOpen && !IsOutputPreviewMode
        ? PreviewSourcePages
        : [];

    public IEnumerable<OutputTrayItemView> OutputPreviewGridItems => IsPreviewGridOpen && IsOutputPreviewMode
        ? outputPreviewItems
        : [];

    public IEnumerable<IReadOnlyList<OutputTrayItemView>> OutputPreviewGridPages => IsPreviewGridOpen && IsOutputPreviewMode
        ? outputPreviewItems.Chunk(14).Select(chunk => (IReadOnlyList<OutputTrayItemView>)chunk.ToList())
        : [];

    public IReadOnlyList<OutputTrayItemView> CurrentOutputPreviewGridItems => OutputPreviewGridPages
        .ElementAtOrDefault(OutputPreviewGridPageIndex)
        ?? [];

    /// <summary>Every output page for the scrolling "Xem tất cả" grid; the current one has IsPreviewSelected.</summary>
    public IReadOnlyList<OutputTrayItemView> AllOutputPreviewGridItems => IsPreviewGridOpen && IsOutputPreviewMode
        ? outputPreviewItems
        : [];

    public OutputTrayItemView? CurrentOutputPreviewItem => IsOutputPreviewMode
        ? outputPreviewItems.ElementAtOrDefault(OutputPreviewIndex)
        : null;

    public bool HasCurrentOutputPreviewItem => CurrentOutputPreviewItem is not null;

    public int OutputPreviewGridPageCount => IsPreviewGridOpen && IsOutputPreviewMode
        ? Math.Max(1, (int)Math.Ceiling(outputPreviewItems.Count / 14.0))
        : 0;

    public bool CanNavigatePreviewPrevious => PreviewPage is not null &&
        !IsPreviewGridOpen &&
        (IsOutputPreviewMode ? OutputPreviewIndex > 0 : PageNumberIsAfterFirst);

    private bool PageNumberIsAfterFirst => PreviewPage is not null && PreviewPage.PageNumber > 1;

    public bool CanNavigatePreviewNext
    {
        get
        {
            if (PreviewPage is null)
            {
                return false;
            }

            if (IsPreviewGridOpen)
            {
                return false;
            }

            if (IsOutputPreviewMode)
            {
                return OutputPreviewIndex < outputPreviewItems.Count - 1;
            }

            var sourceFile = SourceFiles.FirstOrDefault(file => file.Id == PreviewPage.SourceFileId);
            return sourceFile is not null && PreviewPage.PageNumber < sourceFile.PageCount;
        }
    }

    public Task CheckRecoveryOnStartupAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        HasRecoverySession = autoSaveService.HasRecovery;
        RecoveryStatus = HasRecoverySession
            ? "Phát hiện phiên làm việc chưa phục hồi"
            : string.Empty;
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task RecoverSessionAsync(CancellationToken cancellationToken)
    {
        var projectState = await autoSaveService.LoadRecoveryAsync(cancellationToken);
        if (projectState is null)
        {
            HasRecoverySession = false;
            RecoveryStatus = string.Empty;
            return;
        }

        ApplyProjectSnapshot(ProjectStateMapper.ToSession(projectState));
        HasRecoverySession = false;
        RecoveryStatus = "Đã phục hồi phiên auto-save";
        RenderStatus = RecoveryStatus;
    }

    [RelayCommand]
    private void DismissRecovery()
    {
        autoSaveService.ClearRecovery();
        HasRecoverySession = false;
        RecoveryStatus = string.Empty;
    }

    [RelayCommand]
    private void ClearSourceSearch()
    {
        SourceSearchText = string.Empty;
    }

    [RelayCommand]
    private async Task AddPdfAsync(CancellationToken cancellationToken)
    {
        var filePaths = fileDialogService.PickPdfFiles();
        await ImportPdfFilesAsync(filePaths, cancellationToken);
    }

    [RelayCommand]
    private void RemoveSourceFile(SourcePdfFile? sourceFile)
    {
        if (sourceFile is null)
        {
            return;
        }

        var hasOutputItems = OutputGroups.Any(group => group.Items.Any(item => item.SourceFileId == sourceFile.Id))
            || DuplexPairs.Any(pair => pair.AllItems.Any(item => item.SourceFileId == sourceFile.Id));
        if (hasOutputItems)
        {
            RenderStatus = $"{sourceFile.DisplayName}: đang có trang trong đầu ra";
            return;
        }

        SourceFiles.Remove(sourceFile);
        thumbnailRenderQueue.CancelAll();
        thumbnailCacheService.Clear();
        NotifyStatisticsChanged();
        RenderStatus = $"Đã xóa {sourceFile.DisplayName} khỏi phiên";
    }

    [RelayCommand]
    private async Task RelinkSourceFileAsync(SourcePdfFile? sourceFile, CancellationToken cancellationToken)
    {
        if (sourceFile is null)
        {
            return;
        }

        var replacementPath = fileDialogService.PickPdfFiles().FirstOrDefault();
        if (string.IsNullOrWhiteSpace(replacementPath))
        {
            RenderStatus = "Chưa chọn file để liên kết lại";
            return;
        }

        await RelinkSourceFileAsync(sourceFile, replacementPath, cancellationToken);
    }

    public async Task RelinkSourceFileAsync(SourcePdfFile sourceFile, string replacementPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sourceFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(replacementPath);

        SourcePdfFile replacement;
        try
        {
            replacement = await pdfMetadataService.ReadAsync(replacementPath, cancellationToken);
        }
        catch (PdfMetadataException ex)
        {
            Log.Warning(ex, "Relink failed for {FilePath}: {Error}", ex.FilePath, ex.Error);
            RenderStatus = $"{Path.GetFileName(ex.FilePath)}: {DescribeError(ex.Error)}";
            return;
        }

        if (replacement.PageCount != sourceFile.PageCount)
        {
            RenderStatus = "File liên kết lại không khớp số trang";
            return;
        }

        if (!string.Equals(replacement.Fingerprint, sourceFile.Fingerprint, StringComparison.OrdinalIgnoreCase))
        {
            RenderStatus = "File liên kết lại không khớp fingerprint";
            return;
        }

        sourceFile.Relink(replacement.FilePath, replacement.DisplayName, replacement.FileSize, replacement.Fingerprint);
        RenderStatus = $"Đã liên kết lại {sourceFile.DisplayName}";
        ScheduleAutoSave();
    }

    public async Task ImportPdfFilesAsync(IEnumerable<string> filePaths, CancellationToken cancellationToken)
    {
        var validPaths = filePaths
            .Where(path => string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (validPaths.Count == 0)
        {
            RenderStatus = "Không có file PDF nào được chọn";
            return;
        }

        // A file already in the list (same path, or same content copied elsewhere) is not added again.
        var imported = 0;
        var duplicates = new List<string>();
        foreach (var filePath in validPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (SourceFiles.Any(file => IsSamePath(file.FilePath, filePath)))
            {
                duplicates.Add(Path.GetFileName(filePath));
                continue;
            }

            try
            {
                var sourceFile = await pdfMetadataService.ReadAsync(filePath, cancellationToken);
                if (SourceFiles.Any(file => string.Equals(file.Fingerprint, sourceFile.Fingerprint, StringComparison.Ordinal)))
                {
                    duplicates.Add(Path.GetFileName(filePath));
                    continue;
                }

                SourceFiles.Add(sourceFile);
                imported++;
            }
            catch (PdfMetadataException ex)
            {
                Log.Warning(ex, "Import failed for {FilePath}: {Error}", ex.FilePath, ex.Error);
                var errorMessage = $"{Path.GetFileName(ex.FilePath)}: {DescribeError(ex.Error)}";
                ImportErrors.Add(errorMessage);
                RenderStatus = errorMessage;
            }
        }

        NotifyStatisticsChanged();
        RenderStatus = imported > 0
            ? $"Đã import {imported}/{validPaths.Count} file PDF"
            : duplicates.Count > 0 ? "Không có file mới" : "Không import được file PDF nào";
        if (duplicates.Count > 0)
        {
            RenderStatus += $", bỏ qua {duplicates.Count} file đã có: {string.Join(", ", duplicates)}";
        }
    }

    private static bool IsSamePath(string first, string second)
    {
        try
        {
            return string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedPages))]
    private void AddSelectionToOutput()
    {
        var selectedPages = GetSelectedPagesInOrder();
        if (selectedPages.Count == 0)
        {
            RenderStatus = "Chưa có trang nào được chọn";
            return;
        }

        if (IsDuplexMode)
        {
            AddSelectionToDuplex(selectedPages);
            return;
        }

        CaptureUndoSnapshot();
        var groupId = Guid.NewGuid();
        var group = new OutputGroup(
            groupId,
            $"Group {OutputGroups.Count + 1}",
            DateTimeOffset.UtcNow,
            selectedPages.Select(page => new OutputPageItem(Guid.NewGuid(), groupId, page.SourceFileId, page.PageNumber)),
            GetNextOutputGroupColor());

        OutputGroups.Add(group);
        foreach (var page in selectedPages)
        {
            page.OutputOccurrenceCount++;
            page.IsSelected = false;
        }

        selectionAnchor = null;
        NotifyStatisticsChanged();
        RenderStatus = $"Đã thêm {selectedPages.Count} trang vào đầu ra";
        PagesAppendedToOutput?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Selected pages in the order they were selected (the numbers shown on the thumbnails).</summary>
    private List<SourcePdfPage> GetSelectedPagesInOrder()
    {
        return SourceFiles
            .SelectMany(file => file.Pages)
            .Where(page => page.IsSelected)
            .OrderBy(page => page.SelectionStamp)
            .ToList();
    }

    /// <summary>Shows 1, 2, 3… on the selected thumbnails in selection order; only changed numbers notify.</summary>
    private void RenumberSelection()
    {
        var order = 0;
        foreach (var page in GetSelectedPagesInOrder())
        {
            page.SelectionOrder = ++order;
        }

        foreach (var page in SourceFiles.SelectMany(file => file.Pages))
        {
            if (!page.IsSelected)
            {
                page.SelectionOrder = 0;
            }
        }
    }

    /// <summary>After pages were put in the output: clear the selection and refresh counts.</summary>
    private void FinishAddingSelection()
    {
        foreach (var page in SourceFiles.SelectMany(file => file.Pages).Where(page => page.IsSelected))
        {
            page.IsSelected = false;
        }

        selectionAnchor = null;
        RecalculateOutputOccurrences();
        NotifyStatisticsChanged();
    }

    [RelayCommand]
    private void SelectPage(PageSelectionRequest? request)
    {
        if (request is null)
        {
            return;
        }

        CaptureUndoSnapshot();
        switch (request.Gesture)
        {
            case SelectionGesture.Range:
                SelectRange(request.Page);
                break;
            case SelectionGesture.AddOrRemove:
                request.Page.IsSelected = !request.Page.IsSelected;
                selectionAnchor = request.Page;
                break;
            default:
                request.Page.IsSelected = !request.Page.IsSelected;
                selectionAnchor = request.Page;
                break;
        }

        NotifySelectionChanged();
    }

    [RelayCommand]
    private void ToggleSourceFileCollapse(SourcePdfFile? sourceFile)
    {
        if (sourceFile is null)
        {
            return;
        }

        sourceFile.IsCollapsed = !sourceFile.IsCollapsed;
        RenderStatus = sourceFile.IsCollapsed
            ? $"Đã thu gọn {sourceFile.DisplayName}"
            : $"Đã mở rộng {sourceFile.DisplayName}";
        ScheduleAutoSave();
    }

    public void AdjustThumbnailZoom(double delta)
    {
        ThumbnailZoom = Math.Clamp(ThumbnailZoom + delta, 0.6, 1.6);
    }

    [RelayCommand]
    private void SelectAllInFile(SourcePdfFile? sourceFile)
    {
        if (sourceFile is null)
        {
            return;
        }

        CaptureUndoSnapshot();
        foreach (var page in sourceFile.Pages)
        {
            page.IsSelected = true;
        }

        selectionAnchor = sourceFile.Pages.LastOrDefault();
        NotifySelectionChanged();
    }

    [RelayCommand]
    private void ClearSelectionInFile(SourcePdfFile? sourceFile)
    {
        if (sourceFile is null)
        {
            return;
        }

        CaptureUndoSnapshot();
        foreach (var page in sourceFile.Pages)
        {
            page.IsSelected = false;
        }

        if (selectionAnchor is not null && selectionAnchor.SourceFileId == sourceFile.Id)
        {
            selectionAnchor = null;
        }

        NotifySelectionChanged();
    }

    [RelayCommand]
    private void SelectAllPages()
    {
        if (SourceFiles.Count == 0)
        {
            return;
        }

        CaptureUndoSnapshot();
        foreach (var page in SourceFiles.SelectMany(file => file.Pages))
        {
            page.IsSelected = true;
        }

        selectionAnchor = SourceFiles.LastOrDefault()?.Pages.LastOrDefault();
        NotifySelectionChanged();
    }

    [RelayCommand]
    private void ClearAllSelection()
    {
        if (SelectedPageCount == 0)
        {
            return;
        }

        CaptureUndoSnapshot();
        foreach (var page in SourceFiles.SelectMany(file => file.Pages))
        {
            page.IsSelected = false;
        }

        selectionAnchor = null;
        NotifySelectionChanged();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RenderThumbnailAsync(SourcePdfPage? page)
    {
        if (page is null || page.ThumbnailState is ThumbnailState.Ready or ThumbnailState.Loading)
        {
            return;
        }

        var sourceFile = SourceFiles.FirstOrDefault(file => file.Id == page.SourceFileId);
        if (sourceFile is null)
        {
            page.SetThumbnailError("Không tìm thấy file nguồn");
            return;
        }

        try
        {
            page.ThumbnailState = ThumbnailState.Loading;
            var pixelWidth = Math.Clamp((int)Math.Round(150 * ThumbnailZoom), 90, 260);
            var request = new ThumbnailRenderRequest(
                CreateThumbnailCacheKey(sourceFile, page, pixelWidth),
                sourceFile.FilePath,
                sourceFile.Fingerprint,
                page.PageNumber,
                pixelWidth);
            var result = await thumbnailRenderQueue.RenderAsync(request, CancellationToken.None);
            if (page.ThumbnailState != ThumbnailState.Loading)
            {
                return;
            }

            page.SetThumbnail(result.PixelWidth, result.PixelHeight, result.Stride, result.Bgra32Pixels);
        }
        catch (OperationCanceledException)
        {
            page.ThumbnailState = ThumbnailState.NotRequested;
        }
        catch (Exception ex)
        {
            LogRenderFailure(sourceFile.FilePath, ex);
            page.SetThumbnailError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task RetryThumbnailAsync(SourcePdfPage? page)
    {
        if (page is null)
        {
            return;
        }

        page.ThumbnailState = ThumbnailState.NotRequested;
        await RenderThumbnailAsync(page);
    }

    [RelayCommand]
    private async Task OpenPreviewAsync(SourcePdfPage? page, CancellationToken cancellationToken)
    {
        if (page is null)
        {
            return;
        }

        IsPreviewOpen = true;
        PreviewPage = page;
        PreviewSourceFile = SourceFiles.FirstOrDefault(file => file.Id == page.SourceFileId);
        IsPreviewGridOpen = false;
        IsOutputPreviewMode = false;
        ClearOutputPreviewItems();
        OutputPreviewIndex = 0;
        PreviewFitMode = PreviewFitMode.FitPage;
        PreviewZoom = 1.0;
        CancelThumbnailRenderingForSourceFile(page.SourceFileId, exceptPage: page);
        NotifyPreviewNavigationChanged();
        await RenderPreviewAsync(cancellationToken);
    }

    [RelayCommand]
    private void ClosePreview()
    {
        previewRenderCancellation?.Cancel();
        previewRenderCancellation?.Dispose();
        previewRenderCancellation = null;
        PreviewImage = null;
        PreviewError = null;
        PreviewState = ThumbnailState.NotRequested;
        PreviewPage = null;
        PreviewSourceFile = null;
        IsPreviewGridOpen = false;
        IsOutputPreviewMode = false;
        ClearOutputPreviewItems();
        OutputPreviewIndex = 0;
        IsPreviewOpen = false;
        NotifyPreviewNavigationChanged();
    }

    [RelayCommand(CanExecute = nameof(CanPreviewOutput))]
    private async Task PreviewOutputAsync(CancellationToken cancellationToken)
    {
        var items = OutputTrayItems
            .Where(item => item.SourcePage is not null)
            .ToList();
        if (items.Count == 0)
        {
            RenderStatus = "Khay đầu ra đang trống hoặc thiếu file nguồn";
            return;
        }

        outputPreviewItems = items;
        OutputPreviewIndex = 0;
        OutputPreviewGridPageIndex = 0;
        IsPreviewOpen = true;
        IsOutputPreviewMode = true;
        IsPreviewGridOpen = true;
        PreviewImage = null;
        PreviewError = null;
        PreviewState = ThumbnailState.NotRequested;
        PreviewFitMode = PreviewFitMode.FitPage;
        PreviewZoom = 1.0;
        SetOutputPreviewPage(0);
        NotifyPreviewNavigationChanged();
        await Task.CompletedTask;
    }

    [RelayCommand]
    private void ShowPreviewGrid()
    {
        if (!IsPreviewOpen || (!IsOutputPreviewMode && PreviewSourceFile is null))
        {
            return;
        }

        previewRenderCancellation?.Cancel();
        PreviewImage = null;
        PreviewState = ThumbnailState.NotRequested;
        OutputPreviewGridPageIndex = 0;
        IsPreviewGridOpen = true;
        NotifyPreviewNavigationChanged();
    }

    public void MoveOutputPreviewGridPage(int delta)
    {
        if (!IsPreviewGridOpen || !IsOutputPreviewMode || OutputPreviewGridPageCount <= 1)
        {
            return;
        }

        OutputPreviewGridPageIndex = Math.Clamp(
            OutputPreviewGridPageIndex + delta,
            0,
            OutputPreviewGridPageCount - 1);
        NotifyPreviewNavigationChanged();
    }

    [RelayCommand]
    private void SelectOutputPreviewItem(OutputTrayItemView? itemView)
    {
        if (!IsOutputPreviewMode || itemView is null || itemView.SourcePage is null)
        {
            return;
        }

        var index = outputPreviewItems.FindIndex(item => item.Item.Id == itemView.Item.Id);
        if (index < 0)
        {
            return;
        }

        SetOutputPreviewPage(index);
        NotifyPreviewNavigationChanged();
    }

    [RelayCommand]
    private async Task OpenOutputPreviewItemAsync(OutputTrayItemView? itemView, CancellationToken cancellationToken)
    {
        if (!IsOutputPreviewMode || itemView is null || itemView.SourcePage is null)
        {
            return;
        }

        var index = outputPreviewItems.FindIndex(item => item.Item.Id == itemView.Item.Id);
        if (index < 0)
        {
            return;
        }

        IsPreviewGridOpen = false;
        SetOutputPreviewPage(index);
        NotifyPreviewNavigationChanged();
        await RenderPreviewAsync(cancellationToken);
    }

    [RelayCommand]
    private async Task DuplicateCurrentOutputPreviewItemAsync(CancellationToken cancellationToken)
    {
        var item = CurrentOutputPreviewItem;
        if (item is null)
        {
            return;
        }

        var targetIndex = OutputPreviewIndex + 1;
        DuplicateOutputItem(item);
        RefreshOutputPreviewItems(targetIndex);
        if (!IsPreviewGridOpen && PreviewPage is not null)
        {
            await RenderPreviewAsync(cancellationToken);
        }
    }

    [RelayCommand]
    private async Task DeleteCurrentOutputPreviewItemAsync(CancellationToken cancellationToken)
    {
        var item = CurrentOutputPreviewItem;
        if (item is null)
        {
            return;
        }

        var targetIndex = OutputPreviewIndex;
        DeleteOutputItem(item);
        RefreshOutputPreviewItems(targetIndex);
        if (!IsPreviewGridOpen && PreviewPage is not null)
        {
            await RenderPreviewAsync(cancellationToken);
        }
    }

    [RelayCommand]
    private async Task MoveCurrentOutputPreviewItemUpAsync(CancellationToken cancellationToken)
    {
        var item = CurrentOutputPreviewItem;
        if (item is null)
        {
            return;
        }

        var targetIndex = Math.Max(0, OutputPreviewIndex - 1);
        MoveOutputItem(item, -1);
        RefreshOutputPreviewItems(targetIndex);
        if (!IsPreviewGridOpen && PreviewPage is not null)
        {
            await RenderPreviewAsync(cancellationToken);
        }
    }

    [RelayCommand]
    private async Task MoveCurrentOutputPreviewItemDownAsync(CancellationToken cancellationToken)
    {
        var item = CurrentOutputPreviewItem;
        if (item is null)
        {
            return;
        }

        var targetIndex = OutputPreviewIndex + 1;
        MoveOutputItem(item, 1);
        RefreshOutputPreviewItems(targetIndex);
        if (!IsPreviewGridOpen && PreviewPage is not null)
        {
            await RenderPreviewAsync(cancellationToken);
        }
    }

    [RelayCommand]
    private async Task ShowSinglePreviewAsync(CancellationToken cancellationToken)
    {
        if (!IsPreviewOpen || PreviewPage is null)
        {
            return;
        }

        IsPreviewGridOpen = false;
        NotifyPreviewNavigationChanged();
        await RenderPreviewAsync(cancellationToken);
    }

    [RelayCommand]
    private async Task PreviewPreviousAsync(CancellationToken cancellationToken)
    {
        if (!CanNavigatePreviewPrevious || PreviewPage is null)
        {
            return;
        }

        if (IsOutputPreviewMode)
        {
            SetOutputPreviewPage(OutputPreviewIndex - 1);
            NotifyPreviewNavigationChanged();
            await RenderPreviewAsync(cancellationToken);
            return;
        }

        var sourceFile = SourceFiles.First(file => file.Id == PreviewPage.SourceFileId);
        PreviewPage = sourceFile.Pages[PreviewPage.PageNumber - 2];
        NotifyPreviewNavigationChanged();
        await RenderPreviewAsync(cancellationToken);
    }

    [RelayCommand]
    private async Task PreviewNextAsync(CancellationToken cancellationToken)
    {
        if (!CanNavigatePreviewNext || PreviewPage is null)
        {
            return;
        }

        if (IsOutputPreviewMode)
        {
            SetOutputPreviewPage(OutputPreviewIndex + 1);
            NotifyPreviewNavigationChanged();
            await RenderPreviewAsync(cancellationToken);
            return;
        }

        var sourceFile = SourceFiles.First(file => file.Id == PreviewPage.SourceFileId);
        PreviewPage = sourceFile.Pages[PreviewPage.PageNumber];
        NotifyPreviewNavigationChanged();
        await RenderPreviewAsync(cancellationToken);
    }

    [RelayCommand]
    private async Task SetPreviewFitModeAsync(PreviewFitMode fitMode, CancellationToken cancellationToken)
    {
        if (!IsPreviewOpen)
        {
            return;
        }

        PreviewFitMode = fitMode;
        await RenderPreviewAsync(cancellationToken);
    }

    [RelayCommand]
    private async Task AdjustPreviewZoomAsync(double delta, CancellationToken cancellationToken)
    {
        if (!IsPreviewOpen)
        {
            return;
        }

        PreviewFitMode = PreviewFitMode.Zoom;
        PreviewZoom = Math.Clamp(PreviewZoom + delta, 0.25, 3.0);
        await RenderPreviewAsync(cancellationToken);
    }

    [RelayCommand]
    private async Task PreviewZoomInAsync(CancellationToken cancellationToken)
    {
        await AdjustPreviewZoomAsync(0.1, cancellationToken);
    }

    [RelayCommand]
    private async Task PreviewZoomOutAsync(CancellationToken cancellationToken)
    {
        await AdjustPreviewZoomAsync(-0.1, cancellationToken);
    }

    [RelayCommand]
    private void TogglePreviewSelection()
    {
        if (PreviewPage is null || IsOutputPreviewMode)
        {
            return;
        }

        CaptureUndoSnapshot();
        PreviewPage.IsSelected = !PreviewPage.IsSelected;
        selectionAnchor = PreviewPage;
        NotifySelectionChanged();
    }

    [RelayCommand]
    private void CancelThumbnail(SourcePdfPage? page)
    {
        if (page is null || page.ThumbnailState != ThumbnailState.Loading)
        {
            return;
        }

        var sourceFile = SourceFiles.FirstOrDefault(file => file.Id == page.SourceFileId);
        if (sourceFile is not null)
        {
            var pixelWidth = Math.Clamp((int)Math.Round(150 * ThumbnailZoom), 90, 260);
            thumbnailRenderQueue.Cancel(CreateThumbnailCacheKey(sourceFile, page, pixelWidth));
        }

        page.ThumbnailState = ThumbnailState.NotRequested;
    }

    private async Task RenderPreviewAsync(CancellationToken cancellationToken)
    {
        if (PreviewPage is null)
        {
            return;
        }

        var sourceFile = SourceFiles.FirstOrDefault(file => file.Id == PreviewPage.SourceFileId);
        if (sourceFile is null)
        {
            PreviewImage = null;
            PreviewError = "Không tìm thấy file nguồn";
            PreviewState = ThumbnailState.Error;
            return;
        }

        previewRenderCancellation?.Cancel();
        previewRenderCancellation?.Dispose();
        previewRenderCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = previewRenderCancellation.Token;
        var requestedPage = PreviewPage;

        try
        {
            PreviewState = ThumbnailState.Loading;
            PreviewError = null;
            PreviewImage = null;

            var pixelWidth = CalculatePreviewPixelWidth(requestedPage);
            var result = await pdfRenderService.RenderPageAsync(sourceFile.FilePath, requestedPage.PageNumber, pixelWidth, token);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(PreviewPage, requestedPage))
            {
                return;
            }

            PreviewImage = new RenderedPageImage(result.PixelWidth, result.PixelHeight, result.Stride, result.Bgra32Pixels);
            PreviewState = ThumbnailState.Ready;
        }
        catch (OperationCanceledException)
        {
            if (ReferenceEquals(PreviewPage, requestedPage))
            {
                PreviewState = ThumbnailState.NotRequested;
            }
        }
        catch (Exception ex)
        {
            LogRenderFailure(sourceFile.FilePath, ex);
            PreviewImage = null;
            PreviewError = ex.Message;
            PreviewState = ThumbnailState.Error;
        }
    }

    [RelayCommand]
    private void DeleteOutputItem(OutputTrayItemView? itemView)
    {
        if (itemView is null)
        {
            return;
        }

        CaptureUndoSnapshot();
        if (itemView.Group.Items.Remove(itemView.Item) && itemView.Group.Items.Count == 0)
        {
            OutputGroups.Remove(itemView.Group);
        }

        RecalculateOutputOccurrences();
        NotifyStatisticsChanged();
        RenderStatus = "Đã xóa trang khỏi đầu ra";
    }

    [RelayCommand]
    private void DeleteOutputItems(IReadOnlyList<OutputTrayItemView>? itemViews)
    {
        if (itemViews is null || itemViews.Count == 0)
        {
            return;
        }

        CaptureUndoSnapshot();
        var itemsToDelete = itemViews
            .Select(itemView => itemView.Item)
            .DistinctBy(item => item.Id)
            .ToHashSet();

        foreach (var group in OutputGroups.ToList())
        {
            for (var index = group.Items.Count - 1; index >= 0; index--)
            {
                if (itemsToDelete.Contains(group.Items[index]))
                {
                    group.Items.RemoveAt(index);
                }
            }

            if (group.Items.Count == 0)
            {
                OutputGroups.Remove(group);
            }
        }

        RecalculateOutputOccurrences();
        NotifyStatisticsChanged();
        RenderStatus = $"Đã xóa {itemsToDelete.Count} trang khỏi đầu ra";
    }


    [RelayCommand]
    private void DeleteOutputGroup(OutputGroup? group)
    {
        if (group is null)
        {
            return;
        }

        CaptureUndoSnapshot();
        OutputGroups.Remove(group);
        RecalculateOutputOccurrences();
        NotifyStatisticsChanged();
        RenderStatus = $"Đã xóa {group.Name}";
    }

    [RelayCommand]
    private void DuplicateOutputItem(OutputTrayItemView? itemView)
    {
        if (itemView is null)
        {
            return;
        }

        CaptureUndoSnapshot();
        var duplicate = new OutputPageItem(
            Guid.NewGuid(),
            itemView.Group.Id,
            itemView.Item.SourceFileId,
            itemView.Item.SourcePageNumber);
        var index = itemView.Group.Items.IndexOf(itemView.Item);
        itemView.Group.Items.Insert(index + 1, duplicate);

        RecalculateOutputOccurrences();
        NotifyStatisticsChanged();
        RenderStatus = "Đã nhân bản 1 trang đầu ra";
    }

    [RelayCommand]
    private void DuplicateOutputItems(IReadOnlyList<OutputTrayItemView>? itemViews)
    {
        if (itemViews is null || itemViews.Count == 0)
        {
            return;
        }

        CaptureUndoSnapshot();
        foreach (var group in itemViews
                     .GroupBy(itemView => itemView.Group)
                     .OrderByDescending(grouping => OutputGroups.IndexOf(grouping.Key)))
        {
            foreach (var itemView in group
                         .OrderByDescending(itemView => itemView.Group.Items.IndexOf(itemView.Item)))
            {
                var index = itemView.Group.Items.IndexOf(itemView.Item);
                if (index < 0)
                {
                    continue;
                }

                itemView.Group.Items.Insert(
                    index + 1,
                    new OutputPageItem(
                        Guid.NewGuid(),
                        itemView.Group.Id,
                        itemView.Item.SourceFileId,
                        itemView.Item.SourcePageNumber));
            }
        }

        RecalculateOutputOccurrences();
        NotifyStatisticsChanged();
        RenderStatus = $"Đã nhân bản {itemViews.Count} trang đầu ra";
    }

    [RelayCommand]
    private void DuplicateOutputGroup(OutputGroup? group)
    {
        if (group is null)
        {
            return;
        }

        CaptureUndoSnapshot();
        var duplicateGroupId = Guid.NewGuid();
        var duplicate = new OutputGroup(
            duplicateGroupId,
            $"Group {OutputGroups.Count + 1}",
            DateTimeOffset.UtcNow,
            group.Items.Select(item => new OutputPageItem(
                Guid.NewGuid(),
                duplicateGroupId,
                item.SourceFileId,
                item.SourcePageNumber)),
            GetNextOutputGroupColor());
        var index = OutputGroups.IndexOf(group);
        OutputGroups.Insert(index + 1, duplicate);

        RecalculateOutputOccurrences();
        NotifyStatisticsChanged();
        RenderStatus = $"Đã nhân bản {group.Name}";
    }

    [RelayCommand]
    private void MoveOutputItemUp(OutputTrayItemView? itemView)
    {
        MoveOutputItem(itemView, -1);
    }

    [RelayCommand]
    private void MoveOutputItemDown(OutputTrayItemView? itemView)
    {
        MoveOutputItem(itemView, 1);
    }

    [RelayCommand]
    private void MoveOutputItemBefore(OutputItemMoveRequest? request)
    {
        if (request is null || request.SourceItem.Id == request.TargetItem.Id)
        {
            return;
        }

        var flattened = OutputGroups
            .SelectMany(group => group.Items.Select(item => new { Group = group, Item = item }))
            .ToList();
        var source = flattened.FirstOrDefault(entry => entry.Item.Id == request.SourceItem.Id);
        var target = flattened.FirstOrDefault(entry => entry.Item.Id == request.TargetItem.Id);
        if (source is null || target is null)
        {
            return;
        }

        CaptureUndoSnapshot();
        source.Group.Items.Remove(source.Item);
        var movedItem = target.Group.Id == source.Item.GroupId
            ? source.Item
            : new OutputPageItem(source.Item.Id, target.Group.Id, source.Item.SourceFileId, source.Item.SourcePageNumber);
        var targetIndex = target.Group.Items.IndexOf(target.Item) + (request.PlaceAfter ? 1 : 0);
        target.Group.Items.Insert(Math.Clamp(targetIndex, 0, target.Group.Items.Count), movedItem);

        if (source.Group.Items.Count == 0)
        {
            OutputGroups.Remove(source.Group);
        }

        NotifyStatisticsChanged();
        RenderStatus = "Đã thả trang đầu ra";

        // Dragging inside the output preview grid: show the new order and keep the moved page selected.
        var movedIndex = OutputTrayItems
            .Select((item, index) => (item, index))
            .FirstOrDefault(entry => entry.item.Item.Id == movedItem.Id).index;
        RefreshOutputPreviewItems(movedIndex);
    }

    [RelayCommand]
    private void MoveOutputGroupUp(OutputGroup? group)
    {
        MoveOutputGroup(group, -1);
    }

    [RelayCommand]
    private void MoveOutputGroupDown(OutputGroup? group)
    {
        MoveOutputGroup(group, 1);
    }

    [RelayCommand]
    private void MoveOutputGroupBefore(OutputGroupMoveRequest? request)
    {
        if (request is null || request.SourceGroup.Id == request.TargetGroup.Id)
        {
            return;
        }

        var sourceIndex = OutputGroups.IndexOf(request.SourceGroup);
        var targetIndex = OutputGroups.IndexOf(request.TargetGroup);
        if (sourceIndex < 0 || targetIndex < 0)
        {
            return;
        }

        CaptureUndoSnapshot();
        OutputGroups.RemoveAt(sourceIndex);
        if (sourceIndex < targetIndex)
        {
            targetIndex--;
        }

        OutputGroups.Insert(Math.Max(0, targetIndex), request.SourceGroup);
        NotifyStatisticsChanged();
        RenderStatus = $"Đã thả {request.SourceGroup.Name}";
    }

    [RelayCommand]
    private void ToggleOutputGroupCollapse(OutputGroup? group)
    {
        if (group is null)
        {
            return;
        }

        CaptureUndoSnapshot();
        group.IsCollapsed = !group.IsCollapsed;
        NotifyStatisticsChanged();
        RenderStatus = group.IsCollapsed
            ? $"Đã thu gọn {group.Name}"
            : $"Đã mở rộng {group.Name}";
    }

    [RelayCommand]
    private async Task ExportPdfAsync(CancellationToken cancellationToken)
    {
        if (IsDuplexMode)
        {
            await ExportDuplexAsync(cancellationToken);
            return;
        }

        if (OutputPageCount == 0)
        {
            RenderStatus = "Khay đầu ra đang trống";
            return;
        }

        var outputPath = fileDialogService.PickOutputPdfFile();
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            RenderStatus = "Chưa chọn nơi lưu PDF";
            return;
        }

        try
        {
            ExportProgressPageCount = 0;
            ExportProgressTotalPageCount = OutputPageCount;
            ExportProgressPercent = 0;
            IsExporting = true;
            var progress = new ExportProgress(pageCount =>
            {
                ExportProgressPageCount = pageCount;
                ExportProgressPercent = ExportProgressTotalPageCount == 0
                    ? 0
                    : Math.Clamp((int)Math.Round(pageCount * 100.0 / ExportProgressTotalPageCount), 0, 100);
                OnPropertyChanged(nameof(ExportProgressText));
                RenderStatus = $"Đang xuất {pageCount}/{OutputPageCount} trang";
            });

            LogExportStart("normal", OutputPageCount, outputPath);
            await pdfExportService.ExportAsync(SourceFiles, OutputGroups, outputPath, progress, cancellationToken);
            Log.Information("Export finished: {OutputPath}", outputPath);
            ExportProgressPercent = 100;
            OnPropertyChanged(nameof(ExportProgressText));
            RenderStatus = $"Đã xuất PDF: {Path.GetFileName(outputPath)}";
            try
            {
                await foxitLauncherService.OpenPdfAsync(outputPath, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Log.Warning(ex, "Exported PDF could not be opened: {OutputPath}", outputPath);
                RenderStatus = $"Đã xuất PDF nhưng không mở được file: {Path.GetFileName(outputPath)}";
            }
        }
        catch (OperationCanceledException)
        {
            Log.Information("Export cancelled");
            RenderStatus = "Đã hủy xuất PDF";
        }
        catch (Exception ex)
        {
            ReportExportFailure(ex, outputPath);
        }
        finally
        {
            IsExporting = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanCheckForUpdate))]
    private async Task CheckForUpdateAsync(CancellationToken cancellationToken)
    {
        try
        {
            IsUpdating = true;
            RenderStatus = "Dang kiem tra cap nhat...";
            var result = await updateService.CheckAndInstallUpdateAsync(cancellationToken);
            RenderStatus = result.Message;

            if (result.Status == AppUpdateStatus.UpdateStarted)
            {
                await Task.Delay(500, cancellationToken);
                Environment.Exit(0);
            }
        }
        catch (OperationCanceledException)
        {
            RenderStatus = "Da huy kiem tra cap nhat";
        }
        finally
        {
            IsUpdating = false;
        }
    }

    partial void OnExportProgressPercentChanged(int value)
    {
        OnPropertyChanged(nameof(ExportProgressText));
    }

    partial void OnExportProgressPageCountChanged(int value)
    {
        OnPropertyChanged(nameof(ExportProgressText));
    }

    partial void OnExportProgressTotalPageCountChanged(int value)
    {
        OnPropertyChanged(nameof(ExportProgressText));
    }

    partial void OnIsUpdatingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanCheckForUpdate));
        CheckForUpdateCommand.NotifyCanExecuteChanged();
    }

    private void ExportPdfPlaceholder()
    {
        RenderStatus = "Chưa cấu hình export PDF";
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (!CanUndo)
        {
            return;
        }

        redoHistory.Add(CaptureSnapshot());
        var snapshot = undoHistory[^1];
        undoHistory.RemoveAt(undoHistory.Count - 1);
        RestoreSnapshot(snapshot);
        RenderStatus = "Đã hoàn tác";
        NotifyHistoryChanged();
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (!CanRedo)
        {
            return;
        }

        undoHistory.Add(CaptureSnapshot());
        var snapshot = redoHistory[^1];
        redoHistory.RemoveAt(redoHistory.Count - 1);
        RestoreSnapshot(snapshot);
        RenderStatus = "Đã làm lại";
        NotifyHistoryChanged();
    }

    private void NotifyStatisticsChanged()
    {
        OnPropertyChanged(nameof(SourceFileCount));
        OnPropertyChanged(nameof(SourcePageCount));
        OnPropertyChanged(nameof(OutputPageCount));
        if (!IsDuplexMode)
        {
            // The normal tray is hidden in "Ghép 2 mặt" mode; it is brought up to date when the mode is switched back.
            SyncOutputTrayItems();
        }

        OnPropertyChanged(nameof(HasOutputPages));
        OnPropertyChanged(nameof(HasSourceFiles));
        if (HasSourceSearch)
        {
            // Without a search the list is SourceFiles itself, which notifies its own changes.
            OnPropertyChanged(nameof(FilteredSourceFiles));
        }

        NotifySelectionCountsChanged();
        NotifyDuplexChanged();
        PreviewOutputCommand.NotifyCanExecuteChanged();
        NotifyHistoryChanged();
        ScheduleAutoSave();
    }

    /// <summary>After a change of the selection only: the output tray and the duplex pairs are left alone.</summary>
    private void NotifySelectionChanged()
    {
        NotifySelectionCountsChanged();
        NotifyHistoryChanged();
    }

    private void NotifySelectionCountsChanged()
    {
        RenumberSelection();
        OnPropertyChanged(nameof(SelectedPageCount));
        OnPropertyChanged(nameof(SelectedPageSummary));
        OnPropertyChanged(nameof(HasSelectedPages));
        AddSelectionToOutputCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Brings <see cref="OutputTrayItems"/> in line with the output groups. Cards are matched by output item id and
    /// reused; only cards that were added, removed or moved change the collection, so the tray does not rebuild.
    /// </summary>
    private void SyncOutputTrayItems()
    {
        var filesById = SourceFiles.ToDictionary(file => file.Id);
        var existing = new Dictionary<Guid, OutputTrayItemView>(outputTrayItems.Count);
        foreach (var view in outputTrayItems)
        {
            existing.TryAdd(view.ItemId, view);
        }

        var desired = new List<OutputTrayItemView>(outputTrayItems.Count);
        var index = 0;
        foreach (var group in OutputGroups)
        {
            if (group.IsCollapsed)
            {
                continue;
            }

            foreach (var item in group.Items)
            {
                index++;
                filesById.TryGetValue(item.SourceFileId, out var sourceFile);
                var displayName = sourceFile?.DisplayName ?? "Thiếu file nguồn";
                var sourcePage = FindPage(sourceFile, item.SourcePageNumber);
                if (existing.Remove(item.Id, out var view) && view.SourcePageNumber == item.SourcePageNumber)
                {
                    view.Update(index, group, item, displayName, sourcePage);
                }
                else
                {
                    view = new OutputTrayItemView(index, group.Name, group.ColorHex, displayName, item.SourcePageNumber, sourcePage, group, item);
                }

                desired.Add(view);
            }
        }

        // Cards left in "existing" are no longer in the output.
        if (existing.Count > 0)
        {
            var removed = existing.Values.ToHashSet();
            for (var position = outputTrayItems.Count - 1; position >= 0; position--)
            {
                if (removed.Contains(outputTrayItems[position]))
                {
                    outputTrayItems.RemoveAt(position);
                }
            }
        }

        for (var position = 0; position < desired.Count; position++)
        {
            var view = desired[position];
            if (position < outputTrayItems.Count && ReferenceEquals(outputTrayItems[position], view))
            {
                continue;
            }

            var current = IndexOfView(view, position + 1);
            if (current >= 0)
            {
                outputTrayItems.Move(current, position);
            }
            else
            {
                outputTrayItems.Insert(position, view);
            }
        }

        while (outputTrayItems.Count > desired.Count)
        {
            outputTrayItems.RemoveAt(outputTrayItems.Count - 1);
        }
    }

    private int IndexOfView(OutputTrayItemView view, int start)
    {
        for (var position = start; position < outputTrayItems.Count; position++)
        {
            if (ReferenceEquals(outputTrayItems[position], view))
            {
                return position;
            }
        }

        return -1;
    }

    private static SourcePdfPage? FindPage(SourcePdfFile? sourceFile, int pageNumber)
    {
        if (sourceFile is null || pageNumber < 1)
        {
            return null;
        }

        // Pages are stored in page order, so the page number is normally its index.
        if (pageNumber <= sourceFile.Pages.Count && sourceFile.Pages[pageNumber - 1].PageNumber == pageNumber)
        {
            return sourceFile.Pages[pageNumber - 1];
        }

        return sourceFile.Pages.FirstOrDefault(page => page.PageNumber == pageNumber);
    }

    partial void OnSourceSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(FilteredSourceFiles));
        OnPropertyChanged(nameof(HasSourceSearch));
        ClearSourceSearchCommand.NotifyCanExecuteChanged();
    }

    partial void OnThumbnailZoomChanged(double value)
    {
        OnPropertyChanged(nameof(ThumbnailCardWidth));
        OnPropertyChanged(nameof(ThumbnailPreviewHeight));
        OnPropertyChanged(nameof(ThumbnailCardMinHeight));
        ScheduleAutoSave();
    }

    partial void OnPreviewPageChanged(SourcePdfPage? value)
    {
        PreviewSourceFile = value is null
            ? null
            : SourceFiles.FirstOrDefault(file => file.Id == value.SourceFileId);
        NotifyPreviewNavigationChanged();
    }

    partial void OnPreviewSourceFileChanged(SourcePdfFile? value)
    {
        OnPropertyChanged(nameof(PreviewSourcePages));
        OnPropertyChanged(nameof(PreviewGridPages));
    }

    partial void OnIsPreviewGridOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(PreviewGridPages));
        OnPropertyChanged(nameof(OutputPreviewGridItems));
        OnPropertyChanged(nameof(OutputPreviewGridPages));
        OnPropertyChanged(nameof(CurrentOutputPreviewGridItems));
        OnPropertyChanged(nameof(AllOutputPreviewGridItems));
        OnPropertyChanged(nameof(OutputPreviewGridPageCount));
        NotifyPreviewNavigationChanged();
    }

    partial void OnIsOutputPreviewModeChanged(bool value)
    {
        OnPropertyChanged(nameof(PreviewGridPages));
        OnPropertyChanged(nameof(OutputPreviewGridItems));
        OnPropertyChanged(nameof(OutputPreviewGridPages));
        OnPropertyChanged(nameof(CurrentOutputPreviewGridItems));
        OnPropertyChanged(nameof(AllOutputPreviewGridItems));
        OnPropertyChanged(nameof(OutputPreviewGridPageCount));
        NotifyPreviewNavigationChanged();
    }

    partial void OnOutputPreviewIndexChanged(int value)
    {
        NotifyPreviewNavigationChanged();
    }

    partial void OnOutputPreviewGridPageIndexChanged(int value)
    {
        OnPropertyChanged(nameof(CurrentOutputPreviewGridItems));
        OnPropertyChanged(nameof(AllOutputPreviewGridItems));
        NotifyPreviewNavigationChanged();
    }

    private static string DescribeError(PdfMetadataError error)
    {
        return error switch
        {
            PdfMetadataError.NotFound => "không tìm thấy file",
            PdfMetadataError.NotPdf => "không phải PDF",
            PdfMetadataError.PermissionDenied => "không có quyền đọc",
            PdfMetadataError.PasswordRequired => "cần mật khẩu",
            PdfMetadataError.InvalidPdf => "PDF lỗi hoặc hỏng",
            _ => "không thể đọc metadata"
        };
    }

    private void LogExportStart(string mode, int pageCount, string outputPath)
    {
        Log.Information(
            "Export ({Mode}) started: {PageCount} pages from {SourceCount} source files to {OutputPath}",
            mode,
            pageCount,
            SourceFiles.Count,
            outputPath);
        foreach (var sourceFile in SourceFiles)
        {
            Log.Information("Export source: {FilePath} ({PageCount} pages, missing: {IsMissing})", sourceFile.FilePath, sourceFile.PageCount, sourceFile.IsMissing);
        }
    }

    /// <summary>
    /// Every export failure is logged and shown in a message box: a status-bar line alone is easy to miss, and an
    /// exception escaping an async command would otherwise close the application without a word.
    /// </summary>
    private void ReportExportFailure(Exception exception, string outputPath)
    {
        string message;
        if (exception is PdfExportException exportException)
        {
            Log.Warning(
                exception,
                "Export failed: {Error}, source {SourceFile}, output {OutputPath}",
                exportException.Error,
                exportException.SourceFilePath,
                outputPath);
            message = DescribeExportError(exportException.Error);
            if (exportException.SourceFilePath is not null)
            {
                message += $": {exportException.SourceFilePath}";
            }
        }
        else
        {
            Log.Error(exception, "Export failed with an unexpected error, output {OutputPath}", outputPath);
            message = $"Không thể xuất PDF: {exception.Message}";
        }

        RenderStatus = message;
        fileDialogService.ShowError(
            $"{message}\n\nChi tiết đã được ghi vào log (nút \"Mở log\" trên thanh lệnh).",
            "Xuất PDF không thành công");
    }

    /// <summary>Logs a thumbnail / preview render failure once per file and message, so a broken file does not flood the log.</summary>
    private void LogRenderFailure(string filePath, Exception exception)
    {
        if (loggedRenderFailures.Add($"{filePath}|{exception.GetType().FullName}|{exception.Message}"))
        {
            Log.Warning(exception, "Render failed for {FilePath} (exists: {Exists})", filePath, File.Exists(filePath));
        }
    }

    [RelayCommand]
    private void OpenLogFolder()
    {
        try
        {
            Directory.CreateDirectory(AppLogging.LogDirectory);
            processLauncher.StartFile(AppLogging.LogDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Warning(ex, "Could not open the log folder {LogDirectory}", AppLogging.LogDirectory);
            RenderStatus = $"Không mở được thư mục log: {AppLogging.LogDirectory}";
        }
    }

    private static string DescribeExportError(PdfExportError error)
    {
        return error switch
        {
            PdfExportError.EmptyOutput => "Khay đầu ra đang trống",
            PdfExportError.OutputMatchesSource => "Không được ghi đè file PDF nguồn",
            PdfExportError.MissingSource => "Thiếu file PDF nguồn",
            PdfExportError.SourceChanged => "File PDF nguồn đã thay đổi",
            PdfExportError.InvalidPage => "Trang đầu ra không hợp lệ",
            PdfExportError.DestinationUnavailable => "Không thể ghi file PDF đầu ra",
            PdfExportError.SourceUnreadable => "Không đọc được file PDF nguồn (file đang bị ứng dụng khác khóa, hoặc file lỗi)",
            _ => "Không thể xuất PDF"
        };
    }

    private sealed class ExportProgress : IProgress<int>
    {
        private readonly Action<int> report;

        public ExportProgress(Action<int> report)
        {
            this.report = report;
        }

        public void Report(int value)
        {
            report(value);
        }
    }

    private static string CreateThumbnailCacheKey(SourcePdfFile sourceFile, SourcePdfPage page, int pixelWidth)
    {
        return string.Join('|', sourceFile.Fingerprint, sourceFile.FileSize, page.PageNumber, pixelWidth);
    }

    private int CalculatePreviewPixelWidth(SourcePdfPage page)
    {
        var baseWidth = PreviewFitMode switch
        {
            PreviewFitMode.FitHeight when page.Height > 0 => (int)Math.Round(900 * (page.Width / page.Height)),
            PreviewFitMode.FitPage => 1100,
            PreviewFitMode.FitWidth => 1200,
            _ => (int)Math.Round(900 * PreviewZoom)
        };

        return Math.Clamp(baseWidth, 300, 2400);
    }

    private void NotifyPreviewNavigationChanged()
    {
        MarkCurrentOutputPreviewItem();
        OnPropertyChanged(nameof(PreviewTitle));
        OnPropertyChanged(nameof(PreviewSourcePages));
        OnPropertyChanged(nameof(PreviewGridPages));
        OnPropertyChanged(nameof(OutputPreviewGridItems));
        OnPropertyChanged(nameof(OutputPreviewGridPages));
        OnPropertyChanged(nameof(CurrentOutputPreviewGridItems));
        OnPropertyChanged(nameof(AllOutputPreviewGridItems));
        OnPropertyChanged(nameof(CurrentOutputPreviewItem));
        OnPropertyChanged(nameof(HasCurrentOutputPreviewItem));
        OnPropertyChanged(nameof(OutputPreviewGridPageCount));
        OnPropertyChanged(nameof(CanNavigatePreviewPrevious));
        OnPropertyChanged(nameof(CanNavigatePreviewNext));
    }

    /// <summary>Marks the current output preview page in the preview grids.</summary>
    private void MarkCurrentOutputPreviewItem()
    {
        var currentId = CurrentOutputPreviewItem?.ItemId;
        foreach (var item in outputPreviewItems)
        {
            item.IsPreviewSelected = currentId is not null && item.ItemId == currentId;
        }
    }

    private string GetNextOutputGroupColor()
    {
        var usedColors = OutputGroups
            .Select(group => group.ColorHex)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return OutputGroupColors.FirstOrDefault(color => !usedColors.Contains(color))
            ?? OutputGroupColors[OutputGroups.Count % OutputGroupColors.Length];
    }

    private void ClearOutputPreviewItems()
    {
        foreach (var item in outputPreviewItems)
        {
            item.IsPreviewSelected = false;
        }

        outputPreviewItems = [];
    }

    private void RefreshOutputPreviewItems(int preferredIndex)
    {
        if (!IsOutputPreviewMode)
        {
            return;
        }

        outputPreviewItems = OutputTrayItems
            .Where(item => item.SourcePage is not null)
            .ToList();

        if (outputPreviewItems.Count == 0)
        {
            previewRenderCancellation?.Cancel();
            PreviewImage = null;
            PreviewPage = null;
            PreviewSourceFile = null;
            PreviewState = ThumbnailState.NotRequested;
            PreviewError = null;
            IsPreviewOpen = false;
            IsOutputPreviewMode = false;
            IsPreviewGridOpen = false;
            OutputPreviewIndex = 0;
            OutputPreviewGridPageIndex = 0;
            NotifyPreviewNavigationChanged();
            return;
        }

        var nextIndex = Math.Clamp(preferredIndex, 0, outputPreviewItems.Count - 1);
        OutputPreviewGridPageIndex = Math.Clamp(
            OutputPreviewGridPageIndex,
            0,
            Math.Max(0, OutputPreviewGridPageCount - 1));
        SetOutputPreviewPage(nextIndex);
        NotifyPreviewNavigationChanged();
    }

    private void SetOutputPreviewPage(int index)
    {
        if (index < 0 || index >= outputPreviewItems.Count)
        {
            return;
        }

        var item = outputPreviewItems[index];
        if (item.SourcePage is null)
        {
            return;
        }

        OutputPreviewIndex = index;
        PreviewPage = item.SourcePage;
        PreviewSourceFile = SourceFiles.FirstOrDefault(file => file.Id == item.SourcePage.SourceFileId);
        CancelThumbnailRenderingForSourceFile(item.SourcePage.SourceFileId, exceptPage: item.SourcePage);
    }

    private void CancelThumbnailRenderingForSourceFile(Guid sourceFileId, SourcePdfPage? exceptPage = null)
    {
        var sourceFile = SourceFiles.FirstOrDefault(file => file.Id == sourceFileId);
        if (sourceFile is null)
        {
            return;
        }

        var pixelWidth = Math.Clamp((int)Math.Round(150 * ThumbnailZoom), 90, 260);
        foreach (var page in sourceFile.Pages.Where(page => !ReferenceEquals(page, exceptPage) && page.ThumbnailState == ThumbnailState.Loading))
        {
            thumbnailRenderQueue.Cancel(CreateThumbnailCacheKey(sourceFile, page, pixelWidth));
            page.ThumbnailState = ThumbnailState.NotRequested;
        }
    }

    private void ApplyProjectSnapshot(ProjectSessionSnapshot snapshot)
    {
        SourceFiles.Clear();
        OutputGroups.Clear();

        foreach (var sourceFile in snapshot.SourceFiles)
        {
            SourceFiles.Add(sourceFile);
        }

        foreach (var outputGroup in snapshot.OutputGroups)
        {
            OutputGroups.Add(outputGroup);
        }

        DuplexPairs.Clear();
        foreach (var pair in snapshot.DuplexPairs ?? [])
        {
            DuplexPairs.Add(pair);
        }

        IsDuplexMode = snapshot.IsDuplexMode;
        ThumbnailZoom = Math.Clamp(snapshot.ThumbnailZoom, 0.6, 1.6);
        RecalculateOutputOccurrences();
        undoHistory.Clear();
        redoHistory.Clear();
        selectionAnchor = null;
        NotifyStatisticsChanged();
    }

    private void ScheduleAutoSave()
    {
        HasUnsavedChanges = true;
        OnPropertyChanged(nameof(WindowTitle));
        if (!HasSessionContent)
        {
            return;
        }

        autoSaveService.Schedule(CreateProjectState());
    }

    private void SelectRange(SourcePdfPage page)
    {
        if (selectionAnchor is null || selectionAnchor.SourceFileId != page.SourceFileId)
        {
            page.IsSelected = true;
            selectionAnchor = page;
            return;
        }

        var sourceFile = SourceFiles.FirstOrDefault(file => file.Id == page.SourceFileId);
        if (sourceFile is null)
        {
            page.IsSelected = true;
            selectionAnchor = page;
            return;
        }

        var minPage = Math.Min(selectionAnchor.PageNumber, page.PageNumber);
        var maxPage = Math.Max(selectionAnchor.PageNumber, page.PageNumber);
        foreach (var candidate in sourceFile.Pages.Where(candidate => candidate.PageNumber >= minPage && candidate.PageNumber <= maxPage))
        {
            candidate.IsSelected = true;
        }
    }

    private void RecalculateOutputOccurrences()
    {
        foreach (var page in SourceFiles.SelectMany(file => file.Pages))
        {
            page.OutputOccurrenceCount = 0;
        }

        // The ×N badge counts the tray of the current mode.
        var items = IsDuplexMode
            ? DuplexPairs.SelectMany(pair => pair.AllItems)
            : OutputGroups.SelectMany(group => group.Items);
        var filesById = SourceFiles.ToDictionary(file => file.Id);
        foreach (var item in items)
        {
            filesById.TryGetValue(item.SourceFileId, out var sourceFile);
            var page = FindPage(sourceFile, item.SourcePageNumber);
            if (page is not null)
            {
                page.OutputOccurrenceCount++;
            }
        }
    }

    private void MoveOutputGroup(OutputGroup? group, int delta)
    {
        if (group is null)
        {
            return;
        }

        var index = OutputGroups.IndexOf(group);
        var newIndex = index + delta;
        if (index < 0 || newIndex < 0 || newIndex >= OutputGroups.Count)
        {
            return;
        }

        CaptureUndoSnapshot();
        OutputGroups.Move(index, newIndex);
        NotifyStatisticsChanged();
        RenderStatus = $"Đã di chuyển {group.Name}";
    }

    private void MoveOutputItem(OutputTrayItemView? itemView, int delta)
    {
        if (itemView is null)
        {
            return;
        }

        var flattened = OutputGroups
            .SelectMany(group => group.Items.Select(item => new { Group = group, Item = item }))
            .ToList();
        var index = flattened.FindIndex(entry => entry.Item.Id == itemView.Item.Id);
        var newIndex = index + delta;
        if (index < 0 || newIndex < 0 || newIndex >= flattened.Count)
        {
            return;
        }

        var target = flattened[newIndex];
        var sourceGroup = itemView.Group;
        var sourceItem = itemView.Item;
        var removedIndex = sourceGroup.Items.IndexOf(sourceItem);
        if (removedIndex < 0)
        {
            return;
        }

        CaptureUndoSnapshot();
        sourceGroup.Items.RemoveAt(removedIndex);
        var movedItem = target.Group.Id == sourceItem.GroupId
            ? sourceItem
            : new OutputPageItem(sourceItem.Id, target.Group.Id, sourceItem.SourceFileId, sourceItem.SourcePageNumber);
        var targetIndex = target.Group.Items.IndexOf(target.Item);
        if (delta > 0)
        {
            targetIndex++;
        }

        targetIndex = Math.Clamp(targetIndex, 0, target.Group.Items.Count);
        target.Group.Items.Insert(targetIndex, movedItem);

        if (sourceGroup.Items.Count == 0)
        {
            OutputGroups.Remove(sourceGroup);
        }

        NotifyStatisticsChanged();
        RenderStatus = "Đã di chuyển trang đầu ra";
    }

    private void CaptureUndoSnapshot()
    {
        undoHistory.Add(CaptureSnapshot());
        if (undoHistory.Count > HistoryLimit)
        {
            undoHistory.RemoveAt(0);
        }

        redoHistory.Clear();
        NotifyHistoryChanged();
    }

    private AppHistorySnapshot CaptureSnapshot()
    {
        return new AppHistorySnapshot(
            OutputGroups.Select(group => new OutputGroupSnapshot(
                group.Id,
                group.Name,
                group.CreatedAt,
                group.ColorHex,
                group.IsCollapsed,
                group.Items.Select(item => new OutputItemSnapshot(
                    item.Id,
                    item.GroupId,
                    item.SourceFileId,
                    item.SourcePageNumber)).ToList())).ToList(),
            // Output items are immutable, so the snapshot can keep the same instances.
            DuplexPairs.Select(pair => new DuplexPairSnapshot(
                pair.Id,
                pair.ColorHex,
                pair.FrontItems.ToList(),
                pair.BackItems.ToList())).ToList(),
            GetSelectedPagesInOrder()
                .Select(page => page.Id)
                .ToList());
    }

    private void RestoreSnapshot(AppHistorySnapshot snapshot)
    {
        OutputGroups.Clear();
        foreach (var groupSnapshot in snapshot.OutputGroups)
        {
            var group = new OutputGroup(
                groupSnapshot.Id,
                groupSnapshot.Name,
                groupSnapshot.CreatedAt,
                groupSnapshot.Items.Select(item => new OutputPageItem(
                    item.Id,
                    item.GroupId,
                    item.SourceFileId,
                    item.SourcePageNumber)),
                groupSnapshot.ColorHex)
            {
                IsCollapsed = groupSnapshot.IsCollapsed
            };
            OutputGroups.Add(group);
        }

        DuplexPairs.Clear();
        foreach (var pairSnapshot in snapshot.DuplexPairs)
        {
            DuplexPairs.Add(new DuplexPair(pairSnapshot.Id, pairSnapshot.ColorHex, pairSnapshot.FrontItems, pairSnapshot.BackItems));
        }

        // Selected again in the saved order, so the selection numbers come back the same.
        var pagesById = SourceFiles.SelectMany(file => file.Pages).ToDictionary(page => page.Id);
        foreach (var page in pagesById.Values)
        {
            page.IsSelected = false;
        }

        selectionAnchor = null;
        foreach (var pageId in snapshot.SelectedPageIds)
        {
            if (pagesById.TryGetValue(pageId, out var page))
            {
                page.IsSelected = true;
                selectionAnchor = page;
            }
        }
        RecalculateOutputOccurrences();
        NotifyStatisticsChanged();
    }

    private void NotifyHistoryChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    private sealed record AppHistorySnapshot(
        IReadOnlyList<OutputGroupSnapshot> OutputGroups,
        IReadOnlyList<DuplexPairSnapshot> DuplexPairs,
        IReadOnlyList<Guid> SelectedPageIds);

    private sealed record OutputGroupSnapshot(
        Guid Id,
        string Name,
        DateTimeOffset CreatedAt,
        string ColorHex,
        bool IsCollapsed,
        IReadOnlyList<OutputItemSnapshot> Items);

    private sealed record OutputItemSnapshot(
        Guid Id,
        Guid GroupId,
        Guid SourceFileId,
        int SourcePageNumber);
}
