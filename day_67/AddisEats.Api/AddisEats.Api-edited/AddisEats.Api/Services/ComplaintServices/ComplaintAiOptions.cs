namespace AddisEats.Api.Services.ComplaintServices;

public sealed class ComplaintAiOptions
{
    public const string SectionName = "ComplaintAi";

    public bool Enabled { get; set; } = true;
    public bool UseFakeClient { get; set; } = false;
    public string Endpoint { get; set; } = "https://api.openai.com/v1/chat/completions";
    public string Model { get; set; } = "gpt-4o-mini";
    public string ApiKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 10;
    public int MaxTokens { get; set; } = 120;
    public int CacheTtlMinutes { get; set; } = 360;
}
