namespace Quzzler.Api.Contracts;

public sealed record ApiTestResponse(string Message, DateTimeOffset ServerTimeUtc);
