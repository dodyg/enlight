namespace Enlight.Contracts;

public static class ResourceFiles
{
    public const string Picker = "pdf;txt;docx;xlsx;pptx";
    public static string? MediaType(string extension) => extension.ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".txt" => "text/plain",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        _ => null
    };

    public static string? Extension(string type) => Picker.Split(';').FirstOrDefault(e => MediaType("." + e) == type);
}
