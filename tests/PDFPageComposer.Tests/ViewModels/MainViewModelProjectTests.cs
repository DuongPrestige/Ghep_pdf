using System.IO;
using PDFPageComposer.App.Models;
using PDFPageComposer.App.ViewModels;

namespace PDFPageComposer.Tests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task SaveProject_then_OpenProject_restores_output_tray_and_duplex_pairs()
    {
        using var folder = new TempFolder();
        var projectPath = Path.Combine(folder.Path, "phien.ppc");
        var sourceFile = CreateSourceFile(@"D:\Docs\a.pdf", 3);
        var saveDialog = new FakeFileDialogService([]) { SaveProjectPath = projectPath };
        var viewModel = CreateViewModelWithServices(fileDialog: saveDialog);
        viewModel.SourceFiles.Add(sourceFile);
        sourceFile.Pages[2].IsSelected = true;
        sourceFile.Pages[0].IsSelected = true;
        viewModel.AddSelectionToOutputCommand.Execute(null);
        viewModel.IsDuplexMode = true;
        SelectPagesAndAddToOutput(viewModel, sourceFile, 2);

        await viewModel.SaveProjectCommand.ExecuteAsync(null);

        Assert.True(File.Exists(projectPath));
        Assert.Equal(projectPath, viewModel.CurrentProjectPath);
        Assert.False(viewModel.HasUnsavedChanges);
        Assert.Equal("phien.ppc — PDF Page Composer", viewModel.WindowTitle);

        var openDialog = new FakeFileDialogService([]) { OpenProjectPath = projectPath };
        var reopened = CreateViewModelWithServices(fileDialog: openDialog);
        await reopened.OpenProjectCommand.ExecuteAsync(null);

        var file = Assert.Single(reopened.SourceFiles);
        Assert.Equal(sourceFile.Id, file.Id);
        Assert.Equal([3, 1], reopened.OutputGroups.Single().Items.Select(item => item.SourcePageNumber));
        Assert.True(reopened.IsDuplexMode);
        Assert.Equal([2], reopened.DuplexPairs.Single().FrontItems.Select(item => item.SourcePageNumber));
        Assert.Equal(projectPath, reopened.CurrentProjectPath);
        Assert.False(reopened.HasUnsavedChanges);
        Assert.False(reopened.CanUndo);
    }

    [Fact]
    public async Task SaveProject_saves_to_the_current_file_without_asking_again()
    {
        using var folder = new TempFolder();
        var sourceFile = CreateSourceFile(@"D:\Docs\a.pdf", 2);
        var dialog = new FakeFileDialogService([]) { SaveProjectPath = Path.Combine(folder.Path, "phien.ppc") };
        var viewModel = CreateViewModelWithServices(fileDialog: dialog);
        viewModel.SourceFiles.Add(sourceFile);
        await viewModel.SaveProjectCommand.ExecuteAsync(null);

        SelectPagesAndAddToOutput(viewModel, sourceFile, 1);
        Assert.True(viewModel.HasUnsavedChanges);
        Assert.EndsWith(" *", viewModel.WindowTitle.Split(" — ")[0]);
        await viewModel.SaveProjectCommand.ExecuteAsync(null);

        Assert.Equal(1, dialog.SaveProjectDialogCalls);
        Assert.False(viewModel.HasUnsavedChanges);

        await viewModel.SaveProjectAsCommand.ExecuteAsync(null);
        Assert.Equal(2, dialog.SaveProjectDialogCalls);
    }

    [Fact]
    public async Task SaveProject_does_nothing_for_an_empty_session()
    {
        var dialog = new FakeFileDialogService([]) { SaveProjectPath = @"C:\nowhere\x.ppc" };
        var viewModel = CreateViewModelWithServices(fileDialog: dialog);

        await viewModel.SaveProjectCommand.ExecuteAsync(null);

        Assert.Equal(0, dialog.SaveProjectDialogCalls);
        Assert.Null(viewModel.CurrentProjectPath);
    }

    [Fact]
    public async Task OpenProject_asks_before_replacing_unsaved_changes()
    {
        using var folder = new TempFolder();
        var projectPath = Path.Combine(folder.Path, "phien.ppc");
        var saved = CreateViewModelWithServices(fileDialog: new FakeFileDialogService([]) { SaveProjectPath = projectPath });
        saved.SourceFiles.Add(CreateSourceFile(@"D:\Docs\saved.pdf", 1));
        await saved.SaveProjectCommand.ExecuteAsync(null);

        var dialog = new FakeFileDialogService([]) { OpenProjectPath = projectPath, SaveChangesAnswer = SaveChangesChoice.Cancel };
        var current = CreateSourceFile(@"D:\Docs\current.pdf", 2);
        var viewModel = CreateViewModelWithServices(fileDialog: dialog);
        viewModel.SourceFiles.Add(current);
        SelectPagesAndAddToOutput(viewModel, current, 1);

        await viewModel.OpenProjectCommand.ExecuteAsync(null);

        Assert.Equal(1, dialog.AskSaveChangesCalls);
        Assert.Same(current, Assert.Single(viewModel.SourceFiles));

        dialog.SaveChangesAnswer = SaveChangesChoice.Discard;
        await viewModel.OpenProjectCommand.ExecuteAsync(null);

        Assert.Equal("saved.pdf", Assert.Single(viewModel.SourceFiles).DisplayName);
    }

    [Fact]
    public async Task OpenProject_finds_a_moved_source_pdf_next_to_the_project_file()
    {
        using var folder = new TempFolder();
        var projectPath = Path.Combine(folder.Path, "phien.ppc");
        var original = CreateSourceFile(@"D:\Old\a.pdf", 2, fingerprint: "abc");
        var saved = CreateViewModelWithServices(fileDialog: new FakeFileDialogService([]) { SaveProjectPath = projectPath });
        saved.SourceFiles.Add(original);
        SelectPagesAndAddToOutput(saved, original, 2);
        await saved.SaveProjectCommand.ExecuteAsync(null);

        var movedPath = Path.Combine(folder.Path, "a.pdf");
        var metadata = new FakePdfMetadataService();
        metadata.Add(movedPath, CreateSourceFile(movedPath, 2, fingerprint: "abc"));
        var viewModel = CreateViewModelWithServices(metadata: metadata);

        await viewModel.OpenProjectAsync(projectPath, CancellationToken.None);

        var file = Assert.Single(viewModel.SourceFiles);
        Assert.False(file.IsMissing);
        Assert.Equal(movedPath, file.FilePath);
        Assert.Equal(original.Id, file.Id);
        Assert.Equal("Đã mở phiên phien.ppc", viewModel.RenderStatus);
    }

    [Fact]
    public async Task OpenProject_reports_missing_source_pdfs_and_bad_files()
    {
        using var folder = new TempFolder();
        var projectPath = Path.Combine(folder.Path, "phien.ppc");
        var saved = CreateViewModelWithServices(fileDialog: new FakeFileDialogService([]) { SaveProjectPath = projectPath });
        saved.SourceFiles.Add(CreateSourceFile(@"D:\Gone\a.pdf", 1));
        await saved.SaveProjectCommand.ExecuteAsync(null);
        var viewModel = CreateViewModelWithServices();

        await viewModel.OpenProjectAsync(projectPath, CancellationToken.None);

        Assert.True(Assert.Single(viewModel.SourceFiles).IsMissing);
        Assert.Contains("thiếu 1 file PDF nguồn", viewModel.RenderStatus);

        var badPath = Path.Combine(folder.Path, "hong.ppc");
        await File.WriteAllTextAsync(badPath, "không phải json");
        await viewModel.OpenProjectAsync(badPath, CancellationToken.None);

        Assert.Equal("Không mở được phiên hong.ppc: file phiên lỗi hoặc không đúng định dạng", viewModel.RenderStatus);
        Assert.Single(viewModel.SourceFiles);
    }

    [Fact]
    public async Task NewProject_clears_a_saved_session_without_asking()
    {
        using var folder = new TempFolder();
        var sourceFile = CreateSourceFile(@"D:\Docs\a.pdf", 2);
        var dialog = new FakeFileDialogService([]) { SaveProjectPath = Path.Combine(folder.Path, "phien.ppc") };
        var viewModel = CreateViewModelWithServices(fileDialog: dialog);
        viewModel.SourceFiles.Add(sourceFile);
        SelectPagesAndAddToOutput(viewModel, sourceFile, 1);
        viewModel.IsDuplexMode = true;
        await viewModel.SaveProjectCommand.ExecuteAsync(null);

        await viewModel.NewProjectCommand.ExecuteAsync(null);

        Assert.Equal(0, dialog.AskSaveChangesCalls);
        Assert.Empty(viewModel.SourceFiles);
        Assert.Empty(viewModel.OutputGroups);
        Assert.Empty(viewModel.OutputTrayItems);
        Assert.False(viewModel.IsDuplexMode);
        Assert.Null(viewModel.CurrentProjectPath);
        Assert.False(viewModel.HasUnsavedChanges);
        Assert.False(viewModel.CanUndo);
        Assert.Equal("PDF Page Composer", viewModel.WindowTitle);
    }

    [Fact]
    public async Task NewProject_with_unsaved_changes_cancel_keeps_the_session()
    {
        var sourceFile = CreateSourceFile(@"D:\Docs\a.pdf", 2);
        var dialog = new FakeFileDialogService([]) { SaveChangesAnswer = SaveChangesChoice.Cancel };
        var viewModel = CreateViewModelWithServices(fileDialog: dialog);
        viewModel.SourceFiles.Add(sourceFile);
        SelectPagesAndAddToOutput(viewModel, sourceFile, 1);

        await viewModel.NewProjectCommand.ExecuteAsync(null);

        Assert.Equal(1, dialog.AskSaveChangesCalls);
        Assert.Single(viewModel.SourceFiles);
        Assert.Single(viewModel.OutputGroups);
        Assert.Equal("Đã hủy tạo phiên mới", viewModel.RenderStatus);
    }

    [Fact]
    public async Task NewProject_with_unsaved_changes_discard_clears_without_saving()
    {
        var sourceFile = CreateSourceFile(@"D:\Docs\a.pdf", 2);
        var dialog = new FakeFileDialogService([]) { SaveChangesAnswer = SaveChangesChoice.Discard };
        var viewModel = CreateViewModelWithServices(fileDialog: dialog);
        viewModel.SourceFiles.Add(sourceFile);
        SelectPagesAndAddToOutput(viewModel, sourceFile, 1);

        await viewModel.NewProjectCommand.ExecuteAsync(null);

        Assert.Equal(0, dialog.SaveProjectDialogCalls);
        Assert.Empty(viewModel.SourceFiles);
        Assert.Empty(viewModel.OutputGroups);
    }

    [Fact]
    public async Task NewProject_with_unsaved_changes_save_writes_the_file_first()
    {
        using var folder = new TempFolder();
        var projectPath = Path.Combine(folder.Path, "phien.ppc");
        var sourceFile = CreateSourceFile(@"D:\Docs\a.pdf", 2);
        var dialog = new FakeFileDialogService([]) { SaveChangesAnswer = SaveChangesChoice.Save, SaveProjectPath = projectPath };
        var viewModel = CreateViewModelWithServices(fileDialog: dialog);
        viewModel.SourceFiles.Add(sourceFile);
        SelectPagesAndAddToOutput(viewModel, sourceFile, 2);

        await viewModel.NewProjectCommand.ExecuteAsync(null);

        Assert.True(File.Exists(projectPath));
        Assert.Empty(viewModel.SourceFiles);

        await viewModel.OpenProjectAsync(projectPath, CancellationToken.None);
        Assert.Equal([2], viewModel.OutputGroups.Single().Items.Select(item => item.SourcePageNumber));
    }

    [Fact]
    public async Task NewProject_keeps_the_session_when_the_save_dialog_is_cancelled()
    {
        var sourceFile = CreateSourceFile(@"D:\Docs\a.pdf", 2);
        var dialog = new FakeFileDialogService([]) { SaveChangesAnswer = SaveChangesChoice.Save, SaveProjectPath = null };
        var viewModel = CreateViewModelWithServices(fileDialog: dialog);
        viewModel.SourceFiles.Add(sourceFile);
        SelectPagesAndAddToOutput(viewModel, sourceFile, 1);

        await viewModel.NewProjectCommand.ExecuteAsync(null);

        Assert.Equal(1, dialog.SaveProjectDialogCalls);
        Assert.Single(viewModel.SourceFiles);
        Assert.Single(viewModel.OutputGroups);
    }

    [Fact]
    public async Task ConfirmClose_without_unsaved_changes_asks_yes_no()
    {
        var dialog = new FakeFileDialogService([]) { ConfirmResult = false };
        var viewModel = CreateViewModelWithServices(fileDialog: dialog);

        Assert.False(await viewModel.ConfirmCloseAsync(CancellationToken.None));
        dialog.ConfirmResult = true;
        Assert.True(await viewModel.ConfirmCloseAsync(CancellationToken.None));

        Assert.Equal(2, dialog.ConfirmCalls);
        Assert.Equal(0, dialog.AskSaveChangesCalls);
    }

    [Fact]
    public async Task ConfirmClose_with_unsaved_changes_offers_to_save()
    {
        using var folder = new TempFolder();
        var projectPath = Path.Combine(folder.Path, "phien.ppc");
        var sourceFile = CreateSourceFile(@"D:\Docs\a.pdf", 2);
        var dialog = new FakeFileDialogService([]) { SaveChangesAnswer = SaveChangesChoice.Cancel, SaveProjectPath = projectPath };
        var viewModel = CreateViewModelWithServices(fileDialog: dialog);
        viewModel.SourceFiles.Add(sourceFile);
        SelectPagesAndAddToOutput(viewModel, sourceFile, 1);

        Assert.False(await viewModel.ConfirmCloseAsync(CancellationToken.None));

        dialog.SaveChangesAnswer = SaveChangesChoice.Save;
        Assert.True(await viewModel.ConfirmCloseAsync(CancellationToken.None));
        Assert.True(File.Exists(projectPath));
        Assert.Equal(0, dialog.ConfirmCalls);
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ppc-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
