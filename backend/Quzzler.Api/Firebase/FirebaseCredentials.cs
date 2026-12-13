using Google.Apis.Auth.OAuth2;

namespace Quzzler.Api.Firebase;

public static class FirebaseCredentials
{
    public static GoogleCredential Load(FirebaseOptions settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.CredentialsJson))
        {
            return CredentialFactory.FromJson<ServiceAccountCredential>(settings.CredentialsJson).ToGoogleCredential();
        }

        if (!string.IsNullOrWhiteSpace(settings.CredentialsPath))
        {
            return CredentialFactory.FromFile<ServiceAccountCredential>(settings.CredentialsPath).ToGoogleCredential();
        }

        throw new InvalidOperationException(
            "Configure Firebase:CredentialsPath (local) or Firebase:CredentialsJson (Azure).");
    }
}
