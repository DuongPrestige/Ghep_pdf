using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PDFPageComposer.App.Models;
using PDFPageComposer.App.Services;
using Serilog;

namespace PDFPageComposer.App.ViewModels;

/// <summary>
/// "Lưu phiên" / "Mở phiên": the whole session (source files, output tray, duplex pairs, zoom, mode) saved to a
/// project file chosen by the user and opened again later. The PDFs themselves are not copied; the file keeps their
/// paths, and a PDF moved next to the project file is found again by name.
/// </summary>
public partial class MainViewModel
{
    public const string ProjectFileExtension = ".ppc";

    private const string AppTitle = "PDF Page Composer";

    /// <summary>Project file the session was last saved to or opened from; null for a new session.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    [NotifyPropertyChangedFor(nameof(ProjectFileName))]
    private string? currentProjectPath;

    /// <summary>The session changed since it was last saved or opened.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    private bool hasUnsavedChanges;

    public string? ProjectFileName => CurrentProjectPath is null ? null : Path.GetFileName(CurrentProjectPath);

    public string WindowTitle => ProjectFileName is null
        ? HasUnsavedChanges && HasSessionContent ? $"Phiên chưa lưu * — {AppTitle}" : AppTitle
        : $"{ProjectFileName}{(HasUnsavedChanges ? " *" : string.Empty)} — {AppTitle}";

    private bool HasSessionContent => SourceFiles.Count > 0 || OutputGroups.Count > 0 || DuplexPairs.Count > 0;

    /// <summary>Ctrl+S: saves to the current project file, or asks where to save the first time.</summary>
    [RelayCommand]
    private async Task SaveProjectAsync(CancellationToken cancellationToken)
    {
        await SaveProjectCoreAsync(CurrentProjectPath, cancellationToken);
    }

    /// <summary>Ctrl+Shift+S: always asks for a file name.</summary>
    [RelayCommand]
    private async Task SaveProjectAsAsync(CancellationToken cancellationToken)
    {
        await SaveProjectCoreAsync(null, cancellationToken);
    }

    /// <summary>Ctrl+N: an empty session, after offering to save unsaved changes of the current one.</summary>
    [RelayCommand]
    private async Task NewProjectAsync(CancellationToken cancellationToken)
    {
        if (!await ConfirmLeaveSessionAsync("tạo phiên mới", cancellationToken))
        {
            RenderStatus = "Đã hủy tạo phiên mới";
            return;
        }

        ClosePreview();
        thumbnailRenderQueue.CancelAll();
        thumbnailCacheService.Clear();
        ImportErrors.Clear();
        SourceSearchText = string.Empty;
        ApplyProjectSnapshot(new ProjectSessionSnapshot([], [], ThumbnailZoom, null, [], IsDuplexMode: false));

        // The old session must not come back as "Phục hồi" at the next start.
        autoSaveService.ClearRecovery();
        HasRecoverySession = false;
        RecoveryStatus = string.Empty;

        CurrentProjectPath = null;
        HasUnsavedChanges = false;
        RenderStatus = "Đã tạo phiên mới";
    }

    /// <summary>Ctrl+O: picks a project file and replaces the current session with it.</summary>
    [RelayCommand]
    private async Task OpenProjectAsync(CancellationToken cancellationToken)
    {
        var path = fileDialogService.PickOpenProjectFile();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await OpenProjectAsync(path, cancellationToken);
    }

    public async Task OpenProjectAsync(string projectPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);

        if (!await ConfirmLeaveSessionAsync("mở phiên khác", cancellationToken))
        {
            RenderStatus = "Đã hủy mở phiên";
            return;
        }

        ProjectState state;
        try
        {
            state = await projectPersistenceService.LoadAsync(projectPath, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or NotSupportedException)
        {
            Log.Warning(ex, "Could not open session {ProjectPath}", projectPath);
            RenderStatus = $"Không mở được phiên {Path.GetFileName(projectPath)}: {DescribeProjectError(ex)}";
            return;
        }

        ClosePreview();
        thumbnailRenderQueue.CancelAll();
        thumbnailCacheService.Clear();
        ApplyProjectSnapshot(ProjectStateMapper.ToSession(state));
        var stillMissing = await FindMovedSourceFilesAsync(projectPath, cancellationToken);
        Log.Information("Session opened: {ProjectPath}, {SourceCount} source files, {MissingCount} missing", projectPath, SourceFiles.Count, stillMissing.Count);
        foreach (var sourceFile in SourceFiles.Where(file => file.IsMissing))
        {
            Log.Warning("Session source file not found: {FilePath}", sourceFile.FilePath);
        }

        CurrentProjectPath = Path.GetFullPath(projectPath);
        HasUnsavedChanges = false;
        RenderStatus = stillMissing.Count == 0
            ? $"Đã mở phiên {ProjectFileName}"
            : $"Đã mở phiên {ProjectFileName}; thiếu {stillMissing.Count} file PDF nguồn, bấm \"Chọn lại\" ở file đó: {string.Join(", ", stillMissing)}";
    }

    /// <summary>
    /// The window's close button: with unsaved changes asks Lưu / Không lưu / Hủy, otherwise asks whether to close.
    /// Returns true when the application may close.
    /// </summary>
    public async Task<bool> ConfirmCloseAsync(CancellationToken cancellationToken)
    {
        var exportWarning = IsExporting ? "\nĐang xuất PDF, đóng bây giờ sẽ dừng việc xuất." : string.Empty;
        if (HasUnsavedChanges && HasSessionContent)
        {
            return await ConfirmLeaveSessionAsync("đóng ứng dụng", cancellationToken, exportWarning);
        }

        return fileDialogService.Confirm($"Bạn có muốn đóng PDF Page Composer không?{exportWarning}", "Đóng ứng dụng");
    }

    /// <summary>
    /// Before the session is replaced: with unsaved changes, asks Lưu / Không lưu / Hủy. Returns true when the
    /// session may be replaced (saved, or the user chose to drop the changes).
    /// </summary>
    private async Task<bool> ConfirmLeaveSessionAsync(string action, CancellationToken cancellationToken, string extraWarning = "")
    {
        if (!HasUnsavedChanges || !HasSessionContent)
        {
            return true;
        }

        var name = ProjectFileName is null ? "Phiên hiện tại" : $"Phiên \"{ProjectFileName}\"";
        var choice = fileDialogService.AskSaveChanges(
            $"{name} có thay đổi chưa lưu.\nBạn có muốn lưu trước khi {action}?{extraWarning}\n\n" +
            "Yes (Có): lưu phiên rồi tiếp tục\nNo (Không): bỏ các thay đổi chưa lưu\nCancel (Hủy): quay lại phiên hiện tại",
            "Lưu phiên hiện tại?");
        return choice switch
        {
            SaveChangesChoice.Save => await SaveProjectCoreAsync(CurrentProjectPath, cancellationToken),
            SaveChangesChoice.Discard => true,
            _ => false
        };
    }

    /// <summary>Returns true when the session was written to a file.</summary>
    private async Task<bool> SaveProjectCoreAsync(string? path, CancellationToken cancellationToken)
    {
        if (!HasSessionContent)
        {
            RenderStatus = "Phiên đang trống, chưa có gì để lưu";
            return false;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            var suggestedName = CurrentProjectPath is null
                ? $"Phien ghep {DateTime.Now:yyyy-MM-dd HHmm}{ProjectFileExtension}"
                : Path.GetFileName(CurrentProjectPath);
            path = fileDialogService.PickSaveProjectFile(suggestedName, Path.GetDirectoryName(CurrentProjectPath));
            if (string.IsNullOrWhiteSpace(path))
            {
                RenderStatus = "Chưa chọn nơi lưu phiên";
                return false;
            }
        }

        try
        {
            await projectPersistenceService.SaveAsync(CreateProjectState(), path, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Could not save session {ProjectPath}", path);
            RenderStatus = $"Không lưu được phiên: {DescribeProjectError(ex)}";
            return false;
        }

        CurrentProjectPath = Path.GetFullPath(path);
        HasUnsavedChanges = false;
        RenderStatus = $"Đã lưu phiên {ProjectFileName}";
        return true;
    }

    private ProjectState CreateProjectState()
    {
        return ProjectStateMapper.FromSession(
            SourceFiles,
            OutputGroups,
            ThumbnailZoom,
            duplexPairs: DuplexPairs,
            isDuplexMode: IsDuplexMode);
    }

    /// <summary>
    /// A source PDF no longer at its saved path is looked for next to the project file (the folder was copied or
    /// moved together with its PDFs); it is used only when it is the same PDF (same page count and fingerprint).
    /// Returns the names of the files still missing.
    /// </summary>
    private async Task<List<string>> FindMovedSourceFilesAsync(string projectPath, CancellationToken cancellationToken)
    {
        var missing = new List<string>();
        var projectFolder = Path.GetDirectoryName(Path.GetFullPath(projectPath));
        foreach (var sourceFile in SourceFiles.Where(file => file.IsMissing).ToList())
        {
            if (projectFolder is not null && await TryRelinkNextToProjectAsync(sourceFile, projectFolder, cancellationToken))
            {
                continue;
            }

            missing.Add(sourceFile.DisplayName);
        }

        return missing;
    }

    private async Task<bool> TryRelinkNextToProjectAsync(SourcePdfFile sourceFile, string projectFolder, CancellationToken cancellationToken)
    {
        var candidatePath = Path.Combine(projectFolder, Path.GetFileName(sourceFile.FilePath));
        if (string.Equals(Path.GetFullPath(candidatePath), Path.GetFullPath(sourceFile.FilePath), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        SourcePdfFile candidate;
        try
        {
            candidate = await pdfMetadataService.ReadAsync(candidatePath, cancellationToken);
        }
        catch (PdfMetadataException)
        {
            return false;
        }

        if (candidate.PageCount != sourceFile.PageCount ||
            !string.Equals(candidate.Fingerprint, sourceFile.Fingerprint, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        sourceFile.Relink(candidate.FilePath, candidate.DisplayName, candidate.FileSize, candidate.Fingerprint);
        return true;
    }

    private static string DescribeProjectError(Exception exception)
    {
        return exception switch
        {
            FileNotFoundException or DirectoryNotFoundException => "không tìm thấy file",
            UnauthorizedAccessException => "không có quyền truy cập",
            JsonException or InvalidDataException => "file phiên lỗi hoặc không đúng định dạng",
            NotSupportedException => "file phiên của phiên bản khác, không đọc được",
            _ => exception.Message
        };
    }
}
