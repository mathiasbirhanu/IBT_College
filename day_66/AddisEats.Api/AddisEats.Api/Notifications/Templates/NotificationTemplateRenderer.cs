using System.Net;
using System.Text;

namespace AddisEats.Api.Notifications.Templates;

/// <summary>
/// Renders {{Token}} placeholders from embedded template files. HTML templates
/// encode every substituted value; text templates substitute values as written
/// so both bodies say the same thing.
/// </summary>
public sealed class NotificationTemplateRenderer
{
    private const string ResourcePrefix = "AddisEats.Api.Notifications.Templates.Files.";

    /// <summary>
    /// Renders an HTML template. Every value in <paramref name="tokens"/> is
    /// HTML-encoded; <paramref name="markupTokens"/> may contain pre-composed
    /// fragments whose dynamic parts were already encoded by the caller
    /// (for example an items list built with <see cref="EncodeHtmlValue"/>).
    /// </summary>
    public string RenderHtml(
        string templateName,
        IReadOnlyDictionary<string, string> tokens,
        IReadOnlyDictionary<string, string>? markupTokens = null) =>
        Render(templateName, "html", tokens, encodeValues: true, markupTokens);

    public string RenderText(string templateName, IReadOnlyDictionary<string, string> tokens) =>
        Render(templateName, "txt", tokens, encodeValues: false, null);

    /// <summary>Encodes one value before it is joined into list-type tokens inside HTML bodies.</summary>
    public static string EncodeHtmlValue(string value) => WebUtility.HtmlEncode(value);

    private static string Render(
        string templateName,
        string extension,
        IReadOnlyDictionary<string, string> tokens,
        bool encodeValues,
        IReadOnlyDictionary<string, string>? markupTokens)
    {
        var resourceName = $"{ResourcePrefix}{templateName}.{extension}";
        var assembly = typeof(NotificationTemplateRenderer).Assembly;
        using var stream = assembly.GetManifestResourceStream(resourceName) ??
            throw new InvalidOperationException(
                $"Notification template '{resourceName}' was not found as an embedded resource.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var template = reader.ReadToEnd();

        foreach (var (token, value) in tokens)
        {
            var placeholder = $"{{{{{token}}}}}";
            var substituted = encodeValues ? WebUtility.HtmlEncode(value) : value;
            template = template.Replace(placeholder, substituted, StringComparison.Ordinal);
        }

        if (markupTokens is not null)
        {
            foreach (var (token, value) in markupTokens)
            {
                template = template.Replace($"{{{{{token}}}}}", value, StringComparison.Ordinal);
            }
        }

        if (template.Contains("{{", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Notification template '{templateName}.{extension}' has unsubstituted placeholders.");
        }

        return template;
    }
}
