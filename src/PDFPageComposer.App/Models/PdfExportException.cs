namespace PDFPageComposer.App.Models;

public sealed class PdfExportException : Exception
{
    public PdfExportException(
        PdfExportError error,
        string message,
        Exception? innerException = null,
        string? sourceFilePath = null)
        : base(message, innerException)
    {
        Error = error;
        SourceFilePath = sourceFilePath;
    }

    public PdfExportError Error { get; }

    /// <summary>The source PDF the error is about, when there is one (missing, changed or unreadable source).</summary>
    public string? SourceFilePath { get; }
}
