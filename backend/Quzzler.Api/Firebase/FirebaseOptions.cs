namespace Quzzler.Api.Firebase;

public sealed class FirebaseOptions
{
    public const string SectionName = "Firebase";

    public string ProjectId { get; set; } = "";

    public string DatabaseUrl { get; set; } = "";

    // Local development: path to the service account file (kept outside the repo).
    public string? CredentialsPath { get; set; }

    // Azure: the service account JSON as a secret/app setting.
    public string? CredentialsJson { get; set; }
}
