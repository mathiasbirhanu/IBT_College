namespace AddisEats.Api.Models;

public sealed record PhotoUploadResponse(
    int ResourceId,
    string StoredFileName,
    string OriginalFileName,
    long SizeBytes);
