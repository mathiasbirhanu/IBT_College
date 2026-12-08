using System.Text.RegularExpressions;

namespace AddisEats.Api.Services.ComplaintServices;

public static partial class PiiScrubber
{
    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", RegexOptions.Compiled)]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"(?<!\w)(?:\+?\d{1,3}[\s.-]?)?(?:\(?\d{2,4}\)?[\s.-]?)\d{3,4}[\s.-]?\d{3,4}(?!\w)", RegexOptions.Compiled)]
    private static partial Regex PhoneRegex();

    public static string ScrubPersonalData(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var withoutEmails = EmailRegex().Replace(input, "[REDACTED]");
        var withoutPhones = PhoneRegex().Replace(withoutEmails, "[REDACTED]");
        return withoutPhones.Trim();
    }
}
